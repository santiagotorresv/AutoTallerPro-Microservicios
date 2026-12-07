# P6 · Órdenes, Saga orquestada e integración

P6 crea el microservicio **Órdenes de Trabajo** y la **Saga orquestada** que
coordina a Clientes/Vehículos (P1), Servicios (P2), Mecánicos (P3) y Reportes (P4) mediante RabbitMQ.
También integra todos los módulos en Docker Compose, el Gateway y el script de
entorno.

## Alcance

| Requisito | Implementación |
|---|---|
| T2 · Alta transaccional | `POST /api/ordenes-trabajo` valida con los catálogos, captura precios y deja la orden `Pendiente` con el comando de validación de referencia en el outbox, todo en una transacción PostgreSQL. |
| Saga orquestada | `OrquestadorSaga` + máquina de estados de `OrdenTrabajo`. Validar cliente/vehículo → reservar cupos → asignar mecánico → confirmar. |
| Compensaciones | Si el mecánico falla, la orden pasa a `Compensando` y libera los cupos y la asignación. Termina `Rechazada`. |
| T3 · Listado y detalle | Contratos de P1 (`MapearLecturasOrdenes`) sobre `LecturasOrdenesPostgres`. |
| T4 · Anulación | `MapearAnulacionOrdenes` de P3 con los adaptadores `OrdenesAnulacionPostgres` y `CompensacionesSaga`. |
| R1 automático | Al confirmar se publica `evt.ot.confirmada` v1 y Reportes genera el comprobante. |
| PLUS | Outbox transaccional, Inbox (deduplicación), idempotencia del alta, Timeout/Retry con `ReconciliadorSaga`. |

## Arquitectura (Clean Architecture)

```
microservices/ordenes/
  AutoTallerPro.Ordenes.Domain          OrdenTrabajo (estados), DetalleOrdenTrabajo, ResultadoPaso, CambioSaga
  AutoTallerPro.Ordenes.Application     CrearOrdenServicio, OrquestadorSaga, ReconciliadorSaga, FabricaMensajes, puertos
  AutoTallerPro.Ordenes.Infrastructure  PostgreSQL (ADO.NET), RabbitMQ, cliente HTTP del Gateway, adaptadores de P1 y P3
  AutoTallerPro.Ordenes.Api             JWT, endpoints, composición
```

`Domain` y `Application` no dependen de drivers, HTTP ni broker
(`ArquitecturaPrimeraInstanciaTests` lo comprueba). Órdenes no lee bases ajenas:
consulta los catálogos por el Gateway con el token del usuario y coordina a los
participantes solo con mensajes.

### C4 nivel 1 · Contexto

```mermaid
flowchart LR
    Recepcion[Recepcionista / Administrador] -->|Navegador| AutoTaller[AutoTaller Pro]
    AutoTaller -->|OIDC| Keycloak[Keycloak]
```

### C4 nivel 2 · Contenedores

```mermaid
flowchart LR
    UI[Frontend Razor :5105] -->|HTTP + JWT| GW[Gateway YARP :5100]
    GW --> CV[Clientes/Vehículos] --> PG1[(PostgreSQL)]
    GW --> SV[Servicios] --> MY1[(MySQL)]
    GW --> MC[Mecánicos] --> MO[(MongoDB)]
    GW --> OR[Órdenes :5107] --> PG2[(PostgreSQL Órdenes)]
    GW --> RP[Reportes] --> MY2[(MySQL Reportes)]
    OR -- comandos --> MQ{{RabbitMQ saga.autotaller}}
    MQ -- cmd.clientes-vehiculos.validar --> CV
    CV -- evt.clientes-vehiculos.* --> MQ
    MQ -- evt.clientes-vehiculos.* --> OR
    MQ -- cmd.servicios.* --> SV
    MQ -- cmd.mecanicos.* --> MC
    SV -- evt.servicios.* --> MQ
    MC -- evt.mecanicos.* --> MQ
    MQ -- evt.servicios.* / evt.mecanicos.* --> OR
    MQ -- evt.ot.confirmada --> RP
    OR -->|catálogos vía Gateway| GW
```

