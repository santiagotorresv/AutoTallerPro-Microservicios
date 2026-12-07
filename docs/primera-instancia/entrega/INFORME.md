# Informe Primera Instancia AutoTaller Pro

**Universidad Católica**

**Materia:** ______________________________

**Paralelo:** ______________________________

**Docente:** ______________________________

**Grupo:** 1

**Integrantes:**

____________________________________________________________

____________________________________________________________

____________________________________________________________

____________________________________________________________

____________________________________________________________

____________________________________________________________

**Fecha:** 7 de diciembre de 2026

## 1 Introducción

AutoTaller Pro administra clientes, vehículos, servicios, personal técnico y órdenes de trabajo. Esta entrega implementa el registro y la anulación de órdenes mediante una Saga orquestada, con datos independientes por microservicio, autenticación centralizada y reportes. El objetivo es mantener la coherencia entre la orden, los cupos de servicios y la asignación del mecánico cuando existen errores, reintentos o mensajes repetidos.

La solución conserva la interfaz Razor Pages existente. Los cambios de cierre se concentran en los adaptadores de backend, la auditoría de operaciones y la recuperación del comprobante. La validación de cliente y vehículo también participa por RabbitMQ antes de consumir recursos. El código de negocio y las evidencias de ejecución constituyen la base de esta entrega; la calificación y la defensa corresponden al docente y al equipo.

## 2 Marco teórico

Un microservicio concentra una capacidad de negocio y administra sus datos mediante interfaces públicas. La independencia de datos evita uniones SQL y transacciones que atraviesen bases de otros módulos. AutoTaller Pro aplica persistencia políglota: PostgreSQL para Clientes/Vehículos y Órdenes, MySQL para Servicios, Usuarios y Reportes, y MongoDB para Mecánicos. C# y .NET 10 implementan los servicios; Razor Pages presenta la aplicación; YARP enruta las solicitudes. SQL define las restricciones relacionales y JavaScript permite interacción en las vistas ya existentes.

La arquitectura hexagonal separa casos de uso, puertos y adaptadores. Clean Architecture conserva las reglas de negocio en el centro y orienta las dependencias hacia ellas. En este proyecto `Application` depende de `Domain`; `Infrastructure` implementa los puertos; `Api` compone los objetos concretos. Los drivers SQL, MongoDB, HTTP y RabbitMQ no entran en el dominio. La división sigue el principio de un modelo de dominio propio por contexto, explicado por [Microsoft](https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/microservice-domain-model).

Una Saga coordina transacciones locales y aplica compensaciones cuando no se puede completar la operación. El orquestador de Órdenes decide el siguiente paso; los participantes publican resultados. La compensación devuelve los recursos efectivamente consumidos, sin eliminar el historial de la orden. Esta forma de coordinación y su diferencia frente a una transacción ACID distribuida se describen en [Saga distributed transactions pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/saga).

