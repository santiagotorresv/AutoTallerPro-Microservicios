# Guía de defensa Primera Instancia

La defensa individual exige explicar el flujo y localizar el código; leer esta guía no sustituye comprenderlo. Las líneas siguientes se calcularon desde el código de esta entrega y pueden desplazarse después de editar.

## Demostración del proceso

1. Abrir `http://127.0.0.1:5105` e iniciar sesión con la cuenta local autorizada.
2. Mostrar Clientes, Vehículos, Servicios y Mecánicos sin errores. No confundir las bases locales alternativas detenidas con las API activas que usan Neon y Atlas.
3. Crear una orden con un vehículo activo, mecánico disponible y un servicio con cupos; modificar cantidad, quitar y volver a agregar una línea, mostrar total y confirmación.
4. En RabbitMQ `http://localhost:15672/#/queues`, mostrar las cinco colas y sus consumidores. Los contadores pueden quedar en cero porque los mensajes se procesan rápidamente.
5. Esperar Confirmada, abrir el detalle y el PDF. Mostrar datos generales, detalle, total, usuario, fecha y logo.
6. Abrir R2 y ordenar por fecha/total; abrir R3 y explicar el resumen y gráfico por categoría. Ambos consultan Órdenes y Servicios.
7. Anular la orden de demostración; esperar Anulada y comparar los cupos y la disponibilidad del mecánico con el valor anterior.
8. Mostrar la correlación de la orden en las bitácoras y los registros HTTP de auditoría.

## Preguntas y ubicación de código

| Pregunta | Archivo y línea |
| --- | --- |
| ¿Cuál es el creador del Factory Method? | [CreadorOperacionUsuario.cs:11](../../../microservices/usuarios/AutoTallerPro.Usuarios.Application/Fabricas/CreadorOperacionUsuario.cs#L11) |
| ¿Cuál es el creador concreto y qué construye? | [CreadorCambiosCuenta.cs:8](../../../microservices/usuarios/AutoTallerPro.Usuarios.Application/Fabricas/CreadorCambiosCuenta.cs#L8) |
| ¿Dónde se utiliza la fábrica? | [AdministracionUsuariosFacade.cs:85](../../../microservices/usuarios/AutoTallerPro.Usuarios.Application/Fachadas/AdministracionUsuariosFacade.cs#L85) |
| ¿Dónde está Strategy? | [OrdenadorReporteR2.cs:5](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Estrategias/OrdenadorReporteR2.cs#L5) |
| ¿Dónde está el puerto de Strategy? | [IEstrategiaOrdenR2.cs:4](../../../integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Estrategias/IEstrategiaOrdenR2.cs#L4) |
| ¿Dónde está el adaptador de Keycloak? | [KeycloakIdentidadesCliente.cs:11](../../../microservices/usuarios/AutoTallerPro.Usuarios.Infrastructure/Keycloak/KeycloakIdentidadesCliente.cs#L11) |
| ¿Dónde está la regla de dominio de la orden? | [OrdenTrabajo.cs:12](../../../microservices/ordenes/AutoTallerPro.Ordenes.Domain/OrdenTrabajo.cs#L12) |
| ¿Dónde se valida cliente y vehículo por Saga? | [ValidarReferenciaSagaServicio.cs:8](../../../microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Application/CasosDeUso/ValidarReferenciaSagaServicio.cs#L8) |
| ¿Dónde se evita confirmar un PDF ocupado? | [GenerarComprobanteServicio.cs:25](../../../microservices/reportes/AutoTallerPro.Reportes.Application/CasosDeUso/GenerarComprobanteServicio.cs#L25) |
| ¿Dónde se registra el usuario antes de una operación? | [AuditoriaOperacionesMiddleware.cs:36](../../../shared/Auditoria.Http/AuditoriaOperacionesMiddleware.cs#L36) |

## Respuestas que deben poder explicar

- **Factory Method:** creador abstracto, creador concreto, producto abstracto y producto concreto. Un método estático Crear no demuestra por sí solo ese patrón.
- **Hexagonal:** los casos de uso hablan con puertos; Infrastructure implementa esos contratos. Domain no importa SQL, MongoDB, ASP.NET ni RabbitMQ.
- **Saga:** el alta HTTP aceptada puede estar Pendiente; solo se confirma después de los resultados de los participantes. Una falla posterior inicia la devolución de lo consumido.
- **Clientes/Vehículos:** comprueba existencia, estado y propietario; no reserva un recurso y por eso no tiene devolución propia.
- **Idempotencia:** repetir un MessageId con la misma huella no repite efectos; reutilizarlo con otro contenido se rechaza. CorrelationId enlaza el flujo, no reemplaza todos los identificadores de idempotencia.
- **Outbox:** el commit local conserva el mensaje; su publicación se reintenta. Un consumidor puede recibirlo otra vez y debe reconocerlo.
- **Anulación:** conserva historial y espera las dos liberaciones. No debe indicar Anulada antes de devolver cupos y liberar mecánico.
- **Keycloak:** OIDC autentica; JWT valida firma, emisor, audiencia y vigencia; los roles autorizan. La auditoría identifica por iss + sub, no por una contraseña ni un nombre mutable.
- **Datos:** cada microservicio accede únicamente a su base. Los reportes combinan resultados de API, no conexiones SQL a las bases de Órdenes o Servicios.
- **Auditoría:** se guarda el inicio antes de mutar y luego el resultado. Una caída deja EnCurso; no se inventa un éxito. No se guardan tokens, cuerpos ni contraseñas.
- **PDF:** un Inbox ocupado debe reintentarse; un ya procesado puede confirmarse como duplicado. El primer comprobante generado se conserva.

## Antes de entregar

Completar los espacios de la carátula. Registrar y publicar los cambios en la rama y abrir el PR; esta tarea de cierre no ejecuta Git por sí sola. Cada integrante debe subir el documento al LMS y preparar su defensa. Mantener el entorno listo antes del turno, como exige la rúbrica.
