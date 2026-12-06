# Guía de integración de P5 · Órdenes y Reportes

**Rama de revisión** `feature/p5-ordenes-reportes` · **Cierre independiente** 6 de diciembre de 2026

El Frontend Razor Pages recupera el formulario de Órdenes, sus consultas y las interfaces de Reportes. El alta, la anulación y el acceso HTTP a comprobantes quedan desactivados por defecto. El listado, el detalle y los reportes de consulta indican indisponibilidad cuando Gateway todavía no expone la ruta. El flujo completo con servicios definitivos sigue pendiente.

## 1. Estructura y reutilización

| Área | Archivos del Frontend | Reutilización y adaptación |
| --- | --- | --- |
| Crear orden | [Pages/Ordenes](../../../frontend-app/Pages/Ordenes/), en particular `Crear.cshtml(.cs)`, `OrdenFormViewModel.cs`, `_ContextoNuevaOrden.cshtml`, `_LineaServicio.cshtml`, `Vehiculo.cshtml(.cs)` y `BorradoresOrden.cs` | Se recuperaron formulario, sumarios y confirmación de TallerMecanico. Ahora las líneas son de servicios, los importes del formulario son estimados y el alta relacionada usa el parcial vigente `Pages/Vehiculos/_Campos.cshtml`. |
| Buscadores | [Pages/Shared](../../../frontend-app/Pages/Shared/) y [wwwroot/js](../../../frontend-app/wwwroot/js/), en particular `_BuscadorAutocompletado.cshtml`, `BuscadorAutocompletadoModel.cs`, `autocompletado.js`, `nueva-orden.js` y `confirmar-orden.js` | Se adaptó el buscador de TallerMecanico a GUID para cliente, vehículo y servicio, y a identificadores de mecánico como texto. |
| Consultas, progreso y anulación | [Pages/Ordenes](../../../frontend-app/Pages/Ordenes/), en particular `Index.cshtml(.cs)`, `_DetalleOrden.cshtml`, `Progreso.cshtml(.cs)` y `OrdenesLectura.cs`. Scripts `ordenes.js` y `ordenes-buscador.js` | Se recuperaron listado, filtros, modal y diálogo. El detalle usa los importes históricos de P1 y el seguimiento vuelve a consultar el estado del servicio. |
| Centro de Reportes, R2 y R3 | [Pages/Reportes](../../../frontend-app/Pages/Reportes/) y [reportes.css](../../../frontend-app/wwwroot/css/reportes.css) | Se recuperaron `Pages/Reportes/Index.cshtml`, `Reportes/Ordenes/Index.cshtml` y la disposición de `Reportes/Mecanicos/Index.cshtml` y `_Resultados.cshtml` de TallerMecanico. R3 usa categorías de servicios. `reportes-filtros.js` adapta el antiguo `reporte-mecanicos.js`. Los filtros se limitan al período y opciones que las APIs reciben. |
| R1 | [Comprobante.cshtml](../../../frontend-app/Pages/Ordenes/Comprobante.cshtml), [Comprobante.cshtml.cs](../../../frontend-app/Pages/Ordenes/Comprobante.cshtml.cs), `_VisorComprobante.cshtml` y [orden-comprobante.js](../../../frontend-app/wwwroot/js/orden-comprobante.js) | Se recuperaron la vista previa, la apertura y la descarga. Razor sirve los bytes recibidos de Reportes. El archivo `comprobante-espera.html` dejó de ser necesario porque se consulta el estado del comprobante por orden. |
| Transporte y sesión | [Program.cs](../../../frontend-app/Program.cs), [CatalogosOrden.cs](../../../frontend-app/Pages/Ordenes/CatalogosOrden.cs), [ClienteOrdenes.cs](../../../frontend-app/Pages/Ordenes/ClienteOrdenes.cs), [ClienteReportes.cs](../../../frontend-app/Pages/Reportes/ClienteReportes.cs) y [SesionKeycloak.cs](../../../frontend-app/Seguridad/SesionKeycloak.cs) | Los PageModels coordinan la UI. Los clientes hacen HTTP desde el servidor. Los modelos locales representan el transporte y la presentación. La autenticación y las operaciones de negocio permanecen a cargo de Keycloak y los microservicios vigentes. |

