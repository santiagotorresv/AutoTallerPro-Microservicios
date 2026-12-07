# Primera Instancia: implementación P1/P2

Revisión del 5 de diciembre de 2026. Rama: `feature/nueva-historia-grupo-1`. Base: `0521c3c`.

**Actualización del 7 de diciembre de 2026:** se integraron P3–P6 y el usuario aprobó expresamente aplicar el esquema de reservas y configurar 10 cupos iniciales por servicio, sin agenda y con una unidad por cantidad. El esquema `004_reservas_servicios.sql` y la configuración inicial se aplicaron en la puesta en marcha, conservando los saldos existentes. Véanse la [guía P6](../p6/README.md) y la [puesta en marcha actual](../../grupo-1/interfaz-clientes-vehiculos.md). Las listas y evidencias siguientes documentan la entrega inicial del 5 de diciembre; sus pendientes corresponden a ese hito.

La integración adicional de Clientes/Vehículos como primer paso de la Saga está documentada en [referencias por RabbitMQ](referencias-rabbitmq.md), con sus dos migraciones y pruebas aisladas. Su activación en una instalación existente requiere aplicar los esquemas antes de reconstruir las APIs.

## 1. Resumen y decisiones

Se implementan componentes de P1 y P2 sobre los módulos existentes. El proceso principal confirmado por el usuario es Registro de Orden de Trabajo. El usuario confirmó utilizar el encargo P1/P2 adjunto y `Plan_1ra_Instancia_Sagas.docx`. No se encontró `PLAN_FINAL_MICROSERVICIOS_SAGAS.md`; no se ha inventado su contenido.

En la entrega inicial del 5 de diciembre, la capacidad por servicio, sin agenda, con 10 cupos iniciales y consumo de una unidad por cantidad quedó pendiente de aprobación. El núcleo recibe unidades de recurso explícitas; la configuración de 10 pertenece al arranque de P6 y fue aprobada para la puesta en marcha del 7 de diciembre.

La implementación local comprende referencias, consultas, R2/R3, Strategy y el núcleo transaccional de reservas/compensaciones con Inbox, auditoría y Outbox. La Saga completa requiere el orquestador, contratos y transporte P6, la integración Reportes P4 y la interfaz P5.

## 2. Auditoría inicial

| Área | Hallazgo inicial | Clasificación inicial |
|---|---|---|
| Git | Rama nueva basada en `0521c3c`; árbol limpio | Verificado por Git |
| Clientes/Vehículos | CRUD, identificadores UUID, activo, propietario y PostgreSQL | Implementado; regresión verificada por suite existente |
| Servicios | Catálogo con categorías, precios, estado y MySQL | Implementado; regresión verificada por suite existente |
| Seguridad | JWT Keycloak, firma/emisor/audiencia/vencimiento, políticas por rol | Implementado; pruebas HTTP existentes |
| Auditoría | Identidad `iss` + `sub` de creación/actualización; no es una bitácora completa de todas las consultas y borrados | Parcial |
| Consultas de órdenes | No existe microservicio de Órdenes ni DTO definitivo | Bloqueado por integración P6 |
| Reportes | No existe microservicio de Reportes | Bloqueado por integración P4 |
| Mensajería | No existe transporte RabbitMQ, consumidor ni topología desplegada | No implementado en la base |
| Reservas | No existen capacidad, reservas, Inbox ni Outbox de Servicios | No implementado en la base |
| Strategy | El catálogo ordena con delegados; no había estrategias explícitas para R2 | Parcial para la nueva rúbrica |
| Pruebas | Grupo 1: 98 aprobadas, 3 de persistencia omitidas al iniciar este trabajo | Ejecutado; TRX `antes-sagas-p1p2.trx` |

Fuentes revisadas: rúbrica `ARQ 1ra Instancia.pdf` (páginas 1–2 y anexos), `ARQSW T2-7.pdf`, `ARQSW T2-8.pdf`, ejemplo `SagasMicroServicios.zip`, DOCX, encargo P1/P2 y documentación/código del repositorio. El DOCX es planificación: su checklist de “Sí” no acredita código ejecutado. La Tarea 6 del DOCX dice 35 puntos, pero Bitácora 10 + Strategy 5 + SOLID 10 suman 25; prevalece la rúbrica oficial.

## 3. Implementación P1