### C4 nivel 3 · Componentes de Órdenes

```mermaid
flowchart TB
    subgraph Api
        Alta[AltaOrdenEndpoints]
        Lect[MapearLecturasOrdenes · P1]
        Anul[MapearAnulacionOrdenes · P3]
    end
    subgraph Application
        Crear[CrearOrdenServicio]
        Orq[OrquestadorSaga]
        Rec[ReconciliadorSaga]
        Fab[FabricaMensajes]
    end
    subgraph Domain
        OT[OrdenTrabajo · máquina de estados]
    end
    subgraph Infrastructure
        Repo[OrdenesPostgres · orden + outbox + inbox]
        Cat[CatalogosGatewayHttp]
        Cons[ConsumidorResultadosHosted]
        Desp[DespachadorOutboxHosted]
        Pub[PublicadorRabbitMq]
        RecH[ReconciliadorHosted]
        AnulPg[OrdenesAnulacionPostgres]
        Comp[CompensacionesSaga]
    end
    Alta --> Crear --> OT
    Crear --> Cat
    Crear --> Repo
    Cons --> Orq --> OT
    Orq --> Fab
    Orq --> Repo
    RecH --> Rec --> Repo
    Desp --> Pub
    Desp --> Repo
    Anul --> AnulPg
    Anul --> Comp --> Repo
```

## Estados de la orden

Los números coinciden con P3 y P1. En HTTP viajan como texto
(`JsonStringEnumConverter`).

```mermaid
stateDiagram-v2
    [*] --> Pendiente: POST (outbox cmd.clientes-vehiculos.validar)
    Pendiente --> Pendiente: evt.clientes-vehiculos.validado / cmd.servicios.reservar
    Pendiente --> Rechazada: evt.clientes-vehiculos.rechazado o timeout de validación
    Pendiente --> Pendiente: evt.servicios.reservado / cmd.mecanicos.asignar
    Pendiente --> Rechazada: evt.servicios.rechazado
    Pendiente --> Confirmada: evt.mecanicos.asignado / evt.ot.confirmada
    Pendiente --> Compensando: evt.mecanicos.rechazado o tiempo agotado
    Compensando --> Rechazada: servicios y mecánico liberados
    Confirmada --> Anulando: POST /{id}/anular (Administrador)
    Anulando --> Anulada: servicios y mecánico liberados
```

| Estado | Valor | Significado |
|---|---|---|
| `Pendiente` | 0 | Saga en curso (paso `ValidarReferencia`, `ReservarServicios` o `AsignarMecanico`). |
| `Confirmada` | 1 | Cupos reservados y mecánico asignado. Se emite R1. |
| `Rechazada` | 2 | Falló un paso; los efectos aplicados ya se compensaron. |
| `Anulando` | 3 | Anulación solicitada; esperando las liberaciones. |
| `Anulada` | 4 | Recursos restaurados. |
| `Compensando` | 5 | Liberando lo que se aplicó tras un fallo intermedio. |

## Secuencias

### Alta exitosa

```mermaid
sequenceDiagram
    participant UI as Frontend
    participant O as Órdenes
    participant MQ as RabbitMQ
    participant CV as Clientes/Vehículos
    participant S as Servicios
    participant M as Mecánicos
    participant R as Reportes
    UI->>O: POST /api/ordenes-trabajo (X-Correlation-Id)
    O->>O: valida por Gateway, guarda Pendiente + outbox
    O-->>UI: 202 {ordenId, estado: Pendiente}
    O->>MQ: cmd.clientes-vehiculos.validar
    MQ->>CV: comprueba activos y propietario
    CV->>MQ: evt.clientes-vehiculos.validado
    MQ->>O: validado → outbox cmd.servicios.reservar
    O->>MQ: cmd.servicios.reservar
    MQ->>S: reservar (descuenta capacidad_servicio)
    S->>MQ: evt.servicios.reservado
    MQ->>O: reservado → outbox cmd.mecanicos.asignar
    O->>MQ: cmd.mecanicos.asignar
    MQ->>M: asignar
    M->>MQ: evt.mecanicos.asignado
    MQ->>O: asignado → Confirmada + evt.ot.confirmada
    O->>MQ: evt.ot.confirmada
    MQ->>R: genera comprobante R1 (PDF)
```

