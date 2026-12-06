# P4 · Microservicio de Reportes

Estado: implementación local de P4, sin despliegue extremo a extremo. Depende de
que P6 publique la API de Órdenes y el evento `evt.ot.confirmada`.

## Alcance

Incluye:

- R1 automático al confirmar una orden: genera un PDF con QuestPDF, lo persiste
  como snapshot inmutable y lo entrega por HTTP.
- R2 y R3 montados sobre la lógica existente de
  [`integraciones/consultas-ordenes`](../../../integraciones/consultas-ordenes/).
- Bitácora durable en MySQL para R1, R2, R3 y consultas de comprobantes.
- Inbox idempotente para el consumidor de confirmaciones.
- Gateway, overlay de Compose, Dockerfile, esquema SQL y pruebas de P4.

No incluye: microservicio de Órdenes, saga, orquestador, topología RabbitMQ,
participantes P2/P3, UI de P5, Excel, reporte de mecánicos, endpoint de bitácora,
Nginx, Redis ni Aiven.

## Componentes

| Capa | Proyecto | Responsabilidad |
|---|---|---|
| Domain | `AutoTallerPro.Reportes.Domain` | `ComprobanteOrden`, estados, actor y datos del comprobante. Sin dependencias de infraestructura. |
| Application | `AutoTallerPro.Reportes.Application` | Puertos, contrato del evento, generación y consulta del comprobante. |
| Infrastructure | `AutoTallerPro.Reportes.Infrastructure` | MySQL, QuestPDF, RabbitMQ, clientes HTTP de Órdenes y Servicios. |
| Api | `AutoTallerPro.Reportes.Api` | Endpoints, JWT de Keycloak, composición de dependencias y consumidor. |

Referencias: `Api → Application, Infrastructure`; `Infrastructure → Application`;
`Application → Domain`. El núcleo no referencia drivers, HTTP ni broker.

## Endpoints

| Método | Ruta | Política | Respuesta |
|---|---|---|---|
| GET | `/salud` | Anónima | `200 { "estado": "OK" }`. |
| GET | `/api/reportes/ordenes` | `Administrador` | `200 FilaReporteR2[]`. Alias interno `/api/reportes/r2`. |
| GET | `/api/reportes/resumen-servicios` | `Administrador` | `200 ReporteR3`. Alias interno `/api/reportes/r3`. |
| GET | `/api/reportes/comprobantes/{ordenId}` | `Administrador`, `Recepcionista` | `200 application/pdf`, `202` pendiente, `404` inexistente. |

R2 recibe `desde`, `hastaExclusiva`, `ordenar=fecha|total` y
`descendente=true|false`. R3 recibe `desde` y `hastaExclusiva`. Las fechas son
ISO 8601 con offset; P5 envía `-04:00` para Bolivia. La correlación viaja en
`X-Correlation-Id`; si falta se genera y se devuelve en la respuesta. Un valor
inválido produce `400`.

Errores de R2/R3: `400` validación, `401` sin token, `403` rol no autorizado,
`404` no encontrado, `502` contrato inconsistente y `503` dependencia no
disponible. Los errores usan `ProblemDetails` con `codigo`.

El comprobante se sirve con `Cache-Control: no-store`. No se expone la bitácora
por HTTP.

## R1: confirmación y snapshot

1. P6 publica `evt.ot.confirmada` después del commit de la orden.
2. El consumidor calcula la huella SHA-256 del cuerpo y registra el
   `messageId` en `inbox_evento`.
3. Un mensaje nuevo deja el comprobante en `Pendiente`, genera el PDF y lo
   guarda en `Generado`.
4. Un `messageId` repetido con la misma huella no vuelve a generar el PDF. Con
   huella distinta se rechaza y se audita como conflicto.
5. Si la orden ya tiene un comprobante `Generado`, se conserva el original y se
   marca el mensaje como procesado. El snapshot no se reemplaza.
6. Un fallo técnico deja el comprobante en `Fallido`, registra el error y
   devuelve el mensaje a la cola (`requeue`). El inbox permite reclamarlo
   después de cinco minutos si quedó en `Procesando`.

El PDF incluye marca textual `AUTOTALLER PRO`, cabecera con orden, fecha, hora
y actor, datos generales (cliente, placa, mecánico y fecha de la orden), detalle
de servicios, subtotal, impuesto, total, correlación y paginación. Usa la paleta
morada del sitio. No incorpora un logo nuevo.