- `ValidacionReferenciaServicio`: verifica UUID, existencia de cliente/vehículo, propietario y estados activos existentes. No modifica datos ni exige compensación.
- `ReferenciaEndpoints`: añade `GET /referencias/validar` dentro de Clientes/Vehículos; el Gateway existente conserva el prefijo `/api/clientes-vehiculos`. Reutiliza `PersonalAutorizado`. Identidad desde JWT, correlación UUID y auditoría estructurada. No acepta un nombre de actor en el cuerpo.
- `ConsultaOrdenes`: listado estable con una fila por transacción. Agrupa cabeceras idénticas y rechaza cabeceras contradictorias. Detalle de solo lectura, líneas completas, importes capturados y NotFound explícito.
- `ReporteR2Servicio`: combina proyecciones de Órdenes con catálogo de Servicios, sin acceder a sus bases. Presenta una fila por orden y sus servicios/categorías.
- `OrdenPorFecha`, `OrdenPorTotal`, `IEstrategiaOrdenR2`, `OrdenadorReporteR2`: estrategias intercambiables, selección por criterio y desempate ascendente por UUID, incluso cuando el criterio principal es descendente.
- `ConsultasOrdenEndpoints`: adaptadores HTTP integrables para listado, detalle, R2 y R3. Se probaron en un host de pruebas. P4/P6 deben montarlos en sus aplicaciones reales y proporcionar los puertos.
- El retorno desde Crear Vehículo con un borrador de Orden corresponde a P5. Se entrega contrato de navegación y casos de aceptación en `contratos-integracion.md`; no se afirma que esa pantalla ya exista.

Las bibliotecas `integraciones/consultas-ordenes/*` evitan escribir en un microservicio todavía inexistente o acoplar Reportes a los drivers de Clientes/Servicios. Application no tiene referencias a otros proyectos ni paquetes; Infrastructure proporciona adaptadores HTTP y de bitácora.

## 4. Implementación P2

`ReservaServiciosServicio` valida solicitudes y llama al puerto `IReservasServicios`. `ReservasServiciosMySql` ejecuta una transacción local `ReadCommitted` con bloqueo de la identidad de reserva y de las filas de catálogo/capacidad. Comprueba todos los servicios antes de consumir el primer cupo.

El motor funciona con la capacidad que haya configurado el propietario del módulo; no conoce turnos ni calcula una política comercial. El esquema está en `Infrastructure/Esquema/004_reservas_servicios.sql` (integrado por P6). `infra/levantar-entorno.cjs` lo aplica y siembra 10 cupos por servicio sin reiniciar el saldo disponible.

### Persistencia propuesta

| Tabla | Propósito |
|---|---|
| `capacidad_servicio` | Capacidad y disponible por servicio; sin valor predeterminado |
| `reservas_orden` | Identidad estable y resultado persistido del ciclo de la reserva |
| `detalle_reserva` | Unidades originales de cada servicio; se conserva al liberar |
| `mensajes_reserva` | Inbox por MessageId y huella de contenido |
| `auditoria_reserva` | Actor, emisor, operación, orden, reserva, mensaje, correlación, resultado y UTC |
| `outbox_reserva` | Respuestas pendientes, identidad estable del evento, intentos y arrendamiento |

### Garantías verificadas localmente

- Un rechazo por falta de capacidad no deja consumo parcial.
- Mensaje repetido: devuelve su resultado persistido y no repite el efecto.
- Mismo MessageId con otro contenido: conflicto `mensaje.reutilizado`.
- Nueva entrega con otro MessageId, pero misma orden/reserva/contenido: no consume otra vez.
- Misma orden con servicios/cantidades diferentes: conflicto `reserva.reutilizada`.
- `ReservaId` no puede pertenecer a dos órdenes; tampoco se cambia silenciosamente la reserva de una orden.
- Liberación: usa los detalles originales y el estado bloqueado. No incrementa indiscriminadamente un contador ni borra historia.
- Liberación repetida o concurrente: restaura una sola vez.
- Liberación anterior a una reserva tardía: conserva una barrera `Liberada`, sin devolver cupos inexistentes. La reserva tardía se rechaza.
- Un fallo de escritura del Outbox revierte reserva, capacidad, Inbox y auditoría. El reintento posterior puede completar la operación.
- Los conflictos transitorios de MySQL se reintentan de forma acotada; después se propagan para que el consumidor gestione la reentrega.

`Pendiente` es un estado interno durante la transacción, no un compromiso de Saga global. `Rechazada` conserva el resultado de negocio de una solicitud fallida para impedir que un reintento cambie su resultado al aparecer capacidad después. Las reservas efectivas del dominio son `Reservada` y `Liberada`.

### Outbox y transporte pendiente

