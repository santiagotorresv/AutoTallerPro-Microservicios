# Contratos locales e integración P1/P2

Estos contratos pertenecen a los componentes entregados. El encargo P1/P2 y el DOCX fueron confirmados como base; el plan Markdown final no estaba disponible. No se han modificado `shared/Contracts` ni definido DTOs definitivos en nombre de P4/P6.

## Validación de referencias: prevalidación HTTP y paso de Saga

La Saga incorpora el comando `cmd.clientes-vehiculos.validar` y la cola `clientes-vehiculos.queue`. La comprobación HTTP siguiente conserva la prevalidación de pantalla y captura de datos; la Saga espera además la respuesta asíncrona antes de reservar recursos. [Contratos, migraciones y verificación](referencias-rabbitmq.md).

```http
GET /api/clientes-vehiculos/referencias/validar?clienteId=<uuid>&vehiculoId=<uuid>
Authorization: Bearer <access-token-de-la-sesion>
X-Correlation-Id: <uuid>
```

La ruta dentro de la API es `/referencias/validar`; YARP ya elimina `/api/clientes-vehiculos`.

```json
{
  "clienteId": "00000000-0000-0000-0000-000000000001",
  "nombreCliente": "Cliente de ejemplo",
  "vehiculoId": "00000000-0000-0000-0000-000000000002",
  "placa": "1234ABC"
}
```

Respuestas: 200 válida; 400 UUID vacío/correlación inválida; 401 sin token; 403 rol no autorizado; 404 referencia inexistente; 409 propietario incorrecto o referencia inactiva; 503 fallo de consulta a persistencia. Los errores usan ProblemDetails con `codigo`. Los mensajes internos del driver no se devuelven.

La validación es una lectura del estado actual; no reserva ni bloquea al cliente o vehículo mientras se completa la Saga. P6 debe decidir cómo tratar un cambio posterior. No corresponde incrementar/decrementar datos de Clientes para “compensar” esta lectura.

## Componentes de lectura para el host Órdenes P6

P6 debe proporcionar implementaciones reales de:

- `IListadoOrdenes.ListarAsync`: proyección de cabeceras sin precios actuales del catálogo.
- `IDetalleOrdenes.ObtenerAsync`: cabecera, líneas con ID, ServicioId, cantidad y precios/importes históricos; ausencia como `NoEncontrado`.

Los contratos `CabeceraOrden`, `DetalleOrden` y `LineaOrden` están en `ConsultasOrdenes.Application/Modelos/ContratosLectura.cs`. Incluyen referencias Cliente/Vehículo/Mecánico, estado, subtotal/impuesto/total, actor creador y datos de anulación. No son entidades persistentes ni crean propiedad de datos fuera del microservicio de Órdenes.

`ConsultaOrdenes` agrupa cabeceras idénticas, pero rechaza dos versiones contradictorias de la misma orden. El detalle verifica líneas únicas y subtotal conciliado con importes capturados. No obtiene precios del catálogo para reconstruir un histórico.

Después de registrar sus implementaciones y una `IBitacoraConsultas`, P6 puede registrar `AgregarConsultasOrdenesP1P2()` y montar un grupo con `MapearLecturasOrdenes("PersonalAutorizado")`.

```csharp
// Ejemplo de montaje, pendiente del host de P6 y de sus implementaciones de puertos.
builder.Services.AgregarConsultasOrdenesP1P2();
app.MapGroup("/api/ordenes-trabajo").MapearLecturasOrdenes("PersonalAutorizado");
```

El prefijo debe ajustarse a la ruta interna elegida por P6 y a la eliminación de prefijo de su Gateway. No se cambia YARP en esta entrega.

Los adaptadores exponen GET del grupo y GET `/{id:guid}`. Requieren política del host, obtienen actor de los claims y devuelven `X-Correlation-Id`. Los adaptadores fueron probados en TestServer; no existe aún un host de Órdenes al que se hayan conectado en producción.

## R2/R3: integración Reportes P4

Puertos adicionales:

- `ICatalogoServiciosConsulta`: catálogo de Servicios/Categorías.
- `ITokenAccesoConsulta`: access token de la sesión autenticada; no se almacena en los modelos ni se escribe en logs.
- `IBitacoraConsultas`: destino de auditoría; se proporciona `BitacoraConsultasLogger`, y P4 debe definir su destino durable.

`ClienteCatalogoServiciosHttp` consume los endpoints reales `api/servicios/servicios` y `api/servicios/categorias` usando un HttpClient cuya BaseAddress sea el Gateway. P4 debe configurar el cliente sin redirecciones automáticas y con un timeout acotado. Se propagan Bearer y correlación. Los estados 401/403/404/5xx y JSON inválido no se ocultan como listas vacías.

El host puede montar `MapearReportesP1P2("PersonalAutorizado")` sobre su grupo de Reportes:

```http
GET /api/reportes/r2?desde=2026-01-01T00:00:00Z&hastaExclusiva=2026-02-01T00:00:00Z&ordenar=fecha&descendente=false
GET /api/reportes/r2?desde=2026-01-01T00:00:00Z&hastaExclusiva=2026-02-01T00:00:00Z&ordenar=total&descendente=true
GET /api/reportes/r3?desde=2026-01-01T00:00:00Z&hastaExclusiva=2026-02-01T00:00:00Z
```

R2 incluye una fila por orden con referencias, fecha, total, estado y servicios/categorías. Su criterio se resuelve mediante `IEstrategiaOrdenR2` y tiene desempate por UUID. R2 incluye los estados que devuelve el origen dentro del período; no implica cobros confirmados.

R3 incluye exclusivamente órdenes `Confirmada`; agrupa por categoría actual. Usa `ImporteCapturado` y produce `Categorias[{categoriaId,categoria,cantidad,importe}]`, `TotalSinImpuestos` y `OrdenesConfirmadas`. P5 puede utilizar categoría/importe como etiquetas/valores de Chart.js. El resultado no incluye IVA/impuestos ni afirma que se haya cobrado el dinero.

Estados de error del adaptador: validación 400, no autenticado 401, prohibido 403, no encontrado 404, dependencia indisponible 503, datos de origen inconsistentes 502. Si la cabecera cambia entre lista y detalle se solicita actualizar el reporte con 503.

## Crear Vehículo y regresar al borrador: contrato para P5

La creación de vehículo ya devuelve su ID y ubicación HTTP. P5 debe guardar el borrador antes de navegar y utilizar esas referencias al regresar.

1. Crear un borrador con identificador opaco, ligado a `iss` + `sub` del usuario. Mantener cliente, vehículo, mecánico, líneas y cantidades en el mecanismo de borrador acordado por P5.
2. Abrir la UI existente `/Vehiculos/Crear` conservando solo el identificador del borrador y una ruta de retorno local validada.
3. Crear mediante el POST existente, con antiforgery en Razor y JWT hacia la API.
4. Recuperar el ID creado, volver al borrador del mismo actor y revalidar la referencia antes de enviar la Orden.
5. Conservar las líneas aunque el usuario cancele o falle el formulario de vehículo. No guardar access tokens en query strings ni permitir una URL externa arbitraria como retorno.

La forma exacta de persistencia del borrador, sus parámetros de navegación y su TTL son responsabilidad de P5; no se sustituyen cookies/sesiones existentes. Casos de aceptación para P5: retorno tras creación y cancelación; validación fallida sin perder el borrador; dos usuarios sin acceso al borrador ajeno; dos pestañas sin sobrescribirse; retorno externo rechazado; token vencido requiere reautenticación.

Este contrato y sus casos se entregan para integración. El flujo visual y su conservación efectiva del borrador permanecen pendientes de P5.

## Participante Servicios: reserva y liberación

El DOCX propone `saga.autotaller`, `servicios.queue`, `cmd.servicios.reservar` y `cmp.servicios.liberar`, con respuestas `evt.servicios.reservado`/`evt.servicios.rechazado`. P6 debe confirmar los esquemas y la respuesta de liberación. No se crea otro exchange, cola ni DTO global.

El adaptador P6 traduce los mensajes acordados a `SolicitudReserva` y `ContextoReserva`. Requisitos internos:

| Campo | Regla |
|---|---|
| `MessageId` | UUID estable para una misma entrega lógica |
| `OrdenId` | Identidad de negocio de la orden |
| `ReservaId` | UUID estable asignado antes de reservar; se conserva al compensar |
| `OperacionId` | UUID del paso solicitado; trazabilidad |
| `CorrelationId` | UUID para seguir la Saga |
| `Actor` | `Emisor` + `Sujeto`, obtenido de identidad verificada por P6 |
| `Version` | 1 para este contrato local |
| `Servicios` | ServicioId único por solicitud y cantidad entera positiva de unidades de recurso |

La traducción de cantidades comerciales a unidades de capacidad queda sujeta a la política aprobada. No hay capacidad inicial automática ni agenda en este componente.

### Ejemplos internos, no contrato RabbitMQ definitivo

Solicitud de reserva:

```json
{
  "Contexto": {
    "MessageId": "10000000-0000-0000-0000-000000000001",
    "OrdenId": "20000000-0000-0000-0000-000000000001",
    "ReservaId": "30000000-0000-0000-0000-000000000001",
    "OperacionId": "40000000-0000-0000-0000-000000000001",
    "CorrelationId": "50000000-0000-0000-0000-000000000001",
    "Actor": { "Emisor": "https://identidad.ejemplo.invalid/realms/autotaller", "Sujeto": "usuario-ejemplo" },
    "Version": 1
  },
  "Servicios": [{ "ServicioId": "60000000-0000-0000-0000-000000000001", "Cantidad": 3 }]
}
```