Se mantuvieron los estilos del formulario, las tarjetas, las tablas y los diálogos. El historial, los productos, el stock y la exportación masiva del proyecto anterior quedan fuera de este alcance.

## 2. Matriz de la rúbrica

Los puntos son los de la rúbrica oficial. **Verificado** significa UI o código ejecutado con las implementaciones disponibles. **Dobles** significa comportamiento comprobado con respuestas controladas. **Pendiente** indica una evidencia que necesita los servicios definitivos. Los identificadores entre corchetes remiten a las pruebas de la sección 6.

| Criterio oficial | Puntos | Implementación y prueba | Estado de P5 y evidencia que falta |
| --- | ---: | --- | --- |
| T1 · Al menos dos buscadores | 4 | `CrearModel.OnGetSugerenciasVehiculosAsync`, `OnGetSugerenciasServiciosAsync` y `OnGetSugerenciasMecanicosAsync`. El buscador reutilizable selecciona vehículo, servicio y mecánico. [A] [B] | Verificado con APIs de catálogo en memoria, mediante YARP. |
| T1 · Acceso a otra UI para el registro relacionado | 3 | `CrearModel.OnPostNuevoVehiculoAsync`, `VehiculoModel.OnPostAsync` y `BorradoresOrden.Obtener`. Crea mediante la API vigente, regresa con el GUID y conserva líneas. [A] [B] | Verificado con la API de Vehículos. Se probaron éxito, error, cancelación y aislamiento por `iss`/`sub`. |
| T1 · Agregar, editar y eliminar registros de la relación M:N | 5 | `nueva-orden.js`, `_LineaServicio.cshtml`, `CrearModel.ValidarLineas` y `ClienteOrdenes.CrearAsync`. [A] [B] [C] | Verificado en el navegador. Envío HTTP verificado con doble. Falta contrastar con líneas persistidas por P6. |
| T1 · Datos sumariados | 1 | `CrearModel.TotalEstimado` y `nueva-orden.js` → `mostrarResumen`. Cantidad de líneas, subtotales e importe estimado. [A] [B] | Verificado en UI. Falta conciliar contra importes finales en el entorno integrado. |
| T1 · Confirmación antes de guardar | 1 | `confirmar-orden.js` y `CrearModel.OnPostGuardarAsync`. Cancelar preserva los datos y evita un POST. El servidor exige confirmación y antiforgery. [A] [B] [C] | Verificado en UI. Alta con doble y operación real pendiente. |
| T3 · Select con refresco y una fila por transacción | 2 | `IndexModel.CargarOrdenesAsync`, `Index.cshtml`, `ordenes-buscador.js`. [D] [E] [H] | Verificado con doble en Razor. El adaptador P1 se ejecutó por separado. Falta publicarlo desde el host de Órdenes. |
| T3 · Modal completo de solo lectura | 5 | `IndexModel.OnGetDetalleAsync`, `_DetalleOrden.cshtml` y `ordenes.js`. Presenta líneas, total histórico, estado y actor. [D] [E] [H] | Verificado con doble en Razor. Falta la prueba con una orden emitida por la Saga. |
| T4 · Anulación lógica y restauración de recursos | 7 | `IndexModel.OnPostAnularAsync`, `PresentacionOrden.Estado` y el diálogo de `Index.cshtml`. [D] [E] | Diálogo, permiso, cancelación y transición visual verificados con dobles. La anulación real y la restauración son evidencia de P3/P6 con P2. |
| T5 · R1 con línea gráfica del proyecto | 1 | `ComprobanteModel.OnGetArchivoAsync`, `_VisorComprobante.cshtml` y `orden-comprobante.js`. [F] [G] | Visor, apertura y descarga con un PDF de prueba. Personalización del documento real pendiente de P4. |
| T5 · R1 con cabecera, detalle, sumarios, fecha, hora y usuario | 5 | El visor utiliza `ClienteReportes.ObtenerComprobanteAsync` y mantiene el contenido recibido. [F] [G] | Entrega de bytes verificada con doble. El contenido del PDF real es evidencia de P4. |
| T5 · R1 automático tras la inserción M:N | 1 | El acceso se ofrece desde una orden confirmada. El visor separa `202`, `404`, indisponibilidad y PDF disponible. [C] [F] [G] | Estados de UI con doble. Generación automática por evento pendiente de P4/P6. |
| T5 · R2 ordenado con al menos dos microservicios | 5 | `ClienteReportes.ConsultarOrdenesAsync` y `Reportes/Ordenes/_Resultados.cshtml`. P5 envía `ordenar` y `descendente` y conserva la secuencia recibida. [F] [G] [H] | UI verificada con doble. Adaptador P1 comprobado en host de pruebas. P4/P6 deben demostrar las dos fuentes reales. |
| T5 · R3 sumarizado con gráfico y al menos dos microservicios | 5 | `ClienteReportes.ConsultarServiciosAsync` y `Reportes/Servicios/_Resultados.cshtml`. Gráfico HTML/CSS y tabla con importes y cantidades. [F] [G] [H] | UI verificada con doble. P4/P6 deben demostrar datos de Órdenes y Servicios en el entorno integrado. |
| T6 · Bitácora de Sagas y operaciones | 10 | `ClienteOrdenes.EnviarAsync` y `ClienteReportes.EnviarAsync` propagan Bearer y correlación. `_DetalleOrden.cshtml` presenta actor y fechas cuando existen. [C] [D] [F] [H] | Transporte con dobles y actor de lectura en prueba P1. Registro durable y trazabilidad de la Saga son evidencia de los servicios. |
| T6 · Strategy | 5 | `Reportes/Ordenes/Index.cshtml.cs` pasa el criterio a P1. La implementación de Strategy está en `integraciones/consultas-ordenes/AutoTallerPro.ConsultasOrdenes.Application/Estrategias/`. [F] [G] [H] | Selección por fecha o total verificada en UI con doble. Strategy pertenece a P1 y debe demostrarse con las fuentes definitivas. |
| T6 · SOLID, Clean Code y enlace al repositorio | 10 | Separación PageModel, transporte, presentación y caché. Inyección de clientes y prueba por sustitución de transporte. `PresentacionOrden` centraliza estados y `ReportePageModel` comparte validación del período. [A] [C] [D] [F] [I] | Revisión y pruebas de Frontend verificadas. La calificación y el enlace dentro del documento formal son del equipo. |