`OutboxReservasMySql` reclama filas con `FOR UPDATE SKIP LOCKED` y un arrendamiento. `DespachadorOutboxReservas` entrega el evento a `IPublicadorResultadoReserva`; solo marca publicado si ese puerto confirma publicación y enrutamiento. Si se pierde la confirmación, el mismo EventoId se reentrega. El arrendamiento permite recuperar publicaciones tras reinicio.

Se verificaron la persistencia y el despachador con un publicador controlado de pruebas. **El publicador RabbitMQ, su consumidor y los publisher confirms reales los integra P6; no se afirma que el transporte esté implementado ni que la Saga completa esté verificada.**

## 5. R3, arquitectura y patrones

R3 combina las órdenes `Confirmada` dentro de `[desde, hastaExclusiva)` con el catálogo de Servicios. Agrupa los importes históricos de líneas por la categoría actual del catálogo. Excluye órdenes pendientes, rechazadas, anulando y anuladas. El total es **importe confirmado sin impuestos**, no “cobros” ni pagos realizados. No se inventa una asignación de impuestos por categoría.

Los importes sumados se concilian con el subtotal de las órdenes. Un servicio/categoría ausente, duplicados contradictorios o un cambio entre cabecera y detalle genera error explícito, no un reporte parcial con totales aparentemente correctos. P4 debe acordar si la clasificación por categoría deberá ser histórica en lugar de actual; eso requeriría un snapshot en el contrato de Órdenes.

Patrones demostrables: Strategy, Adapter, Result y Repository. Diagramas, clases y respuestas para la defensa están en `arquitectura-defensa.md`.

## 6. Pruebas y reproducción

```powershell
dotnet restore AutoTallerPro.sln --disable-parallel
dotnet build AutoTallerPro.sln --no-restore --disable-build-servers -m:1 -nr:false
dotnet test AutoTallerPro.sln --no-restore --disable-build-servers -m:1 -nr:false
python3 scripts/primera-instancia/verificar_reservas.py
```

La última orden crea un MySQL 8.4 con nombre/puerto/base/contraseña aleatorios, almacenamiento tmpfs y etiqueta exclusiva. Solo esa base con prefijo `test_p2_sagas_` admite la propuesta de esquema; se retira únicamente su contenedor al terminar. No lee `.env`, no monta volúmenes existentes ni ejecuta Compose.

Las pruebas comprueban unidad, HTTP, DTO reales del catálogo, arquitectura y persistencia MySQL. Los datos de Órdenes y el publicador del Outbox son controlados en pruebas: no equivalen a un E2E con Órdenes/Reportes/RabbitMQ.

Resultados finales:

- Compilación completa: 0 errores y 0 advertencias.
- Suite completa sin bases de prueba: 278 aprobadas, 0 fallidas y 50 omitidas (36 de MySQL Usuarios, 3 de bases previas del Grupo 1 y 11 nuevas de MySQL P2).
- Grupo 1 con MySQL P2 temporal: 161 aprobadas, 0 fallidas y 3 omitidas (las anteriores de PostgreSQL/MySQL/Mongo, que usan otro preparador). Esta ejecución incluye las 11 pruebas nuevas de persistencia P2.
- No se suman las dos ejecuciones: contienen pruebas compartidas.

Contadores y comandos efectivamente ejecutados: `evidencia/verificacion.json`. Los TRX completos se conservan localmente en `tests/*/TestResults/` y están ignorados por Git.

## 7. Matriz de la rúbrica y aceptación

| Requisito | Aporte P1/P2 | Estado de esta entrega |
|---|---|---|
| UI interactiva, buscadores y borrador | CRUD/búsqueda existentes, validador nuevo y contrato de retorno | Parcial; UI de Orden y conservación del borrador P5 |
| Saga principal | Validación de referencias y participante transaccional de Servicios | Núcleo probado; bloqueo externo P6 para transporte/orquestador y P3 para asignación |
| Select con refresco | Caso de uso y adaptador HTTP con una fila por transacción | Probado con origen de Órdenes controlado; falta montar en P6 y refresco P5 |
| Modal de detalle | Detalle completo de solo lectura, precios capturados y 404 | Adaptador probado; integración P6/P5 pendiente |
| Anulación | Liberación transaccional e idempotente y barrera contra reserva tardía | Probada en MySQL temporal; Saga de anulación P6/P3 pendiente |
| R2 | Ordenación Strategy y enriquecimiento Órdenes + Servicios | Lógica y DTO de Servicios probados; API real de Órdenes e integración P4 pendientes |
| R3 | Resumen conciliado por categoría, valores para gráfico | Lógica probada; integración de dos APIs reales P4 y gráfico P5 pendientes |
| Auditoría | Identidad/correlación en consultas; auditoría transaccional de reservas | Logs de consulta y SQL de propuesta; archivo persistente de consultas P4 pendiente |
| Strategy | Interfaz, dos estrategias, selección, empates y pruebas | Implementado y verificado |
| SOLID/Clean Code | Puertos específicos, dependencias y errores explícitos | Verificado por compilación, pruebas y revisión estática |
| R1, documento general y defensa del equipo | Evidencia P1/P2 y diagramas | R1 P4, consolidación del documento y preparación del equipo pendientes |
| PLUS | Inbox, Outbox local y despachador | Persistencia probada; publicación RabbitMQ real pendiente de P6 |

