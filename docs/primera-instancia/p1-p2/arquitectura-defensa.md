# Arquitectura y defensa P1/P2

## Dependencias

```mermaid
flowchart LR
  P6[Host Órdenes P6] --> API[Adaptadores HTTP de consultas]
  P4[Host Reportes P4] --> API
  API --> APP[ConsultasOrdenes.Application]
  INF[ConsultasOrdenes.Infrastructure] --> APP
  APP --> PORT[Puertos de Órdenes, Catálogo y Bitácora]
  CAT[ClienteCatalogoServiciosHttp] --> PORT
  CAT --> GW[Gateway / API Servicios]
  REF[API Clientes/Vehículos] --> VAL[ValidacionReferenciaServicio]
  VAL --> CP[IClienteRepositorio e IVehiculoRepositorio]
  CP --> PG[Adaptadores PostgreSQL]
  P6M[Adaptador de mensajes P6 pendiente] --> RES[ReservaServiciosServicio]
  RES --> RP[IReservasServicios]
  MY[ReservasServiciosMySql] --> RP
  MY --> SQL[(MySQL exclusivo de Servicios)]
```

Application y Domain de P1/P2 no dependen de HTTP, RabbitMQ ni drivers. La biblioteca de consultas no referencia otro microservicio; sus proyecciones locales evitan acoplar el contexto de lectura a entidades de persistencia ajenas. No hay SQL entre bases ni referencias entre microservicios. Las pruebas de arquitectura verifican esas restricciones.

## Strategy

```mermaid
classDiagram
  class IEstrategiaOrdenR2 {
    <<interface>>
    string Criterio
    Ordenar(filas, descendente)
  }
  class OrdenPorFecha
  class OrdenPorTotal
  class OrdenadorReporteR2 {
    Ordenar(filas, criterio, descendente)
  }
  class ReporteR2Servicio {
    GenerarAsync()
  }
  IEstrategiaOrdenR2 <|.. OrdenPorFecha
  IEstrategiaOrdenR2 <|.. OrdenPorTotal
  OrdenadorReporteR2 --> IEstrategiaOrdenR2
  ReporteR2Servicio --> OrdenadorReporteR2
```

Las dos estrategias ordenan el mismo modelo por algoritmos distintos. El contexto selecciona la implementación por su criterio y el caso de uso no conoce sus detalles. Otra estrategia puede registrarse implementando la interfaz sin modificar R2.

## Reserva, commit local y publicación

```mermaid
sequenceDiagram
  participant P6 as Adaptador P6 pendiente
  participant CU as ReservaServiciosServicio
  participant DB as MySQL Servicios
  participant OUT as Despachador Outbox
  participant PUB as Publicador P6 pendiente
  P6->>CU: SolicitudReserva + identidad/correlación
  CU->>DB: BEGIN y buscar MessageId
  alt Entrega ya procesada
    DB-->>CU: Resultado persistido
  else Nueva entrega
    CU->>DB: Bloquear orden/reserva y capacidad
    CU->>DB: Validar todos los servicios
    alt Capacidad suficiente
      CU->>DB: Consumir unidades y guardar detalles
    else Rechazo de negocio
      CU->>DB: Conservar resultado sin consumo
    end
    CU->>DB: Guardar Inbox + auditoría + respuesta en Outbox
    CU->>DB: COMMIT
  end
  CU-->>P6: Resultado local durable
  Note over P6: ACK manual después del commit
  OUT->>DB: Reclamar pendiente con arrendamiento
  OUT->>PUB: EventoId estable y resultado
  PUB-->>OUT: Confirmación de publicación/enrutamiento
  OUT->>DB: Marcar publicado si conserva el arrendamiento
```

La persistencia y el despachador están probados; los participantes P6 del diagrama son puntos de integración, no componentes que ya se hayan ejecutado con RabbitMQ.

## Compensación