### Fallo intermedio y compensación

```mermaid
sequenceDiagram
    participant O as Órdenes
    participant S as Servicios
    participant M as Mecánicos
    O->>S: cmd.servicios.reservar
    S-->>O: evt.servicios.reservado
    O->>M: cmd.mecanicos.asignar
    M-->>O: evt.mecanicos.rechazado (mecanico.ocupado)
    O->>O: Compensando
    O->>S: cmp.servicios.liberar (restaura cupos)
    O->>M: cmp.mecanicos.liberar
    S-->>O: evt.servicios.liberado
    M-->>O: evt.mecanicos.liberado
    O->>O: Rechazada
```

### Anulación

`AnularOrdenServicio` (P3) pasa la orden de `Confirmada` a `Anulando` y pide
las dos liberaciones. `CompensacionesSaga` las encola en el outbox y espera
hasta 6 s la confirmación. Si llegan las dos, el endpoint responde
`200 Anulada`. Si no, responde `202 Anulando`, y el consumidor cierra la orden
en `Anulada` cuando llegan ambas confirmaciones.

## Endpoints

| Método y ruta | Política | Respuesta |
|---|---|---|
| `POST /api/ordenes-trabajo` | `PersonalAutorizado` | `202 {ordenId, estado}` con `Location`. Un reintento con el mismo `X-Correlation-Id` responde `200`, o `202` si la orden sigue en curso. Errores `400/404/409/503` con ProblemDetails y `codigo`. |
| `GET /api/ordenes-trabajo` | `PersonalAutorizado` | Listado (contrato P1). |
| `GET /api/ordenes-trabajo/{id}` | `PersonalAutorizado` | Detalle con precios capturados (contrato P1). |
| `POST /api/ordenes-trabajo/{id}/anular` | `SoloAdministrador` | `200 Anulada` / `202 Anulando` (contrato P3). |
| `GET /api/ordenes-trabajo/salud` | Anónima | `{estado: "OK"}` |

Cuerpo del alta (el que envía P5):

```json
{ "clienteId": "…", "vehiculoId": "…", "mecanicoId": "24 hex", "lineas": [{ "servicioId": "…", "cantidad": 2 }] }
```

Reglas: de 1 a 20 servicios sin repetir; cantidad de 1 a 10; cliente y vehículo
relacionados (`referencias/validar` de P1); servicios y mecánico activos.
Impuesto 0, así que total = subtotal.

**Idempotencia del alta y resultado incierto.** El `X-Correlation-Id` identifica
el intento y se guarda único por actor (`uq_ordenes_solicitud`). Si el cliente
no recibió la respuesta, repite el POST con el mismo valor y obtiene la misma
orden con su estado actual. Nunca se crea una segunda orden.

## Mensajería (exchange topic `saga.autotaller`)

| Routing key | Productor → consumidor | Cola |
|---|---|---|
| `cmd.clientes-vehiculos.validar` | Órdenes → Clientes/Vehículos | `clientes-vehiculos.queue` |
| `evt.clientes-vehiculos.validado/rechazado` | Clientes/Vehículos → Órdenes | `ordenes.queue` |
| `cmd.servicios.reservar`, `cmp.servicios.liberar` | Órdenes → Servicios | `servicios.queue` |
| `cmd.mecanicos.asignar`, `cmp.mecanicos.liberar` | Órdenes → Mecánicos | `mecanicos.queue` |
| `evt.servicios.reservado/rechazado/liberado` | Servicios → Órdenes | `ordenes.queue` |
| `evt.mecanicos.asignado/rechazado/liberado` | Mecánicos → Órdenes | `ordenes.queue` |
| `evt.ot.confirmada` | Órdenes → Reportes | `reportes.ot.confirmada` |