La entrega de mensajes puede repetirse. La idempotencia reconoce identificadores y huellas para evitar efectos duplicados. Outbox conserva mensajes junto con la transacción local y los publica después del commit. Inbox registra respuestas procesadas. Los ACK de consumo se envían después del trabajo durable; una entrega aún en procesamiento no debe confirmarse como terminada. Véase [RabbitMQ Reliability Guide](https://www.rabbitmq.com/docs/reliability). Esto produce efectos idempotentes sobre entrega al menos una vez; no supone entrega exactamente una vez.

Strategy intercambia algoritmos bajo una interfaz común; aquí ordena R2 por fecha o total. Factory Method permite que un creador abstracto delegue la construcción a sus subclases; aquí crea operaciones administrativas de Usuarios. Facade ofrece una entrada que coordina varios servicios; Adapter traduce entre un puerto del sistema y una dependencia externa. Result representa resultados esperados sin usar excepciones para toda validación. Repository encapsula persistencia. Las implementaciones Singleton del contenedor DI gestionan el ciclo de vida de clientes técnicos, como MongoClient; no se confunden con el Factory Method del dominio de Usuarios.

Keycloak implementa OpenID Connect. La aplicación autentica al usuario, conserva la sesión y transporta el access token hacia las API. Cada API valida firma, emisor, audiencia, vigencia y permisos. La identidad de auditoría se conserva como `iss` y `sub`, acompañada del nombre de usuario cuando está disponible. Las contraseñas e identidades de Keycloak no se copian mediante Git ni se consultan directamente desde la base de Usuarios. Los endpoints del proveedor se documentan en [Keycloak OpenID Connect](https://www.keycloak.org/securing-apps/oidc-layers).

## 3 Contexto y requisitos funcionales

Una orden combina un cliente y su vehículo, un mecánico y varios servicios con cantidades. Si se guardara únicamente la orden, una falta de cupos o una asignación incompatible podría dejar datos incoherentes. La solución registra estados intermedios y espera la respuesta de cada participante antes de confirmar.

| Identificador | Requisito funcional |
| --- | --- |
| RF01 | Administrar clientes y vehículos con identidad, placa y reglas de validación. |
| RF02 | Administrar categorías y servicios con precios y estado activo. |
| RF03 | Administrar mecánicos y asignarlos con exclusividad mientras exista una asignación activa. |
| RF04 | Autenticar y autorizar Administrador y Recepcionista con Keycloak. |
| RF05 | Seleccionar vehículo, mecánico y servicios desde buscadores; editar cantidades, quitar líneas, revisar totales y confirmar el envío. |
| RF06 | Validar por RabbitMQ que cliente y vehículo existen, están activos y mantienen su relación de propiedad. |
| RF07 | Reservar cupos de servicios de forma atómica e idempotente. |
| RF08 | Confirmar la orden solo después de la reserva y la asignación; compensar ante rechazo posterior. |
| RF09 | Consultar y refrescar una fila general por orden y abrir el detalle completo en un modal de solo lectura. |
| RF10 | Anular una orden confirmada y esperar la devolución de cupos y liberación del mecánico antes de marcarla Anulada. |
| RF11 | Generar el comprobante PDF automático R1; producir R2 ordenado y R3 resumido con gráfico consultando Órdenes y Servicios. |
| RF12 | Registrar identidad, fecha, operación, recurso, correlación y resultado en la base del microservicio responsable. |

La regla de capacidad aprobada es de 10 cupos iniciales por servicio sin configuración, sin agenda por fecha o turno. Cada unidad de cantidad consume un cupo. El arranque no reinicia saldos de servicios ya configurados. Una reserva insuficiente se rechaza sin consumo parcial; la liberación usa las cantidades registradas para la orden y no aumenta el saldo al repetir el comando.

## 4 Diseño arquitectónico

Los diagramas representan los niveles de contexto, contenedores y componentes del modelo C4. La vista combinada reúne esos niveles e identifica las tecnologías por microservicio. C4 emplea distintos niveles de detalle para comunicar la estructura, según su [documentación oficial](https://c4model.com/diagrams).

![C4 nivel 1 contexto](diagramas/c4-contexto.png)

![C4 nivel 2 contenedores](diagramas/c4-contenedores.png)

![C4 nivel 3 componentes de Órdenes](diagramas/c4-componentes.png)

![Arquitectura combinada](diagramas/c4-combinado.png)

La vista de componentes se desarrolla en Órdenes porque concentra la transacción muchos a muchos y el orquestador. La vista combinada muestra también las fronteras Api, Application, Domain e Infrastructure de los demás módulos. Las flechas discontinuas representan implementación de puertos o referencias lógicas, no consultas SQL a bases ajenas.

![Dependencias de puertos y adaptadores](diagramas/hexagonal.png)

![Dominio y transiciones de la orden](evidencias/codigo-dominio.png)

![Caso de uso con puertos sin drivers](evidencias/codigo-puertos.png)

Los proyectos `shared/Auditoria` y `shared/Auditoria.Http` contienen, respectivamente, contratos técnicos sin drivers y el adaptador HTTP de auditoría. No comparten entidades de negocio ni conexiones a bases. Cada Infrastructure implementa el contrato contra su propia persistencia. Esto evita introducir dependencias ASP.NET en los dominios.

## 5 Registro anulación y mensajería

![Secuencia de la Saga](diagramas/saga.png)

El alta comienza con prevalidación HTTP para obtener los datos mostrados en la orden. La comprobación asíncrona de Clientes/Vehículos actúa como primer paso de la Saga antes de reservar. La orden y su mensaje saliente se guardan junto con su bitácora en PostgreSQL. Cada respuesta debe corresponder con orden, paso y correlación; los eventos repetidos no repiten la transición.

| Cola | Responsabilidad |
| --- | --- |
| `clientes-vehiculos.queue` | Consumir `cmd.clientes-vehiculos.validar` y responder validado o rechazado. |
| `servicios.queue` | Reservar y liberar cantidades por orden. |
| `mecanicos.queue` | Asignar y liberar al mecánico de la orden. |
| `ordenes.queue` | Procesar los resultados y avanzar o compensar la Saga. |
| `reportes.ot.confirmada` | Consumir la confirmación y generar R1. |

La existencia de una cola por sí sola no demuestra una Saga. La evidencia debe mostrar el comando recibido, el cambio durable de cada participante y el resultado del proceso. Clientes/Vehículos no consume cupos ni bloquea registros; por eso no requiere una compensación de recursos propia. Su resultado y la identidad del usuario quedan en `auditoria_referencia`.

Ante un fallo posterior a la reserva se libera Servicios. Cuando existe una asignación, también se libera Mecánicos. Durante la anulación la orden permanece `Anulando` hasta recibir las confirmaciones correspondientes. La orden anulada y sus detalles se conservan como historial; no se ejecuta un borrado físico de la transacción principal.

La prueba real de esta entrega se registra en `evidencias/saga-real.json`. Se conserva la orden de verificación anulada y su comprobante. Las capturas muestran la misma interfaz existente durante confirmación, consulta y anulación.

![Confirmación en la interfaz existente](evidencias/saga-confirmacion.png)

![Detalle de la orden de verificación](evidencias/saga-detalle.png)

![Orden anulada en el listado](evidencias/saga-anulada.png)

![Cinco colas con consumidores](evidencias/rabbitmq.png)

## 6 Patrones de diseño y evidencia en código

### Strategy

`OrdenadorReporteR2` delega a `IEstrategiaOrdenR2`. `OrdenPorFecha` y `OrdenPorTotal` implementan el algoritmo correspondiente; se seleccionan mediante el criterio recibido. Agregar una estrategia no exige introducir otro bloque condicional dentro del contexto. El propósito coincide con la familia de algoritmos intercambiables descrita en [Strategy](https://refactoring.guru/design-patterns/strategy).

![Clases de Strategy](diagramas/patron-strategy.png)

![Implementación de Strategy](evidencias/codigo-strategy.png)

### Factory Method

`CreadorOperacionUsuario` es el creador abstracto. Su método `CrearOperacion` devuelve `EjecucionOperacionUsuario`, el producto abstracto. `CreadorCambiosCuenta` construye `AdministracionUsuariosServicio`; `CreadorReenvioInvitacion` construye su producto anidado `ReenvioInvitacion`. La fachada utiliza el contrato del creador. La herencia y la sobrescritura permiten distinguir este patrón de un método estático que simplemente llama a un constructor. Véase [Factory Method](https://refactoring.guru/design-patterns/factory-method).

![Clases de Factory Method](diagramas/patron-factory.png)

![Creador abstracto y producto](evidencias/codigo-factory.png)

![Creador concreto](evidencias/codigo-factory-concreto.png)

### Facade

`AdministracionUsuariosFacade` coordina validaciones de identidad, ficha administrativa, selección del creador y ejecución de la operación. Los endpoints utilizan esta entrada sin coordinar directamente todos los componentes técnicos.

![Clases de Facade](diagramas/patron-facade.png)

![Uso del creador desde la fachada](evidencias/codigo-facade.png)

### Adapter

`KeycloakIdentidadesCliente` implementa `IIdentidadesKeycloak` y traduce las operaciones a la API administrativa de Keycloak. El núcleo trabaja con un puerto y resultados propios. Los adaptadores de auditoría aplican la misma separación: el contrato no depende del motor de base de datos.

![Clases de Adapter](diagramas/patron-adapter.png)

![Adaptador de identidad](evidencias/codigo-adapter.png)

Los cuatro patrones exigidos se encuentran implementados en clases concretas. Repository, Result, Inbox y Outbox complementan la solución. Los dos últimos se justifican como patrones de mensajería y confiabilidad, no como sustitutos de los cuatro patrones de diseño solicitados.

## 7 SOLID y Clean Code

| Principio | Aplicación concreta |
| --- | --- |
| Responsabilidad única | El dominio valida invariantes; los casos de uso coordinan; los repositorios persisten; los consumidores traducen mensajes. |
| Abierto cerrado | R2 incorpora algoritmos mediante `IEstrategiaOrdenR2`; la selección utiliza las implementaciones registradas. |
| Sustitución | Los adaptadores de persistencia satisfacen sus puertos; las pruebas sustituyen dependencias técnicas sin cambiar los casos de uso. |
| Segregación de interfaces | Se separan lectura, persistencia, publicación, generación de PDF e identidad; la auditoría técnica expone solo inicio y cierre. |
| Inversión de dependencias | Application depende de contratos y Domain; Infrastructure implementa esos contratos. Las pruebas de arquitectura detectan drivers o HTTP dentro del núcleo. |

Se emplean nombres de negocio en español, tipos anulables y errores estructurados. Las migraciones son aditivas e idempotentes. Las funciones de validación no convierten un resultado esperado en una excepción técnica. El contenedor DI compone los adaptadores en `Program.cs`. El código no afirma que una simple respuesta `/salud` pruebe disponibilidad de la base: las pruebas funcionales y de persistencia se realizan por separado.

## 8 Bases de datos

Cada diagrama representa un esquema propio. Los identificadores de otro microservicio son referencias lógicas y no claves foráneas entre motores. La orden conserva nombre, placa, categoría y precio capturados para mantener el historial aunque cambie un catálogo.

![Clientes y Vehículos en Neon](diagramas/db-clientes.png)

![Servicios y reservas en MySQL](diagramas/db-servicios.png)

![Mecánicos y asignaciones en Atlas](diagramas/db-mecanicos.png)

![Órdenes y mensajería en PostgreSQL](diagramas/db-ordenes.png)

![Comprobantes y auditoría en MySQL](diagramas/db-reportes.png)

![Usuarios en MySQL](diagramas/db-usuarios.png)

![Persistencia externa de Keycloak](diagramas/db-identidad.png)

En MongoDB los vínculos dibujados son lógicos; la base no aplica claves foráneas relacionales. El índice único parcial de asignación activa evita asignaciones simultáneas del mismo mecánico. El diagrama de Keycloak es una vista lógica de su persistencia administrada: el sistema consume OIDC y Admin REST y no modifica sus tablas internas.

## 9 Reportes y auditoría

R1 se genera al consumir la confirmación de la orden y conserva el primer PDF durable por orden. Incluye marca, logo de herramienta, colores, identificación de orden, cliente, vehículo, mecánico, detalle, subtotal, impuesto, total, fecha y hora de generación y usuario. El comprobante es un recibo académico de la transacción, no una factura fiscal autorizada. El archivo `evidencias/comprobante-verificacion.pdf` corresponde a la prueba de esta entrega.

R2 consulta Órdenes y Servicios y entrega una lista con ordenación por fecha o total mediante Strategy. R3 consulta esos dos microservicios, resume órdenes confirmadas por categoría y presenta un gráfico de barras. No se incorporó Excel porque la rúbrica no lo exige.

![Comprobante de la prueba real](evidencias/comprobante-verificacion.png)

![Reporte R2 en la interfaz existente](evidencias/reporte-r2.png)

![Reporte R3 en la interfaz existente](evidencias/reporte-r3.png)

La recuperación de R1 distingue entre un evento completado y uno ocupado. Solo el primero admite ACK como duplicado. Un ocupado se reintenta; un arrendamiento vencido puede ser reclamado. Un propietario anterior no puede cerrar el trabajo de su sucesor. Los errores previos al generador también liberan el Inbox para reintentar. Las escrituras tardías no sustituyen un comprobante generado ni lo convierten en Fallido.

![Recuperación del Inbox](evidencias/codigo-recuperacion.png)

La auditoría HTTP guarda el inicio antes de ejecutar la operación y el cierre después. El registro incluye `iss`, `sub`, nombre de usuario, método, plantilla de ruta, identificador de recurso, correlación, fecha y estado HTTP. No guarda cuerpos, parámetros de búsqueda, tokens ni contraseñas. Los registros permanecen aunque el recurso se elimine. El cierre usa un límite propio de tiempo y registra 499 si el cliente se desconecta, independientemente de la cancelación del navegador. Si falla el registro inicial, la mutación no se ejecuta. Si el proceso cae después de iniciarlo, queda `EnCurso` para revisión: no se atribuye un éxito que no fue confirmado.

Las bitácoras específicas de la Saga se mantienen además del registro HTTP. Para seguir una orden se consulta la correlación en `auditoria_orden`, `auditoria_referencia`, `auditoria_reserva`, `auditoria_mecanicos` y `auditoria_reporte`. La auditoría técnica no reemplaza la atomicidad del registro de negocio y su Outbox. En la revisión de runtime se conserva una consulta histórica de Mecánicos en estado EnCurso: no se altera su resultado sin evidencia. La prueba de desconexión verifica el cierre 499 del camino corregido.

![Registro de operaciones con identidad](evidencias/codigo-auditoria.png)

## 10 Verificación y criterios de aceptación

| Criterio de la rúbrica | Evidencia y aceptación |
| --- | --- |
| UI principal 14 puntos | Pruebas Chrome de buscadores, altas auxiliares, cantidades, quitar líneas, totales y diálogo de confirmación; frontend sin modificaciones. |
| Saga 10 puntos | Validación de referencias por RabbitMQ, reserva, asignación y Confirmada; prueba real identificada en `saga-real.json`. |
| Select y detalle 7 puntos | Refresco y una fila por orden; modal completo de solo lectura; pruebas Chrome. |
| Anulación 7 puntos | Orden Anulada solo después de ambas liberaciones; comparación antes, durante y después de los recursos. |
| Reportes 17 puntos | PDF R1 automático y conservado; R2 ordenado y R3 con gráfico, ambos con consulta de dos microservicios. |
| Bitácora 10 puntos | Bitácoras de Saga más auditoría HTTP persistida de operaciones en las seis API. |
| Strategy 5 puntos | Clases, diagrama, captura y pruebas de ordenación por fecha y total. |
| SOLID y Clean Code 10 puntos | Puertos y adaptadores, dominio independiente y pruebas de dependencias. |
| Defensa 10 puntos | Guion de demostración y preguntas por clase en `GUIA_DEFENSA.md`; evaluación individual pendiente de la presentación. |
| Documento 10 puntos | Informe, C4 niveles 1 a 3 y vista combinada, diagramas de clases y bases, capturas, repositorio, conclusiones y bibliografía. |

Las pruebas de integración utilizan bases temporales con prefijo restringido; las de navegador aisladas utilizan servidores de prueba. La demostración real se distingue de esas pruebas y conserva la orden anulada para trazabilidad. `evidencias/resultados.json` contiene el resumen de ejecuciones y sus límites. Ninguna prueba automática sustituye las preguntas individuales de la defensa.

### Ejecuciones verificadas

La suite completa terminó con **377 pruebas aprobadas, 0 fallidas y 58 omitidas**. Incluye tres casos con navegador Chrome. La verificación focalizada terminó con **22 aprobadas y 0 fallidas**, usando PostgreSQL y MySQL temporales para auditoría, exclusión del Inbox, recuperación de procesos y conservación del PDF. Las tres pruebas de integración de Clientes/Vehículos con RabbitMQ y PostgreSQL temporal también aprobaron. Estos conteos se solapan y no se suman como pruebas únicas.

La demostración real confirmó la orden `45506a0d-d088-418c-8e3b-15f842b09b96`, generó un comprobante de 48 498 bytes y anuló la misma orden. El saldo pasó de **9 a 8 y regresó a 9**; la asignación del mecánico pasó de Asignada a Liberada y volvió a estar disponible. Se conservaron los datos y la identidad de las bitácoras. La comparación SHA256 de **226 archivos fuente del frontend** confirmó que no hubo cambios en la interfaz.

## 11 Repositorio y reproducibilidad

Repositorio: [AutoTallerPro Microservicios](https://github.com/santiagotorresv/AutoTallerPro-Microservicios).

`microservices/` contiene los seis contextos de negocio, `frontend-app/` las páginas existentes, `gateway/` el proxy, `integraciones/` los contratos y casos de consulta/anulación, `shared/` contratos técnicos, `infra/` los esquemas y el arranque, `tests/` las pruebas y `docs/` las evidencias. Los cambios de cierre se trabajan en `feature/clientes-vehiculos-rabbitmq`. La entrega debe registrar los cambios y abrir el Pull Request hacia `main`; no se supone publicado lo que todavía permanece en el directorio de trabajo.

Los archivos `.env` y `.env.acceso-local` no forman parte del repositorio. En modo nube se usa Neon y Atlas; sus contenedores locales alternativos pueden permanecer detenidos. Cada integrante debe configurar sus credenciales y autorizar su IP actual en Atlas. Que un contenedor esté Running no garantiza por sí solo la conectividad TLS o los permisos de base.

Para ejecutar las pruebas de cierre se usa `python3 scripts/primera-instancia/verificar_rubrica.py`; requiere los contenedores locales de Órdenes y Reportes, crea dos bases temporales propias y las retira al finalizar. `verificar_referencias.py` verifica los participantes P1 y Órdenes con PostgreSQL temporal y topología RabbitMQ exclusiva. El arranque incluye las nuevas migraciones; en Neon se aplica explícitamente `007_auditoria_operaciones.sql` después de 001 a 006, sin reemplazar los datos existentes.

## 12 Conclusiones

La separación por microservicio permite elegir el almacenamiento adecuado y mantener las reglas junto a sus datos, pero hace necesaria una coordinación explícita de operaciones distribuidas. La Saga muestra ese compromiso: puede haber estados intermedios visibles y los recursos solo se consideran restaurados cuando los participantes lo confirman.

La aplicación de patrones tiene un propósito verificable: Strategy separa la ordenación, Factory Method crea distintas operaciones administrativas, Facade coordina el caso de uso y Adapter limita el acoplamiento con Keycloak y las bases. Los diagramas y las capturas permiten relacionar cada concepto con su clase real.

Las dificultades técnicas incluyeron diferencias entre bases locales y compartidas, autorización de IP en Atlas, conexiones TLS, reentregas y recuperación de procesos. El registro de inicio de auditoría y la distinción entre Inbox ocupado y procesado evitan perder evidencia y confirmar trabajo que no terminó. Las pruebas con persistencia real complementan las pruebas unitarias.

Como evolución se recomienda automatizar CI con servicios temporales, operar con TLS extremo a extremo, proteger las claves de sesión, supervisar bitácoras EnCurso y mensajes pendientes, y definir recuperación operacional y retención de auditoría. gRPC y Circuit Breaker pueden evaluarse si resuelven una necesidad concreta; no se presentan como implementados en esta entrega.

## 13 Bibliografía

- Microsoft. [Saga distributed transactions pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/saga). Consulta 07/12/2026.
- Microsoft. [Design a microservice domain model](https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/microservice-domain-model). Consulta 07/12/2026.
- RabbitMQ. [Reliability Guide](https://www.rabbitmq.com/docs/reliability). Consulta 07/12/2026.
- Simon Brown. [C4 model diagrams](https://c4model.com/diagrams). Consulta 07/12/2026.
- Keycloak. [Securing applications and services with OpenID Connect](https://www.keycloak.org/securing-apps/oidc-layers). Consulta 07/12/2026.
- Refactoring Guru. [Strategy](https://refactoring.guru/design-patterns/strategy) y [Factory Method](https://refactoring.guru/design-patterns/factory-method). Consulta 07/12/2026.
- Código y pruebas de AutoTaller Pro Microservicios, rama de trabajo indicada en la sección de repositorio.
- Rúbrica del docente: ARQ 1ra Instancia, Microservicios y Sagas, versión facilitada como `ARQ 1ra Instancia (2).pdf`.