```mermaid
sequenceDiagram
  participant P6 as Orquestador/Adaptador P6
  participant CU as LiberarAsync
  participant DB as MySQL Servicios
  P6->>CU: OrdenId + ReservaId original
  CU->>DB: BEGIN, deduplicar y bloquear reserva
  alt Reserva activa
    CU->>DB: Leer cantidades originales y restaurar una vez
  else Ya liberada
    CU->>DB: Recuperar resultado previo sin incremento
  else Liberación anticipada
    CU->>DB: Guardar barrera Liberada, sin consumo previo
  end
  CU->>DB: Inbox + auditoría + Outbox y COMMIT
  CU-->>P6: Resultado local
  Note over P6: Esperar la respuesta de los demás participantes
```

## Preguntas para la defensa

- **¿Dónde está Strategy?** En `IEstrategiaOrdenR2`, `OrdenPorFecha`, `OrdenPorTotal` y `OrdenadorReporteR2`; lo consume `ReporteR2Servicio`.
- **¿Cuál es el caso de uso de P1?** `ValidacionReferenciaServicio.ValidarAsync`: comprueba referencias y propietario sin modificar bases ajenas.
- **¿Cuál es la frontera del hexágono?** Los casos de uso reciben puertos; PostgreSQL/MySQL y HTTP son adaptadores. Domain no conoce el broker.
- **¿Qué evita dos consumos del mismo mensaje?** `mensajes_reserva` con huella. Además, la identidad OrdenId/ReservaId y el resultado persistido evitan repetir el negocio con otro MessageId.
- **¿Qué evita sobre-reserva concurrente?** Transacción local, bloqueo de filas y UPDATE condicional. Se probaron 20 solicitudes para 10 cupos: 10 aceptadas, 10 rechazadas y disponible 0.
- **¿Qué restaura la anulación?** Las cantidades guardadas en `detalle_reserva`, solo si la reserva sigue activa; la evidencia se conserva.
- **¿Qué pasa si compensar llega primero?** Queda una barrera Liberada sin sumar cupos; una reserva tardía no consume.
- **¿Qué prueba el Outbox?** Que cambio, Inbox, auditoría y respuesta se confirman juntos. Se inyectó un fallo de escritura y todo retrocedió; el evento conserva su ID al reintentarse.
- **¿Ya funciona RabbitMQ?** Los consumidores, publicadores y el orquestador están integrados. La validación de Clientes/Vehículos también se ejecuta por RabbitMQ. La entrega actual conserva la evidencia de confirmación y anulación real.
- **¿Cómo trabajan R2/R3 con dos servicios?** Combinan los puertos de Órdenes y catálogo. El catálogo tiene adaptador HTTP probado con su API real en TestServer. El adaptador HTTP de Órdenes ya está integrado; ambos reportes funcionan a través del Gateway.
- **¿Se actualizan importes históricos con el catálogo?** Se suman los importes capturados en la orden. El catálogo aporta etiquetas/categorías actuales, no reemplaza precios de la transacción.
- **¿Dónde está el usuario?** HTTP usa `iss` y `sub` del principal autenticado; mensajería requiere que P6 los derive de una identidad verificada. MySQL guarda emisor, sujeto, correlación, orden y mensaje en la auditoría.
- **¿Por qué no declaramos toda la rúbrica cumplida?** La entrega actual incluye pruebas de Saga, reportes y restauración real; la evaluación final depende también de la documentación, la defensa individual y la presentación. Véase [el cierre de Primera Instancia](../entrega/README.md).

## Evidencia de SOLID

| Principio | Ejemplo |
|---|---|
| SRP | Referencias valida; estrategias ordenan; origen reúne datos; repositorio reserva; despachador publica |
| OCP | Incorporar otra `IEstrategiaOrdenR2` mediante registro, sin cambiar R2 |
| LSP | Puertos de lectura/recurso con resultados consistentes, usados por adaptadores y dobles controlados |
| ISP | Listado, detalle, catálogo, token, bitácora, reservas y publicación son puertos separados |
| DIP | Application depende de interfaces; Infrastructure implementa persistencia y HTTP |