La seguridad de P5 se comprobó con antiforgery, retos OIDC sin sesión, permisos de Administrador y Recepcionista, y JWT de prueba en servidor. La protección local contra reenvíos es una garantía de UI. La idempotencia de la Saga, Outbox, gRPC y patrones de resiliencia son PLUS de la rúbrica y se evidencian aparte si se implementan.

## 3. Configuración, contratos y permisos

La base HTTP de los clientes es `GrupoUno:GatewayUrl` (`GrupoUno__GatewayUrl` como variable de entorno). Los valores predeterminados son `http://gateway:8080/` dentro del contenedor y `http://127.0.0.1:5100/` al ejecutar localmente. Órdenes y Reportes usan timeout de 20 segundos, deshabilitan redirecciones automáticas y toman el access token de la sesión en el servidor. Los handlers JSON, HTML y PDF se consultan desde el navegador por Razor, sin exponer el token.

### Catálogos publicados y verificados

| Cliente o método de P5 | Solicitud por Gateway | Respuesta utilizada |
| --- | --- | --- |
| `CatalogosOrden.VehiculosAsync` y `VehiculoAsync` | `GET /api/clientes-vehiculos/vehiculos` con `buscar` opcional y `GET /api/clientes-vehiculos/vehiculos/{id}` | Lista o vehículo con `id`, `clienteId`, `placa`, `marca`, `modelo` y `activo`. |
| `CatalogosOrden.ClientesAsync` y `PropietarioAsync` | `GET /api/clientes-vehiculos/clientes` y `GET /api/clientes-vehiculos/clientes/{id}` | Lista o ficha utilizada para el propietario y el detalle. El alta toma el GUID del propietario desde el vehículo obtenido en servidor. |
| `CatalogosOrden.CrearVehiculoAsync` | `POST /api/clientes-vehiculos/vehiculos` con `clienteId`, `placa`, `esPlacaExtranjera`, `marca`, `modelo`, `anio`, `color`, `activo`. | `201` con ID y datos del vehículo. Si está activo se selecciona al volver; si el alta falla, el borrador sigue disponible. |
| `CatalogosOrden.ServiciosAsync` y `CategoriasAsync` | `GET /api/servicios/servicios` con `buscar` opcional y `GET /api/servicios/categorias`. | Servicios con GUID, categoría, precio base, duración y actividad. Categorías con GUID y nombre. Se consultan para buscador y estimación. |
| `CatalogosOrden.MecanicosAsync` y `MecanicoAsync` | `GET /api/mecanicos/mecanicos` con `buscar` opcional y `GET /api/mecanicos/mecanicos/{id}`. | Identificador de texto y datos de nombre, especialidad y actividad. La lectura de actividad no confirma disponibilidad en la Saga. |

