# Bases de datos y reglas

## P1 · PostgreSQL

```mermaid
erDiagram
  clientes ||--o{ vehiculos : propietario
  clientes {
    uuid id PK
    varchar20 documento UK "normalizado a mayúsculas"
    varchar150 nombre "NOT NULL"
    varchar16 telefono "opcional"
    varchar254 correo "opcional"
    boolean activo "NOT NULL"
    timestamptz fecharegistro
    timestamptz fechaactualizacion
  }
  vehiculos {
    uuid id PK
    uuid clienteid FK "NOT NULL / ON DELETE RESTRICT"
    varchar10 placa UK "mayúsculas / sin guion"
    varchar60 marca "NOT NULL"
    varchar60 modelo "NOT NULL"
    integer anio "mínimo 1900"
    varchar40 color "opcional"
    boolean activo
    timestamptz fecharegistro
    timestamptz fechaactualizacion
  }
```

Script preparado: `microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/001_clientes_vehiculos.sql`.
Incluye transacción, `CREATE TABLE IF NOT EXISTS`, índices únicos por `upper(documento)` y `upper(placa)` e índice del propietario.
`002_placa_extranjera.sql`, en la misma carpeta, amplía `placa` a 15 caracteres y agrega `esplacaextranjera`:
la placa nacional tiene 3 o 4 números y 3 letras, y la extranjera entre 2 y 15 letras o números.
Las escrituras autenticadas guardan el emisor y el sujeto del JWT (`iss`, `sub`) para
el registro y la última actualización. La creación queda atribuida a su actor original.
PostgreSQL agrega las columnas con `004_identidad_auditoria.sql` y MySQL de Servicios
con `003_identidad_auditoria_servicios.sql`. Son migraciones aditivas y se pueden
volver a aplicar. MongoDB agrega `actorRegistro` y `actorActualizacion` al escribir
cada documento. Los documentos antiguos se pueden leer sin esos campos.

`usuarioregistro` y `usuarioactualizacion` conservan los valores históricos. Un username
histórico por sí solo no identifica inequívocamente un `(iss, sub)`, por lo que se
muestra como histórico y se conserva sin rellenar el identificador. Al editar uno de
esos registros, solo el actor de la actualización nueva puede atribuirse al JWT.
No se elimina un cliente con vehículos. Para eliminarlo, primero se eliminan o reasignan sus vehículos.
La baja física es explícita y se confirma en Razor; el campo activo permite conservar registros sin borrarlos.

El CI/NIT admite de 5 a 13 dígitos y un complemento opcional de CI como `-1A`.
Clientes recorta los bordes de documento, nombre, celular y correo antes de validar.
El CI/NIT se compara en mayúsculas y se conservan los espacios internos del nombre.
La regla de placa acepta de 3 a 5 caracteres alfanuméricos, un guion opcional y de 2 a 4 caracteres finales;
se guarda en mayúsculas y sin guion para impedir duplicados equivalentes.
Año entre 1900 y el próximo año; nombre hasta 150 caracteres; marca/modelo hasta 60; color hasta 40.
El propietario debe existir y estar activo al guardar el vehículo.

## P2 · MySQL

```mermaid
erDiagram
  categorias_servicio ||--o{ servicios : clasifica
  categorias_servicio {
    char36 id PK
    varchar100 nombre UK "NOT NULL"
    varchar500 descripcion "opcional"
    boolean activo
    datetime6 fecharegistro
    datetime6 fechaactualizacion
  }
  servicios {
    char36 id PK
    char36 categoriaservicioid FK "NOT NULL / ON DELETE RESTRICT"
    varchar120 nombre UK "NOT NULL"
    varchar500 descripcion "opcional"
    decimal12_2 preciobase "CHECK mayor o igual que cero"
    integer duracionestimada "opcional / 1 a 10080 minutos"
    boolean activo
    datetime6 fecharegistro
    datetime6 fechaactualizacion
  }
```

Script preparado: `microservices/servicios/AutoTallerPro.Servicios.Infrastructure/Esquema/001_catalogo_servicios.sql`.
Tablas InnoDB, claves UUID representadas en `char(36)` ASCII y datos `utf8mb4_0900_as_ci`.
Nombres únicos por tabla sin distinguir mayúsculas, conservando diferencias de acentuación.
Se rechaza el borrado de categorías utilizadas. La categoría debe existir y estar activa al guardar un servicio.
Precio en bolivianos, de 0 a 9999999999,99, con máximo dos decimales; no se redondea silenciosamente.
La duración es opcional; si se informa, va de 1 a 10080 minutos. Descripciones hasta 500 caracteres.
Los DDL de MySQL pueden confirmar implícitamente: el script es idempotente y no pretende ser una migración transaccional.

## P3 · MongoDB

```mermaid
classDiagram
  class mecanicos {
    ObjectId _id
    string nombres
    string apellidos
    string documento
    string|null telefono
    string|null correo
    string especialidad
    bool activo
    date fechaRegistro
    date fechaActualizacion
    int versionEsquema
  }
```

Script preparado: `microservices/mecanicos/AutoTallerPro.Mecanicos.Infrastructure/Esquema/001_mecanicos.js`.
Colección propia `mecanicos` con validación JSON Schema para nuevas instalaciones,
índice único `ux_mecanicos_documento` e índice `ix_mecanicos_nombre` por apellidos/nombres.
El identificador externo es una cadena hexadecimal de 24 caracteres y se mapea a ObjectId en Infrastructure.
Documento normalizado a mayúsculas; nombres y apellidos hasta 80 caracteres.
Especialidades admitidas: Mecánica general, Electricidad, Diagnóstico y Carrocería.
El documento incluye `versionEsquema = 1`; leer campos adicionales es compatible mediante `BsonIgnoreExtraElements`.
El script no modifica el validador de una colección ya existente: una evolución exige revisión y autorización explícitas.
No hay usuarios, contraseñas ni roles almacenados en esta colección.

## Reglas comunes

Correo opcional válido de hasta 254 caracteres. Teléfono opcional de 7 a 15 dígitos, con `+` inicial opcional;
no se permiten espacios ni guiones telefónicos. Las cadenas se recortan y los opcionales vacíos se convierten a null.
Las fechas usan UTC con precisión de milisegundos, compatible con los tres proveedores.
Los DTO de entrada no permiten cambiar Id, fecha de registro ni fecha de actualización.
Los intentos inválidos no llegan a escritura; las restricciones de la base cubren duplicados y claves foráneas en carrera.
No existe borrado en cascada ni acceso a otras bases.

## Inicialización

Los scripts no se ejecutan al arrancar una API. Están preparados para revisión de P6 y autorización antes de aplicarlos a bases del equipo.
`IF NOT EXISTS` no repara esquemas preexistentes incompatibles ni limpia duplicados: esa situación requiere un cambio específico.
En esta entrega solo se ejecutaron sobre bases efímeras propias creadas para pruebas.
No se leyó ni modificó `.env`, y no se ejecutaron migraciones sobre bases existentes.