## Archivos y líneas de referencia

La tabla siguiente se genera a partir del código final de esta entrega.

| Evidencia | Archivo | Línea |
|---|---|---:|
| Validación de referencias | [ValidacionReferenciaServicio.cs](../../../microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Application/CasosDeUso/ValidacionReferenciaServicio.cs#L9) | 9 |
| Endpoint protegido | [ReferenciaEndpoints.cs](../../../microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Api/Adaptadores/ReferenciaEndpoints.cs#L14) | 14 |
| Caso de uso de listado | [ConsultaOrdenes.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Consultas/ConsultaOrdenes.cs#L8) | 8 |
| Caso de uso de detalle | [ConsultaOrdenes.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Consultas/ConsultaOrdenes.cs#L21) | 21 |
| Strategy: contrato | [IEstrategiaOrdenR2.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Estrategias/IEstrategiaOrdenR2.cs#L4) | 4 |
| Strategy: fecha | [OrdenPorFecha.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Estrategias/OrdenPorFecha.cs#L4) | 4 |
| Strategy: total | [OrdenPorTotal.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Estrategias/OrdenPorTotal.cs#L4) | 4 |
| Strategy: contexto | [OrdenadorReporteR2.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Estrategias/OrdenadorReporteR2.cs#L5) | 5 |
| R2 | [ReporteR2Servicio.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Reportes/ReporteR2Servicio.cs#L9) | 9 |
| R3 | [ReporteR3Servicio.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Reportes/ReporteR3Servicio.cs#L8) | 8 |
| Adapter: HTTP catálogo | [ClienteCatalogoServiciosHttp.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Infrastructure/Http/ClienteCatalogoServiciosHttp.cs#L11) | 11 |
| Adaptadores de lectura | [ConsultasOrdenEndpoints.cs](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Infrastructure/Http/ConsultasOrdenEndpoints.cs#L26) | 26 |
| Repository: puerto | [IReservasServicios.cs](../../../microservices/servicios/AutoTallerPro.Servicios.Application/Puertos/IReservasServicios.cs#L5) | 5 |
| Reserva atómica | [ReservasServiciosMySql.cs](../../../microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Reservas/ReservasServiciosMySql.cs#L14) | 14 |
| Compensación | [ReservasServiciosMySql.cs](../../../microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Reservas/ReservasServiciosMySql.cs#L66) | 66 |
| Commit, Inbox y Outbox | [ReservasServiciosMySql.cs](../../../microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Reservas/ReservasServiciosMySql.cs#L95) | 95 |
| Publicación pendiente | [DespachadorOutboxReservas.cs](../../../microservices/servicios/AutoTallerPro.Servicios.Application/CasosDeUso/DespachadorOutboxReservas.cs#L7) | 7 |
| Result | [Resultado.cs](../../../microservices/servicios/AutoTallerPro.Servicios.Domain/Resultados/Resultado.cs#L5) | 5 |
| Esquema de reservas | [004_reservas_servicios.sql](../../../microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Esquema/004_reservas_servicios.sql#L3) | 3 |
| Concurrencia real | [ReservasPersistenciaTests.cs](../../../tests/AutoTallerPro.GrupoUno.Tests/ReservasPersistenciaTests.cs#L64) | 64 |
| Rollback real | [ReservasPersistenciaTests.cs](../../../tests/AutoTallerPro.GrupoUno.Tests/ReservasPersistenciaTests.cs#L115) | 115 |
| Arquitectura | [ArquitecturaPrimeraInstanciaTests.cs](../../../tests/AutoTallerPro.GrupoUno.Tests/ArquitecturaPrimeraInstanciaTests.cs#L10) | 10 |