El endpoint de P1 `GET /api/clientes-vehiculos/referencias/validar` está disponible para el integrador de la Saga. El Frontend usa las lecturas de catálogo anteriores para resolver el propietario, y P6 debe validar de nuevo las referencias antes de persistir.

### Órdenes y Reportes

| Operación y método | Ruta por Gateway | Solicitud y respuesta usada actualmente | Estado y configuración exacta |
| --- | --- | --- | --- |
| Listado · `ClienteOrdenes.ListarAsync` | `GET /api/ordenes-trabajo` | Sin filtros de backend. `200` con arreglo `CabeceraOrden`. Los filtros de fecha, estado y búsqueda son de Razor. `401/403` muestran aviso de acceso. | Contrato P1 confirmado. `Ordenes:Ruta` = `api/ordenes-trabajo`. Falta publicar el montaje del host. |
| Detalle y progreso · `ClienteOrdenes.DetalleAsync` | `GET /api/ordenes-trabajo/{id}` | GUID y `200` con `cabecera` y `lineas` de P1. `404` se distingue de error de dependencia. El progreso se refresca en `/Ordenes/Progreso/{id}`. | Contrato P1 confirmado. Comparte `Ordenes:Ruta`. El contrato público definitivo de seguimiento debe acordarse con P6. |
| Alta · `ClienteOrdenes.CrearAsync` | `POST /api/ordenes-trabajo` | DTO provisional `SolicitudAltaOrdenProvisional` con `clienteId`, `vehiculoId`, `mecanicoId`, `lineas[{servicioId,cantidad}]`. Espera `200/201/202` con `ordenId` y `estado` como texto. Un `202` requiere `Pendiente` o `Compensando`. `400` es validación, `409/422` rechazo, `401/403` acceso, y una respuesta incompleta o fallo técnico conserva y bloquea el borrador. | Provisional. `Ordenes:CreacionHabilitada` (`Ordenes__CreacionHabilitada`) = `false`. Comparte `Ordenes:Ruta`. |
| Anulación · `ClienteOrdenes.AnularAsync` | `POST /api/ordenes-trabajo/{id}/anular` | GUID en ruta, sin cuerpo. `202` indica aceptación. `200/204` solicitan consultar la lectura actualizada. `400/422` rechazo, `409` conflicto, `401/403` acceso, `404` ausencia. Ante resultado incierto se pide refrescar el listado. | Provisional. `Ordenes:AnulacionHabilitada` (`Ordenes__AnulacionHabilitada`) = `false`. |
| R1 · `ClienteReportes.ObtenerComprobanteAsync` | `GET /api/reportes/comprobantes/{ordenId}` | GUID, `200 application/pdf` con cuerpo que comienza por `%PDF-`, `202` pendiente, `404` inexistente, `401/403` acceso y `503` indisponibilidad. | Provisional. `Reportes:RutaComprobantes` = `api/reportes/comprobantes`. `Reportes:ComprobantesHabilitados` (`Reportes__ComprobantesHabilitados`) = `false`. |
| R2 · `ClienteReportes.ConsultarOrdenesAsync` | `GET /api/reportes/ordenes` | `desde` y `hastaExclusiva` como ISO 8601, `ordenar=fecha\|total`, `descendente=true\|false`. `200` con `FilaReporteR2[]`. | Modelo P1 confirmado. Ruta pública propuesta en `Reportes:RutaR2` = `api/reportes/ordenes`. Adaptador interno `/r2`. |
| R3 · `ClienteReportes.ConsultarServiciosAsync` | `GET /api/reportes/resumen-servicios` | `desde` y `hastaExclusiva`. `200` con `categorias[{categoriaId,categoria,cantidad,importe}]`, `totalSinImpuestos` y `ordenesConfirmadas`. | Modelo P2 confirmado. Ruta pública propuesta en `Reportes:RutaR3` = `api/reportes/resumen-servicios`. Adaptador interno `/r3`. |

