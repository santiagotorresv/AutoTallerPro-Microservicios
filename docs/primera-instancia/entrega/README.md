# Entrega Primera Instancia

Informe del Grupo 1 para la rúbrica Microservicios y Sagas, con la interfaz existente conservada.

- [Informe editable Word](Informe_Primera_Instancia_AutoTallerPro.docx).
- [Informe PDF](Informe_Primera_Instancia_AutoTallerPro.pdf).
- [Fuente del informe](INFORME.md).
- [Guía de defensa con ubicaciones de código](GUIA_DEFENSA.md).
- [Resultados de verificación](evidencias/resultados.json).
- [Saga real y restauración de recursos](evidencias/saga-real.json).
- [Comprobante generado en la prueba real](evidencias/comprobante-verificacion.pdf).
- [Arquitectura combinada vectorial](diagramas/c4-combinado.svg), ampliable para consultar todas las etiquetas.

La carátula indica Universidad Católica y conserva espacios para materia, docente, paralelo e integrantes por indicación del usuario. La defensa y la carga individual al LMS requieren la participación del equipo. Los cambios deben registrarse y publicarse en Git antes de abrir el PR; este cierre técnico no ejecuta commit, push ni merge automáticamente.

## Migraciones del cierre

Son aditivas y conservan las tablas de negocio. Aplicar únicamente contra las bases del proyecto y en orden:

| Módulo | Script |
| --- | --- |
| Clientes/Vehículos | `Esquema/007_auditoria_operaciones.sql`, después de 001 a 006. En nube se aplica explícitamente a Neon. |
| Servicios | `Esquema/005_auditoria_operaciones.sql`. |
| Órdenes | `Esquema/003_auditoria_operaciones.sql`, después de 001 y 002. |
| Usuarios | `infra/mysql/usuarios/004_auditoria_operaciones.sql`. |
| Reportes | `infra/mysql/reportes/002_recuperacion_inbox.sql` y `003_auditoria_operaciones.sql`. |
| Mecánicos | `Esquema/003_auditoria_operaciones.js`; el inicializador también asegura sus índices en Atlas. |

`infra/levantar-entorno.cjs` incluye los scripts para el modo local. `--nube` conserva Neon y Atlas y no intenta ejecutar sus esquemas contra contenedores alternativos. Después de aplicar los esquemas se reconstruyen las API afectadas; no se necesita reconstruir el frontend ni el Gateway por estas correcciones.

## Verificación reproducible

```sh
dotnet restore AutoTallerPro.sln
dotnet test AutoTallerPro.sln --no-restore --disable-build-servers -m:1 -nr:false
python3 scripts/primera-instancia/verificar_rubrica.py
python3 scripts/primera-instancia/verificar_referencias.py --rabbit-contenedor autotaller-ec3-rabbitmq-1
```

El primer comando de integración usa bases temporales en los contenedores existentes de Reportes y Órdenes, sin acceder a tablas de negocio. El segundo utiliza PostgreSQL efímero y topología de RabbitMQ exclusiva. Sus controles comprueban nombres de base, proyecto y servicio. No imprimen conexiones ni contraseñas. Las pruebas omitidas por falta de infraestructura se distinguen en el resultado; no se presentan como aprobadas.

La prueba real crea una sola orden, la confirma, obtiene R1 y anula esa misma orden. Su historial se conserva. En esta instalación el saldo previo era 9 por un consumo anterior legítimo; se verificó 9 → 8 → 9, no se reinició artificialmente a 10.

## Regenerar documentos

Las herramientas de documentación no cambian las dependencias de las aplicaciones:

```sh
python3 -m venv /tmp/autotaller-documentacion-venv
/tmp/autotaller-documentacion-venv/bin/pip install python-docx markdown
npm install --prefix /tmp/autotaller-documentacion-node mermaid@11 --no-audit --no-fund
node scripts/primera-instancia/renderizar_diagramas.cjs
node scripts/primera-instancia/capturar_codigo.cjs
/tmp/autotaller-documentacion-venv/bin/python scripts/primera-instancia/generar_informe.py
node scripts/primera-instancia/exportar_informe_pdf.cjs
```

Los scripts de navegador reciben `PLAYWRIGHT_MODULE` y `CHROME_PATH` para una instalación distinta. `renderizar_diagramas.cjs` acepta `MERMAID_MODULE`. Los valores predeterminados apuntan a las herramientas temporales usadas en esta máquina; en otro sistema deben indicarse rutas propias. El HTML y el Word utilizan exclusivamente imágenes locales. Las capturas de código incluyen origen, números de línea y huella de los archivos, sin abrir archivos de entorno.