Los comandos llevan `messageId, ordenId, reservaId|asignacionId, operacionId,
correlationId, actor{emisor,sujeto}, version:1`, más `servicios[]` o
`mecanicoId`. Las respuestas son las de P2/P3:
`{eventoId, operacion, contexto, resultado{esExitoso, error{codigo}}}`.

Garantías:

- **Outbox**. El cambio de estado y los mensajes siguientes se guardan en la
  misma transacción. El despachador publica con *publisher confirms*,
  `mandatory` y mensajes persistentes; si falla, pospone el envío y reintenta.
- **Inbox**. `mensajes_recibidos` deduplica por `eventoId`. El ACK manual se
  envía después del commit; un fallo técnico reencola el mensaje.
- **Respuestas viejas**. Se ignoran si no coinciden la referencia
  (`ValidacionId`/`ReservaId`/`AsignacionId`), la correlación, el estado y el paso. Un evento tardío nunca
  reactiva una orden anulada o rechazada.
- **Concurrencia**. El UPDATE se condiciona al estado leído (concurrencia
  optimista) y se reintenta hasta 3 veces.
- **Timeout/Retry**. Cada 30 s `ReconciliadorSaga` revisa las órdenes sin
  cambios desde hace 60 s y reenvía el comando pendiente con un `MessageId`
  nuevo y la misma `ReservaId`/`AsignacionId` (P2 y P3 son idempotentes por
  negocio). Tras 3 reintentos un alta `Pendiente` que pudo consumir recursos pasa a `Compensando` con
  `saga.tiempo_agotado`. Si el timeout sucede durante `ValidarReferencia`, termina
  `Rechazada` sin compensar, porque todavía no se consumieron recursos.

La configuración de Clientes/Vehículos, sus migraciones y las pruebas reales de
AMQP se describen en [referencias por RabbitMQ](../p1-p2/referencias-rabbitmq.md).

## Persistencia PostgreSQL (`Esquema/001_ordenes.sql`)

| Tabla | Uso |
|---|---|
| `ordenes_trabajo` | Cabecera, estado, paso, referencias de la saga, banderas de liberación, reintentos, creador y anulador, correlación y snapshot de nombres para R1. |
| `detalle_orden_trabajo` | Relación M:N Orden–Servicio con cantidad y precio capturado. |
| `outbox_ordenes` | Mensajes por publicar. |
| `mensajes_recibidos` | Inbox de eventos procesados. |
| `auditoria_orden` | Bitácora: actor, operación, entidad, resultado, código, correlación y fecha UTC. Incluye alta, pasos de saga, consultas y anulación. |

## Cambios de integración en otros módulos

| Módulo | Cambio |
|---|---|
| Servicios (P2) | `Api/Mensajeria`: consumidor de `servicios.queue`, publicador confirmado de `evt.servicios.*` y despachador del outbox. El esquema de reservas pasa a `Esquema/004_reservas_servicios.sql`. |
| Mecánicos (P3) | Fusión de la rama `p3`; Compose activa `Mensajeria__*`. |
| Reportes (P4) | Registro de `ICatalogoServiciosConsulta` (R2/R3 fallaban al resolverlo). Compose activa el consumidor con `RabbitMq__Exchange=saga.autotaller`. |
| Consultas (P1) | `EstadoOrdenLectura` agrega `Compensando`. |
| Frontend (P5) | Compose activa `Ordenes__CreacionHabilitada`, `Ordenes__AnulacionHabilitada` y `Reportes__ComprobantesHabilitados`. |
| Gateway | Rutas `ordenes-trabajo-salud` (anónima) y `ordenes-trabajo` (`PersonalAutorizado`); clúster `ms-ordenes`. |
| Infra | `rabbitmq`, `postgres-ordenes`, `ms-ordenes`, `mysql-reportes` y `ms-reportes` en `docker-compose.yml`; `.dockerignore` incluye `integraciones/`. `levantar-entorno.cjs` aplica todos los esquemas y siembra 10 cupos por servicio con `INSERT IGNORE`, sin reiniciar el saldo. |