Los períodos de R2/R3 usan medianoche de Bolivia (UTC−4), con el día final seleccionado incluido mediante el límite exclusivo del día siguiente. Una colección vacía válida se muestra como consulta sin resultados. Un `400` indica filtro rechazado, `401/403` lo relativo al acceso, y un error de ruta, dependencia o formato se muestra como indisponibilidad. Véanse los [contratos P1/P2](../p1-p2/contratos-integracion.md) y las [opciones versionadas](../../../frontend-app/appsettings.json).

| Política actual en Razor | Pendiente con P3, P4 y P6 |
| --- | --- |
| Administrador y Recepcionista pueden crear, listar, ver detalle y consultar seguimiento. | P6 debe aplicar autorización equivalente en los endpoints públicos y usar los claims del JWT para el actor. |
| Solo Administrador puede ejecutar la anulación desde Razor. | P3/P6 deben confirmar la política de anulación y las condiciones del estado. |
| R1 admite Administrador y Recepcionista. El centro de Reportes y R2/R3 usan `SoloAdministrador`. | P4/P6 deben confirmar y aplicar el acceso a cada recurso en Gateway y Reportes. El enlace visible por rol en Razor complementa la autorización del servicio. |

## 4. Cambios al llegar los servicios definitivos

| Dueño | Cambio en el servicio o montaje | Ajuste de P5 y condición de activación |
| --- | --- | --- |
| P6 + P1 | Registrar `AgregarConsultasOrdenesP1P2`, implementar los puertos de listado, detalle y bitácora en Órdenes, y publicar ambos GET. | Ajustar `Ordenes__Ruta` solo si cambia la ruta pública. Verificar estados y representación del enum. Las lecturas actuales aceptan cadenas y los enteros 0–4 de P1. `Compensando` se admite como texto. |
| P6 | Publicar el POST, acordar cuerpo, envoltura de respuesta, errores, seguimiento y reconciliación de resultados inciertos. | Ajustar `AltaOrdenProvisional.cs`, `ClienteOrdenes.CrearAsync` o `ProgresoModel` si el contrato final difiere. El cliente actual toma el ID del cuerpo y la UI consulta el detalle con la ruta configurada en Gateway. Activar `Ordenes__CreacionHabilitada=true` después de verificar el contrato y la protección de negocio ante reintentos. |
| P3 + P6 | Publicar anulación y confirmar que espera la restauración de recursos de Servicios y Mecánicos antes de cerrar como `Anulada`. | Alinear roles y respuestas en `IndexModel.OnPostAnularAsync` y activar `Ordenes__AnulacionHabilitada=true` al probar el servicio. |
| P4 + P6 | P6 publica confirmación de la Saga. P4 genera y sirve el PDF y confirma semántica de pendiente y ausencia. | Ajustar `Reportes__RutaComprobantes` si cambia el prefijo, adaptar estados en `ClienteReportes` y activar `Reportes__ComprobantesHabilitados=true` cuando un PDF generado llegue por Gateway. |
| P4 + P6 | P4 monta `MapearReportesP1P2` con las fuentes definitivas y P6 publica las rutas. | Usar las rutas actuales si se publican los nombres del plan. Si se exponen `/api/reportes/r2` y `/api/reportes/r3`, usar `Reportes__RutaR2=api/reportes/r2` y `Reportes__RutaR3=api/reportes/r3`. No tienen interruptor. |

Las rutas configurables se escriben relativas al Gateway, sin barra inicial, host, consulta ni fragmento. Las de Reportes se mantienen bajo `api/reportes/`. Las variables se aplican al proceso del Frontend. En Docker, P6 debe transmitirlas con el mecanismo de entorno de su integración; agregarlas a `.env` por sí solo no garantiza que entren en el contenedor. Mantener los tres interruptores en `false` mientras sus operaciones no estén publicadas.

## 5. Procedimiento de extremo a extremo pendiente

