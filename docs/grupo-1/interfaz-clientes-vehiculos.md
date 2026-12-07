# Clientes y alta de vehículo: interfaz de referencia

Referencia revisada: [ArielFlowers/TallerMecanico, commit 2ac5560](https://github.com/ArielFlowers/TallerMecanico/tree/2ac5560).
Se adaptaron sus pantallas al Gateway y a los identificadores UUID de este repositorio.

## Interfaz y reglas

- Clientes: CI de 5–8 dígitos, complemento opcional de un dígito y una letra, nombres y ambos apellidos obligatorios (máximo 100 caracteres, letras y espacios), celular de ocho dígitos comenzando en 6 o 7. Se normalizan espacios, mayúsculas del complemento y presentación de nombres. Listado con nombres separados, autor, fecha boliviana, búsqueda con sugerencias y modales de alta/edición/eliminación.
- Alta de vehículo: cliente y CI, placa nacional de 3–4 dígitos y tres letras o extranjera de 2–15 letras/números, marca y modelo dependiente del catálogo original, kilometraje opcional no negativo y observaciones de hasta 250 caracteres. Se conservan las comprobaciones de duplicados y propietario activo.
- Registrar cliente conserva el vehículo incompleto en memoria durante 45 minutos, aislado por emisor y sujeto autenticado; permite cancelar y retomar, y selecciona el cliente recién creado. Funciona desde Vehículos y desde el alta alternativa de Órdenes, manteniendo el borrador de la orden.
- Los errores aparecen en la página y en el modal. Las reglas también se comprueban en el servidor; los tokens de sesión y antifalsificación permanecen activos.

El catálogo se mantiene en las dos capas independientes (Frontend y dominio de Clientes/Vehículos); una prueba compara ambos para detectar diferencias.

## Migración y puesta en marcha

Antes de desplegar esta versión de Clientes/Vehículos, revisar y ejecutar **una vez en la base PostgreSQL `clientes_vehiculos`** el archivo [005_interfaz_clientes_vehiculos.sql](../../microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/005_interfaz_clientes_vehiculos.sql). En una instalación nueva, ejecutar los esquemas 001 a 005 en orden.

El 7 de diciembre de 2026 se aplicaron los esquemas 001 a 005 a la conexión Neon configurada en este equipo, conservando los clientes y vehículos existentes. También se prepararon las colecciones e índices de Saga en Atlas. La API no aplica esquemas al iniciar: en otra base nueva deben prepararse antes del despliegue.

La migración añade nombres y apellidos, kilometraje y observaciones; amplía `nombre` a 302 caracteres y permite `anio` nulo para crear vehículos con los campos de la referencia. Conserva los años, colores, nombres completos, documentos, relaciones y auditoría anteriores. No divide automáticamente nombres históricos ni inventa datos: en la edición de un cliente antiguo se muestra el nombre anterior y se solicita completar los campos separados.

Las respuestas conservan `documento`, `nombre`, `telefono`, `correo`, `anio`, `color`, `activo` y auditoría para los consumidores actuales. Los campos nuevos son aditivos; los contratos antiguos de clientes siguen admitiendo nombre completo. El catálogo marca/modelo se exige también en escrituras directas de vehículos. Las lecturas permiten vehículos históricos fuera de catálogo; al editar deberán seleccionarse marca y modelo válidos. `anio` puede ser nulo en las nuevas respuestas; un consumidor que lo use debe tratarlo como opcional.

## Arranque en este equipo

```sh
node infra/levantar-entorno.cjs --nube
```

Este modo usa Neon y Atlas, conserva los volúmenes locales y prepara los esquemas de Usuarios, Servicios, Órdenes y Reportes. Si existe `tmp/docker-local/compose.local.yml`, lo incluye para conservar los ajustes locales de Keycloak. Las credenciales se leen de `.env` y deben coincidir con las bases persistidas.

En esta puesta en marcha el usuario aprobó expresamente el esquema de reservas y los 10 cupos iniciales por servicio, sin fecha ni turno. El arranque solo configura servicios sin capacidad previa y no reinicia el saldo de reservas existentes.

Aplicación: http://127.0.0.1:5105. El usuario y contraseña existentes están en `.env.acceso-local`.

Verificación del 7 de diciembre: 16 contenedores en ejecución, seis respuestas de salud HTTP 200 por Gateway, cuatro colas de Saga con consumidores activos e inicio de sesión en Chrome. Se comprobaron Clientes, Vehículos, Mecánicos, Servicios, Órdenes y Reportes, incluidos los nuevos modales. No se crearon órdenes de negocio durante esta verificación.

## Verificación

```sh
dotnet test tests/AutoTallerPro.GrupoUno.Tests/AutoTallerPro.GrupoUno.Tests.csproj --filter 'FullyQualifiedName~InterfazClientesVehiculosTests|FullyQualifiedName~GatewayRazorTests|FullyQualifiedName~ClientesVehiculosTests'
python3 scripts/grupo-1/verificar_interfaz_clientes.py
```

El segundo comando crea exclusivamente un PostgreSQL 17 temporal y lo elimina al terminar. No lee `.env` ni se conecta a Neon. Verifica repetición del esquema 005, conservación de datos previos, lectura/escritura de los campos nuevos, kilometraje no negativo y duplicados.

La prueba de navegador está en [clientes-vehiculos-ui.cjs](../../tests/AutoTallerPro.GrupoUno.Tests/clientes-vehiculos-ui.cjs). Se activa en la prueba HTTP mediante `P1_UI_PLAYWRIGHT` (ruta a `playwright-core`) y `P1_UI_CHROME` (ejecutable Chrome); `P1_UI_EVIDENCIA` es una carpeta opcional para capturas. Usa APIs con repositorios de prueba y una sesión exclusiva de pruebas; no usa cuentas ni datos reales.