## Configuración

| Clave | Uso |
|---|---|
| `Database__Host/Port/Name/User/Password` | PostgreSQL de Órdenes (`POSTGRES_ORDENES_*`). |
| `Integraciones__Gateway` | Base de los catálogos (`http://gateway:8080/` en Docker). |
| `Mensajeria__Habilitada`, `Host`, `Puerto`, `Usuario`, `Contrasena`, `Exchange`, `Cola` | RabbitMQ (`RABBITMQ_USER`, `RABBITMQ_PASSWORD`). Si está deshabilitada, la API responde pero la saga no avanza. |

Levantar todo:

```powershell
node infra/levantar-entorno.cjs --datos-demo
```

Consola de RabbitMQ: `http://localhost:15672`, con las credenciales de `.env`.
Usar `localhost` separa sus cookies de la sesión de AutoTaller en `127.0.0.1`
y evita el HTTP 431 por cabeceras de cookies demasiado grandes.

## Pruebas ejecutadas

- `dotnet build AutoTallerPro.sln`: 0 errores, 0 advertencias.
- `AutoTallerPro.GrupoUno.Tests`: 201 aprobadas y 14 omitidas con el entorno
  Docker levantado. Con bases temporales: 204 aprobadas con
  `scripts/grupo-1/verificar_persistencia.py` y 212 con
  `scripts/primera-instancia/verificar_reservas.py`; las omitidas de cada una
  son las que cubre la otra. Incluye `OrdenesSagaTests`: camino feliz con R1, rechazo de
  Servicios, compensación por mecánico ocupado, duplicados y respuestas viejas,
  anulación con las dos liberaciones, validación e idempotencia del alta,
  reconciliador y API + Gateway con políticas.
- `AutoTallerPro.Frontend.Tests`: 20 aprobadas. `AutoTallerPro.Usuarios.Tests`:
  108 aprobadas, 36 omitidas.
- `docker compose config --quiet` con un `.env` de prueba: válido.

Verificación de punta a punta con `node infra/levantar-entorno.cjs --datos-demo`
(7/12/2026), con todos los contenedores reales:

- Salud por Gateway de los seis módulos: `200`. RabbitMQ: `ordenes.queue`,
  `servicios.queue`, `mecanicos.queue` y `reportes.ot.confirmada` tienen un
  consumidor cada una y los enlaces del exchange `saga.autotaller`.
- **Alta exitosa** (aceite ×2 y alineación ×1, mecánico libre):
  `Pendiente → Confirmada` en menos de 6 s. Los cupos de MySQL bajan de 10 a 8
  y 9, la asignación queda `Asignada` en Mongo y Reportes guarda el comprobante
  R1 `Generado` (PDF de 47 KB). La misma correlación aparece en
  `auditoria_orden` y `auditoria_reserva`.
- **Fallo intermedio** (mismo mecánico ocupado): `Pendiente → Compensando →
  Rechazada` con `mecanico.ocupado`. La reserva de 3 cupos se libera y el
  saldo vuelve a 10.
- **Anulación**: `Confirmada → Anulando → Anulada` en la misma llamada, y es
  idempotente al repetirla. Los cupos vuelven a 10 y la asignación queda
  `Liberada`.
- Estas tres órdenes se crearon con `CrearOrdenServicio` y `OrdenesPostgres`
  reales desde una consola local, porque el realm no permite obtener tokens sin
  navegador.

Durante esta verificación se corrigió un fallo de P3: el outbox de Mecánicos
no podía serializar `arrendamiento` (`Guid?` sin representación en el driver
Mongo 3.x) y nunca publicaba el resultado de la asignación. Ahora se guarda
como texto.

## Límites de diseño

- Un mecánico solo puede tener una orden activa (regla de P3) hasta que esa orden
  se anule. En la demo conviene usar mecánicos distintos.
- La anulación de una orden `Pendiente` no está permitida (P3 solo anula
  `Confirmada`). Un alta en curso se resuelve sola o por timeout.