1. Levantar el entorno acordado con P6 según la [guía de infraestructura](../../../infra/README.md). Verificar salud y publicación de rutas antes de activar operaciones. Usar cuentas y datos del entorno de pruebas autorizado.
2. Desde `http://127.0.0.1:5105`, iniciar sesión por Keycloak con Administrador y Recepcionista. Verificar menú, login, logout, permisos en Razor y rechazo en Gateway sin token o con rol insuficiente.
3. Buscar vehículo, servicio y mecánico. Abrir el alta relacionada, cancelar y volver para comprobar el borrador. Crear un vehículo en pruebas y comprobar retorno con el GUID. Agregar, editar y quitar líneas. Confirmar los totales estimados.
4. Cancelar la confirmación y verificar ausencia de alta. Enviar una vez, seguir `Pendiente` con **Actualizar estado**, llegar a `Confirmada` y comprobar una fila por orden y las líneas M:N persistidas. Abrir el detalle, comparar importes capturados y refrescar conservando filtros.
5. Con P6, provocar una respuesta incierta o un rechazo en el entorno autorizado. Comprobar que no se presente una confirmación falsa y que el intento incierto se pueda reconciliar por su referencia de correlación. Capturar el efecto de compensación en el servicio participante si corresponde.
6. Con P4, verificar que el comprobante pasa de pendiente a disponible tras el evento de confirmación. Abrirlo, descargarlo y comprobar logo, cabecera, líneas, sumarios, fecha, hora y actor. Usar el mismo rango en R2 por fecha y total. Verificar el total y las barras de R3 contra la consulta de origen.
7. Con P3/P6, cancelar el diálogo de anulación y comprobar que no cambia la orden. Confirmar como Administrador y observar `Anulando` y `Anulada` solo cuando lo autorice el servicio. P2/P3 aportan valores de los recursos antes y después; P6 aporta trazas por correlación, sin tokens.
8. Comprobar nuevamente los catálogos y Usuarios, y registrar los resultados en las evidencias del equipo.

**Límites del borrador.** Se guarda en la memoria de una instancia durante 45 minutos, ligado a `(iss, sub)`. Las referencias opacas se usan en navegación local. El aislamiento y el bloqueo actúan dentro de esa instancia. Reinicios, expiración o réplicas pueden perder ese estado. El identificador de intento del alta viaja como `X-Correlation-Id`, sin contrato de `Idempotency-Key` en Órdenes. P6 debe proporcionar una garantía durable y una forma de reconciliar un resultado incierto antes de habilitar escrituras reales.

## 6. Pruebas, revisión y evidencias