Los puntos son compartidos entre perfiles. Esta contribución no acredita por sí sola los 100 puntos del equipo.

## 8. Entrega a P3, P4, P5 y P6

- **P3:** implementar asignación/liberación del mecánico con identidad y correlación acordadas. P1/P2 no modifican su módulo.
- **P4:** integrar bibliotecas de consultas en Reportes, proporcionar el adaptador de Órdenes y el token de acceso, y acordar el almacenamiento de auditoría de consultas. R1 queda a su cargo.
- **P5:** montar listado, modal, reportes/gráfico y borrador de orden ligado al usuario; la creación de vehículos debe regresar sin perder selección ni líneas.
- **P6:** acordar DTOs definitivos, ReservaId estable, máquina de estados y contratos de mensajes; implementar consumidor/publicador confirmado, credenciales/ACL, topología, orquestador y rutas de Gateway. Revisar con P2 la propuesta SQL antes de activarla.
- **Equipo:** aprobar unidad/dimensión/capacidad y política de consumo. La propuesta de 10 cupos no se ha convertido en configuración activa.

## 9. Límites y riesgos técnicos restantes

- P6 debe obtener el actor desde la identidad autenticada y publicarlo por un canal de confianza. Un objeto `ContextoReserva` por sí solo no autentica un mensaje.
- Las envolventes inválidas y MessageId reutilizados con otro contenido requieren rechazo/auditoría en el adaptador P6; no deben entrar en reintentos ilimitados.
- Un fallo técnico incierto se reintenta; no se debe convertir automáticamente en un fallo de negocio ni declarar anulada una orden antes de recibir las confirmaciones.
- Los reportes hacen una consulta de detalle por orden y cargan el catálogo; para grandes volúmenes P4/P6 deberán ofrecer lectura por lote/paginación y una política de snapshots. La comprobación de cabecera/detalle no aporta aislamiento global entre servicios.
- No hay una base ni API de Órdenes para comprobar contratos finales, históricos y cancelación real.
- No se activan consumidores, rutas compartidas ni scripts SQL de propuesta en los servicios actuales. Se requiere integración explícita.
- La bitácora estructurada de consultas necesita un destino durable definido por P4/operación. Las validaciones previas al caso de uso no equivalen a una operación de negocio persistida en MySQL.

## 10. Evidencias para la defensa

1. Abrir Strategy y mostrar que fecha/total producen orden distinto sobre los mismos datos y que el empate conserva el UUID.
2. Mostrar el caso de uso de referencias y su endpoint protegido; la identidad viene de `iss`/`sub`.
3. Mostrar la transacción de `ReservasServiciosMySql`: validación bajo bloqueo, consumo condicional, Inbox, auditoría y Outbox antes de Commit.
4. Mostrar que Liberar recupera `detalle_reserva` y cambia de estado sin eliminarlo.
5. Ejecutar `verificar_reservas.py` y capturar los resultados de concurrencia, rollback, duplicados y Outbox. Las capturas deben identificar que es un entorno de pruebas aislado.
6. Capturar los diagramas de `arquitectura-defensa.md` y el resultado de compilación y TRX.
7. Tras integrar P4–P6, obtener evidencias nuevas de RabbitMQ real, creación/anulación de Orden y gráfico; las pruebas actuales no sustituyen esas capturas.

## 11. Estado Git

Cambios de trabajo en `feature/nueva-historia-grupo-1`; no se realizan commits, push, merge ni cambios de rama en este encargo. No se modifican `.env`, Keycloak, Gateway, Compose, P3 ni P4. La solución añade dos bibliotecas de integración y el proyecto de pruebas referencia esas bibliotecas y la propuesta SQL.

## 12. Estado final

El núcleo P1/P2 está implementado con pruebas locales y de MySQL aislado. La capacidad y los contratos siguen siendo propuestas donde se ha indicado expresamente. La puesta en marcha completa depende de la aprobación del equipo y de P3–P6. La historia de usuario del equipo no se declara terminada ni se presenta una Saga E2E inexistente.