El PDF se guarda como `MEDIUMBLOB` y se devuelve tal cual. No se regenera al
consultarlo.

## Contrato provisional `evt.ot.confirmada` v1

P6 debe validar el origen y la ACL; Reportes no confía en un actor recibido
desde Internet. El cuerpo es el siguiente:

```json
{
  "messageId": "10000000-0000-0000-0000-000000000001",
  "tipo": "evt.ot.confirmada",
  "version": 1,
  "ocurridoEn": "2026-12-05T20:00:00Z",
  "correlationId": "50000000-0000-0000-0000-000000000001",
  "ordenId": "20000000-0000-0000-0000-000000000001",
  "actor": {
    "emisor": "https://identidad.ejemplo.invalid/realms/autotaller",
    "sujeto": "usuario-ejemplo",
    "nombre": "Recepcionista de ejemplo"
  },
  "datos": {
    "clienteNombre": "Cliente de ejemplo",
    "placa": "1234ABC",
    "mecanicoNombre": "Mecánico de ejemplo",
    "fechaCreacion": "2026-12-05T16:00:00-04:00",
    "subtotal": 100.00,
    "impuesto": 16.00,
    "total": 116.00,
    "lineas": [
      {
        "servicioId": "60000000-0000-0000-0000-000000000001",
        "nombre": "Cambio de aceite",
        "categoria": "Mantenimiento",
        "cantidad": 1,
        "precioUnitario": 100.00,
        "importe": 100.00
      }
    ]
  }
}
```

Reglas:

- `tipo` debe ser exactamente `evt.ot.confirmada`; `version` debe ser `1`.
- `messageId`, `correlationId` y `ordenId` deben ser UUID no vacíos.
- `actor.emisor` y `actor.sujeto` deben provenir de la identidad verificada.
- `datos` debe traer al menos una línea, cantidades positivas, importes no
  negativos y `total == subtotal + impuesto`.
- La huella no viaja en el JSON: el consumidor la calcula sobre el cuerpo.
- Una envolvente inválida, versión no admitida o `messageId` reutilizado con
  contenido distinto se audita y no se reencola sin límite.
- Un fallo técnico se reintenta; un resultado desconocido no se convierte en
  rechazo de negocio.

El contrato está aislado en
[`EventoConfirmacionOrden.cs`](../../../microservices/reportes/AutoTallerPro.Reportes.Application/Modelos/EventoConfirmacionOrden.cs)
para que P6 lo adapte a su envolvente definitiva.

## Persistencia MySQL

Base dedicada `reportes`, contenedor `mysql-reportes`, puerto local `3309`.
El esquema está en
[`infra/mysql/reportes/001_reportes.sql`](../../../infra/mysql/reportes/001_reportes.sql).

| Tabla | Uso |
|---|---|
| `comprobante_orden` | Snapshot del PDF por `ordenid`; estado, actor, correlación, intentos y último error. |
| `auditoria_reporte` | Bitácora de R1, R2, R3 y consultas; actor, operación, entidad, fecha UTC, resultado, código y correlación. |
| `inbox_evento` | Deduplicación por `messageid` y huella; estado `Procesando`, `Procesado` o `Fallido`. |

La instalación del esquema es explícita y separada del arranque de la API.

```powershell
docker compose -f docker-compose.yml -f docker-compose.reportes.yml up -d --wait mysql-reportes
$clienteReportes = 'MYSQL_PWD="$MYSQL_PASSWORD" exec mysql --protocol=TCP --host=127.0.0.1 --user="$MYSQL_USER" --database="$MYSQL_DATABASE"'
Get-Content -Raw infra/mysql/reportes/001_reportes.sql |
    docker compose -f docker-compose.yml -f docker-compose.reportes.yml exec -T mysql-reportes sh -ec $clienteReportes
```

Evidencia de bitácora sin endpoint público:

```sql
SELECT operacion, resultado, codigo, actoremisor, actorsujeto, entidadid, correlacionid, fecha
FROM auditoria_reporte
ORDER BY id DESC
LIMIT 20;
```

## Configuración