| Referencia | Prueba o script | Cobertura |
| --- | --- | --- |
| A | [OrdenesCreacionHttpTests.cs](../../../tests/AutoTallerPro.GrupoUno.Tests/OrdenesCreacionHttpTests.cs) · `AltaOrden_UsaCatalogosConservaBorradorYNoConfirmaUnaOrden` | Catálogos auténticos con datos en memoria, alta relacionada, validación, antiforgery, retorno y aislamiento. |
| B | [ordenes-creacion-ui.cjs](../../../tests/AutoTallerPro.GrupoUno.Tests/ordenes-creacion-ui.cjs) | Navegación y buscadores, cantidades, eliminar, sumarios, cancelación, recuperación y expiración de sesión simulada. Escritorio y móvil. |
| C | [OrdenesIntegracionHttpTests.cs](../../../tests/AutoTallerPro.GrupoUno.Tests/OrdenesIntegracionHttpTests.cs) · `AltaIntegrada_UsaGatewaySeguroConservaBorradorYConsultaElDetalleSinDuplicarElEnvio` | Alta desactivada, solicitud provisional, dos confirmaciones y un POST, `202`, seguimiento, rechazo, validación, permisos, indisponibilidad y bloqueo de reenvío. |
| D | [OrdenesConsultaHttpTests.cs](../../../tests/AutoTallerPro.GrupoUno.Tests/OrdenesConsultaHttpTests.cs) · `Ordenes_SinRutaPublicadaMuestraIndisponibilidadYConservaAlta` y `Ordenes_ConsumeProyeccionesYEsperaElEstadoRealTrasAnular` | Listado, detalle, filtros, estados, permisos y respuestas de anulación. |
| E | [ordenes-consulta-ui.cjs](../../../tests/AutoTallerPro.GrupoUno.Tests/ordenes-consulta-ui.cjs) | Refresco con filtros, modal de solo lectura, sesión expirada simulada, no envío al cancelar y estado `Anulando`. Escritorio y móvil. |
| F | [ReportesHttpTests.cs](../../../tests/AutoTallerPro.GrupoUno.Tests/ReportesHttpTests.cs) · `Reportes_SinPublicacionSeparaIndisponibilidadDeResultadosVacios` y `Reportes_RespetaContratosDeP1P2YEntregaSoloPdfDeGateway` | Rutas, permisos, criterio y período, vacíos y respuestas inválidas, PDF inline y descarga, pendientes, ausencia e indisponibilidad. |
| G | [reportes-ui.cjs](../../../tests/AutoTallerPro.GrupoUno.Tests/reportes-ui.cjs) | Centro, R2, tabla y barras de R3, vista previa, apertura en pestaña y descarga de PDF de prueba. Escritorio y móvil. |
| H | [ConsultasOrdenesHttpTests.cs](../../../tests/AutoTallerPro.GrupoUno.Tests/ConsultasOrdenesHttpTests.cs) | Ejecuta adaptadores P1/P2 en un host de pruebas con puertos bajo control de la prueba. Verifica orden, total, correlación y actor. |
| I | [GatewayRazorTests.cs](../../../tests/AutoTallerPro.GrupoUno.Tests/GatewayRazorTests.cs), [suite Frontend](../../../tests/AutoTallerPro.Frontend.Tests/) y [suite Usuarios](../../../tests/AutoTallerPro.Usuarios.Tests/) | Navegación, CRUD previo de catálogos, retos OIDC con metadata de prueba, retorno de cambio de contraseña y regresiones de Usuarios. |

**Resultados del cierre**. Solución completa con 0 errores y 0 advertencias. Grupo Uno, 157 aprobadas y 14 omitidas. Frontend, 20 aprobadas. Usuarios, 108 aprobadas y 36 omitidas. En total, **285 aprobadas, 0 fallidas y 50 omitidas**. Las 14 de Grupo Uno requieren bases aisladas de PostgreSQL, MySQL y MongoDB o reservas en MySQL; las 36 de Usuarios requieren MySQL aislado. Se ejecutaron los tres scripts Chrome desde sus pruebas anfitrionas. Los scripts no se suman como casos de .NET.

Comandos de regresión desde la raíz, con dependencias restauradas. Para ejecutar las persistencias se requiere un entorno aislado aprobado por el equipo. Esta corrida no activa esas conexiones.

```powershell
dotnet build AutoTallerPro.sln --no-restore --disable-build-servers -m:1 -nr:false
$env:GRUPO1_PRUEBAS_AISLADAS = '0'
$env:P2_MYSQL_PRUEBAS = ''
$env:AUTOTALLER_USUARIOS_TEST_MYSQL = ''
dotnet test tests/AutoTallerPro.GrupoUno.Tests/AutoTallerPro.GrupoUno.Tests.csproj --no-build --no-restore
dotnet test tests/AutoTallerPro.Frontend.Tests/AutoTallerPro.Frontend.Tests.csproj --no-build --no-restore
dotnet test tests/AutoTallerPro.Usuarios.Tests/AutoTallerPro.Usuarios.Tests.csproj --no-build --no-restore
git diff --check
```

Para incluir Chrome, antes de ejecutar la suite Grupo Uno, definir `P51_PRUEBA_NAVEGADOR`, `P52_PRUEBA_NAVEGADOR` y `P53_PRUEBA_NAVEGADOR` con la ruta del módulo Playwright disponible. `P51_CHROME`, `P52_CHROME` y `P53_CHROME` permiten indicar el ejecutable. Las variables opcionales `P51_EVIDENCIA`, `P52_EVIDENCIA` y `P53_EVIDENCIA` apuntan a un directorio existente fuera del repositorio para guardar capturas.

### Evidencias del Anexo 3

