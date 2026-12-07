# Clientes y Vehículos en la Saga por RabbitMQ

La orden comienza en `Pendiente / ValidarReferencia`. Clientes/Vehículos comprueba que ambos registros existan, estén activos y que el vehículo pertenezca al cliente. Solo una respuesta válida permite a Órdenes publicar la reserva de Servicios. Clientes y Vehículos comparten un microservicio y una cola; no son dos APIs independientes.

La consulta HTTP existente se conserva para prevalidar y capturar nombre y placa antes del alta. La validación por RabbitMQ consulta de nuevo el catálogo y controla el avance de la Saga. No bloquea ni reserva los registros durante toda la transacción distribuida.

| Mensaje | Productor | Consumidor | Cola |
|---|---|---|---|
| `cmd.clientes-vehiculos.validar` | Órdenes | Clientes/Vehículos | `clientes-vehiculos.queue` |
| `evt.clientes-vehiculos.validado` | Clientes/Vehículos | Órdenes | `ordenes.queue` |
| `evt.clientes-vehiculos.rechazado` | Clientes/Vehículos | Órdenes | `ordenes.queue` |

Todos usan el exchange topic durable `saga.autotaller`. La cola se declara desde un consumidor real del proyecto `ClientesVehiculos.Api`.

```mermaid
sequenceDiagram
    participant O as Órdenes
    participant R as RabbitMQ
    participant C as Clientes/Vehículos
    participant P as PostgreSQL de Clientes
    O->>O: Orden pendiente + comando outbox
    O->>R: cmd.clientes-vehiculos.validar
    R->>C: clienteId, vehiculoId, ordenId, actor y correlación
    C->>P: Consulta de referencias
    C->>P: Commit de inbox, respuesta outbox y auditoría
    C-->>R: ACK del comando
    C->>R: Respuesta persistente con publisher confirms y mandatory
    R->>O: evt.clientes-vehiculos.validado o rechazado
    alt Referencia válida
        O->>O: ReservarServicios + comando outbox
    else Referencia rechazada o timeout antes de reservar
        O->>O: Rechazada sin consumo de recursos
    end
```

## Contratos

El comando versión 1 contiene `messageId`, `ordenId`, `clienteId`, `vehiculoId`, `correlationId`, `actor {emisor, sujeto}` y `version`. El actor procede de la identidad autenticada guardada por Órdenes; no se transportan contraseña ni token de acceso por RabbitMQ.

La respuesta contiene `eventoId`, `operacion: "Validar"`, `contexto {ordenId, validacionId, correlationId, actor}`, `resultado {esExitoso, error}`, `ocurridoEn` y `version: 1`. `validacionId` coincide con `ordenId`; Órdenes comprueba la referencia, la correlación y el paso vigente. No aplica respuestas tardías sobre órdenes rechazadas o anuladas.

Un rechazo de negocio genera un evento durable: cliente o vehículo ausente, propietario diferente o referencia inactiva. Un contrato inválido o un `messageId` reutilizado con otros datos se rechaza sin reencolar indefinidamente. Un fallo técnico se reencola.

## Persistencia y recuperación

`validaciones_referencia` conserva la huella del comando y su respuesta inmutable, y actúa como inbox y outbox. `auditoria_referencia` conserva usuario, fecha, orden, cliente, vehículo, correlación y resultado. Ambas se escriben en la misma transacción local. El ACK del comando ocurre después del commit.

El publicador reclama una respuesta con arrendamiento de 30 segundos, publica con confirmación del broker y marca el envío. Si falla, espera cinco segundos; si el proceso se interrumpe, otro despachador recupera el arrendamiento vencido. Cada reenvío conserva `eventoId`, y Órdenes lo deduplica. La publicación tiene un límite de diez segundos.

No se altera el cliente ni el vehículo: no hay recursos de P1 que devolver en una compensación. Si el timeout ocurre durante `ValidarReferencia`, Órdenes termina `Rechazada` sin enviar liberaciones. Las órdenes anteriores que ya estén reservando o asignando conservan su flujo de compensación.

## Migraciones y despliegue

Antes de activar las nuevas imágenes, aplicar estos scripts a sus bases correspondientes:

- Clientes/Vehículos: `microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/006_validaciones_saga.sql`. Crea únicamente las tablas e índice del inbox/outbox y auditoría.
- Órdenes: `microservices/ordenes/AutoTallerPro.Ordenes.Infrastructure/Esquema/002_validacion_referencia.sql`. Amplía los pasos permitidos y el nombre capturado a 302 caracteres, conservando las órdenes existentes.

Los scripts son repetibles y no borran filas. `infra/levantar-entorno.cjs` los incluye para bases locales. En modo `--nube`, el esquema de Clientes debe aplicarse explícitamente en Neon antes del despliegue, igual que los esquemas anteriores; el arranque no migra bases remotas.

Compose configura RabbitMQ y su dependencia para `ms-clientes`. Solo necesitan reconstruirse `ms-clientes` y `ms-ordenes`. Las credenciales continúan en `.env`.

## Verificación

```sh
dotnet test tests/AutoTallerPro.GrupoUno.Tests --filter 'FullyQualifiedName~ValidacionReferenciaSagaTests|FullyQualifiedName~OrdenesSagaTests'
python3 scripts/primera-instancia/verificar_referencias.py --rabbit-contenedor autotaller-ec3-rabbitmq-1
```

El segundo comando crea un PostgreSQL temporal con dos bases propias y topología RabbitMQ con nombres `test.referencias.UUID`. Comprueba consumidores reales, avance o rechazo de la orden, idempotencia, transacción de auditoría y outbox, recuperación del arrendamiento y nombres compuestos de 302 caracteres. El intercambio y sus colas se eliminan al terminar. No se conectan las pruebas a Neon ni se crean órdenes en las bases del equipo.

En la consola `http://localhost:15672`, abrir **Queues and Streams** y comprobar `clientes-vehiculos.queue` con un consumidor activo. Al crear una orden desde Razor, deben circular el comando y su respuesta antes de la reserva de Servicios. `Ready = 0` es normal después de que el consumidor procesa los mensajes; el historial de tasas y las bitácoras permiten mostrar la ejecución.

## Resultados de verificación

El 7 de diciembre de 2026 pasaron 366 pruebas de la solución, sin fallos; 54 quedaron omitidas por requerir entornos opcionales. Las tres pruebas adicionales de PostgreSQL temporal y RabbitMQ real pasaron sin omisiones ni fallos. Estas últimas ejercitan los consumidores y persistencias reales con topología de prueba, manteniendo las bases del equipo fuera de esa ejecución.

## Activación en el entorno del equipo

El usuario autorizó aplicar las migraciones y activar la integración el 7 de diciembre de 2026. Se aplicó `006_validaciones_saga.sql` en Neon y `002_validacion_referencia.sql` en PostgreSQL de Órdenes. Se conservaron los dos clientes, dos vehículos y la orden existente. Se reconstruyeron únicamente `ms-clientes` y `ms-ordenes`.

RabbitMQ confirmó cinco colas con un consumidor por cola y el enlace `cmd.clientes-vehiculos.validar → clientes-vehiculos.queue`; `ordenes.queue` recibe `evt.clientes-vehiculos.*`. Las nueve pantallas de Clientes, Vehículos, Mecánicos, Servicios, Órdenes y Reportes respondieron HTTP 200 sin alertas ni errores JavaScript. No se crearon órdenes de negocio durante esta comprobación del despliegue; los casos de avance y rechazo se ejercitaron en la topología aislada descrita arriba.