El Outbox contiene `ResultadoMensajeReserva`: EventoId estable, Operacion, Contexto, Resultado y FechaUtc. El resultado exitoso tiene esta forma (el serializador interno conserva enums numéricos):

```json
{
  "EsExitoso": true,
  "Valor": {
    "OrdenId": "20000000-0000-0000-0000-000000000001",
    "ReservaId": "30000000-0000-0000-0000-000000000001",
    "Estado": 0,
    "Servicios": [{ "ServicioId": "60000000-0000-0000-0000-000000000001", "Cantidad": 3 }]
  },
  "Error": null
}
```

Rechazo de capacidad (TipoError.Conflicto = 2):

```json
{
  "EsExitoso": false,
  "Valor": null,
  "Error": { "Codigo": "reserva.sin_cupo", "Mensaje": "No existe capacidad suficiente para todos los servicios solicitados.", "Tipo": 2 }
}
```

Para compensar se entrega `ContextoReserva` con el mismo OrdenId/ReservaId, actor verificado y nuevos MessageId/OperacionId. La respuesta conserva las cantidades originales y cambia `Estado` a 1 (`Liberada`). Los metadatos no se deducen de texto libre de un usuario anónimo.

Una liberación anticipada sobre una identidad aún no reservada responde `Liberada`, sin servicios ni incremento de capacidad, y bloquea una reserva posterior. Si ReservaId ya pertenece a otra orden, devuelve conflicto sin modificar sus recursos. Una reserva rechazada conserva su resultado: para una operación nueva de negocio se requiere una orden nueva, no cambiar el contenido de la solicitud anterior.

### Responsabilidades del consumidor/publicador P6

- Credenciales de servicio/ACL y canal de confianza. Validar el contrato definitivo y el origen del actor; no confiar simplemente en `Actor` recibido desde Internet.
- Consumo con ACK manual después del commit local (efecto + Inbox + auditoría + Outbox). Un rechazo de negocio persistido también tiene respuesta pendiente de publicación.
- Envolvente inválida/versión no admitida/MessageId reutilizado con contenido diferente: rechazar y auditar; no reencolar sin límite.
- Fallo técnico: reintento acotado y recuperación. El resultado desconocido no debe convertirse arbitrariamente en rechazo de negocio.
- Implementar `IPublicadorResultadoReserva`: publicación persistente, mensaje enrutable y publisher confirm; rechazar `Basic.Return` o pérdida de confirmación.
- Ejecutar el despachador hasta agotar pendientes. La entrega es al menos una vez y conserva EventoId; el receptor debe deduplicar.
- El confirm del broker no significa que el siguiente participante haya terminado. El orquestador espera sus eventos de resultado.
- Una reentrega con el mismo MessageId conserva su resultado histórico, aunque después se haya liberado la reserva. P6 debe correlacionar OperacionId/ReservaId con el paso y estado actual de la Saga e ignorar respuestas antiguas; nunca reactivar una orden anulada por un evento retrasado.
- Anulación: enviar los mismos identificadores de reserva y esperar confirmaciones antes de marcar la Orden como Anulada.

## Lista de activación de la entrega inicial (5 de diciembre)

La aprobación de reservas y de 10 cupos iniciales por servicio fue confirmada por el usuario el 7 de diciembre de 2026 y aplicada al entorno. Esta lista conserva las condiciones de la entrega inicial; el estado actual está en la [guía de puesta en marcha](../../grupo-1/interfaz-clientes-vehiculos.md).

1. Aprobar capacidad/unidad/dimensión de consumo con el equipo.
2. Revisar DTOs, estados, identidad, transporte y DTO de Órdenes con P4/P6.
3. Revisar/aplicar la propuesta SQL en el entorno acordado; la aprobación no ha sido dada en este encargo.
4. Configurar capacidades explícitas conservando el consumo existente; no reinicializar `disponible` en cada arranque.
5. Registrar puertos y casos de uso en el host de Servicios y arrancar consumidores/despachador en coordinación con P6.
6. Probar creación/anulación reales y obtención de R2/R3 desde dos APIs reales, con la UI P5.

## P4: montaje de Reportes

P4 monta `MapearReportesP1P2` sobre las fuentes definitivas y expone
`/api/reportes/ordenes` y `/api/reportes/resumen-servicios`, con alias `/r2` y
`/r3`. El contrato provisional de `evt.ot.confirmada` v1, la persistencia MySQL
del comprobante y la bitácora están en la
[guía de Reportes](../p4/README.md). P6 debe validar la envolvente, publicar el
evento después del commit y proporcionar la API de Órdenes por Gateway.