| Disponible | Pendiente para el documento y la defensa |
| --- | --- |
| Formulario y confirmación `p51-formulario.png`, `p51-confirmacion.png`, `p51-movil.png`. | Captura de la misma orden confirmada y sus líneas persistidas. |
| Listado, detalle y diálogo `p52-listado.png`, `p52-detalle.png`, `p52-anulacion.png`, `p52-listado-movil.png`, `p52-detalle-movil.png`. | Casos con servicios definitivos y restauración efectiva en los participantes. |
| Centro, R1, R2 y R3 en capturas `p53-*.png` a 1440 y 390 px, con pruebas de contratos y navegador. | Comprobante real con marca, fecha, hora y actor; trazas de dos fuentes en R2 y R3. |
| Código y pruebas de autorización, flujos parciales, roles y separación de responsabilidades. | P1 consolida el Anexo 3 con el equipo. Incluir C4 niveles 1, 2, 3 y combinado, diagramas de clases y bases, capturas de patrones y estilos, explicación de ramas/commits y enlace al [repositorio del proyecto](https://github.com/santiagotorresv/AutoTallerPro-Microservicios). |

Las capturas de navegador provienen de hosts de prueba, y las órdenes y el PDF de las capturas son de prueba. Mantener esa identificación cuando se incluyan en la evidencia formal. La entrega formal también incluye carátula, introducción, marco teórico, descripción del proyecto, conclusiones y fuentes, según la página 7 de la rúbrica. Cada integrante realiza su entrega individual en el LMS.

## 7. Cierre para el PR

- Base de revisión `f3e5f79`. Las referencias locales `main`, `origin/main` y `HEAD` coincidían al revisar. El trabajo P5 estaba en el árbol de trabajo. P1/P2 ya entraron a la base por el PR #18; sus contratos, reservas, migración y pruebas de backend no forman parte del PR de P5.
- Incluir **57 archivos de P5** verificados en el árbol de trabajo. La selección de rutas de abajo cubre el conjunto completo.
- Excluir del commit local `docs/USUARIOS_API.md` y `docs/grupo-1/bases-de-datos.md`, que tienen cambios previos ajenos a P5. Mantener capturas, temporales y credenciales fuera del commit. Revisar el índice con `git diff --cached --name-only` y `git diff --cached --check` después de seleccionar los archivos.
- **Commit propuesto** `feat(frontend): incorporar órdenes de trabajo y reportes para P5`.
- **PR propuesto** `P5 · Frontend de Órdenes de Trabajo y Reportes`, desde `feature/p5-ordenes-reportes` hacia `main`. Describir las interfaces recuperadas, la separación de contratos confirmados y provisionales, las tres operaciones desactivadas y los resultados de las suites. Condicionar la verificación extremo a extremo a las entregas de P3, P4 y P6.

| Ubicación | Archivos de P5 |
| --- | --- |
| `frontend-app/Pages/` | Todo `Ordenes/` y `Reportes/`. En `Shared/`, solo `_Layout.cshtml`, `_BuscadorAutocompletado.cshtml` y `BuscadorAutocompletadoModel.cs`. |
| `frontend-app/` | `GrupoUno/RutaGateway.cs`, `Program.cs` y `appsettings.json`. |
| `frontend-app/wwwroot/css/` | `nueva-orden.css`, `ordenes.css` y `reportes.css`. |
| `frontend-app/wwwroot/js/` | `autocompletado.js`, `confirmar-orden.js`, `nueva-orden.js`, `orden-comprobante.js`, `ordenes-buscador.js`, `ordenes.js` y `reportes-filtros.js`. |
| `tests/AutoTallerPro.GrupoUno.Tests/` | `GatewayRazorTests.cs`, `OrdenesCreacionHttpTests.cs`, `OrdenesConsultaHttpTests.cs`, `OrdenesIntegracionHttpTests.cs`, `ReportesHttpTests.cs`, `ordenes-creacion-ui.cjs`, `ordenes-consulta-ui.cjs` y `reportes-ui.cjs`. |
| `docs/primera-instancia/p5/` | `GUIA_INTEGRACION_P5.md`. |

Fuentes de alcance y puntajes. Rúbrica oficial **ARQ 1ra Instancia**, páginas 1–2 y Anexo 3, y **PLAN_FINAL_MICROSERVICIOS_SAGAS.md**, secciones 2, 5, 7–9 y 12. Usar la rúbrica para evaluar; las variantes de rutas y permisos del plan se confirman con las implementaciones definitivas.