| Clave | Uso |
|---|---|
| `Database__Host`, `Database__Port`, `Database__Name`, `Database__User`, `Database__Password` | Conexión MySQL de Reportes. |
| `Integraciones__Gateway` | Base de los clientes HTTP de Órdenes y Servicios. |
| `Authentication__Authority`, `Authentication__MetadataAddress`, `Authentication__Audience` | JWT de Keycloak. |
| `RabbitMq__Habilitado` | Activa el consumidor. Por defecto `false` hasta que P6 publique la topología. |
| `RabbitMq__Host`, `RabbitMq__Port`, `RabbitMq__User`, `RabbitMq__Password` | Conexión al broker. |
| `RabbitMq__Exchange`, `RabbitMq__ColaConfirmacion`, `RabbitMq__RoutingConfirmacion` | Exchange, cola y routing key del evento. |

El puerto local de la API es `5106`. El `5105` pertenece al Frontend y no debe
reutilizarse.

Overlay propio para no modificar `docker-compose.yml`:

```powershell
docker compose -f docker-compose.yml -f docker-compose.reportes.yml up -d --wait ms-reportes
```

El overlay agrega `mysql-reportes`, `ms-reportes`, el volumen
`mysql-reportes-data` y el destino `ms-reportes` del Gateway. Las variables
`MYSQL_REPORTES_*`, `REPORTES_API_PORT` y `REPORTES_RABBITMQ_*` están en
`.env.example`.

## Gateway

Rutas publicadas por YARP:

- `/api/reportes/salud` → `/salud` (anónima), con `PathRemovePrefix`.
- `/api/reportes/{**catch-all}` → `ms-reportes` con política
  `PersonalAutorizado`. A diferencia de otros módulos, esta ruta conserva el
  prefijo: la API expone `/api/reportes/*` y también los alias
  `/api/reportes/r2` y `/api/reportes/r3`. La API aplica `Administrador` a
  R2/R3 y permite `Administrador`/`Recepcionista` en comprobantes.

En Docker, el overlay define
`ReverseProxy__Clusters__ms-reportes__Destinations__principal__Address=http://ms-reportes:8080/`.
Para ejecución directa con el SDK, el destino es `http://127.0.0.1:5106/`.

## Pruebas ejecutadas

```powershell
dotnet build microservices/reportes/AutoTallerPro.Reportes.Api/AutoTallerPro.Reportes.Api.csproj
dotnet test tests/AutoTallerPro.GrupoUno.Tests/AutoTallerPro.GrupoUno.Tests.csproj `
    --filter "FullyQualifiedName~ReportesP4Tests|FullyQualifiedName~ReportesApiTests|FullyQualifiedName~ArquitecturaPrimeraInstanciaTests"
dotnet test tests/AutoTallerPro.GrupoUno.Tests/AutoTallerPro.GrupoUno.Tests.csproj
```

Resultado: compilación correcta, 11 pruebas de P4 superadas y suite completa
con 166 pruebas superadas y 14 omitidas (las que requieren bases o navegador).
Las pruebas cubren evento válido, evento inválido, duplicado, snapshot
inmutable, fallo del generador, estados de consulta, PDF real con QuestPDF,
políticas de R1/R2/R3 por HTTP, correlación, bitácora y fronteras de
arquitectura. `ReportesApiTests` levanta la API real con Kestrel y el Gateway
en memoria para comprobar que `/api/reportes/*` conserva la ruta y que
`/api/reportes/salud` se reescribe a `/salud`. No se ejecutaron pruebas contra
MySQL, RabbitMQ ni las APIs de Órdenes/Servicios porque P6 aún no los publica.

## Pendientes y bloqueos

- **P6:** publicar `GET /api/ordenes-trabajo` y `GET /api/ordenes-trabajo/{id}`,
  el catálogo de Servicios por Gateway, el exchange/cola de
  `evt.ot.confirmada`, el publicador con confirmación y el servicio RabbitMQ en
  Compose. Después, activar `REPORTES_RABBITMQ_HABILITADO=true`.
- **P6:** validar la envolvente definitiva y el actor de confianza; adaptar el
  contrato provisional si cambia.
- **P5:** activar `Reportes:ComprobantesHabilitados`, usar
  `api/reportes/ordenes` y `api/reportes/resumen-servicios` (o los alias
  `/r2` y `/r3`) y montar el gráfico de R3.
- Aplicar el esquema SQL en el entorno acordado antes de arrancar la API.
- No se modificó `docker-compose.yml`, `infra/levantar-entorno.cjs` ni los
  contratos globales de `shared/Contracts`.
