SET @sql = IF(
    EXISTS(SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'categorias_servicio' AND COLUMN_NAME = 'emisorregistro'),
    'DO 0',
    'ALTER TABLE categorias_servicio ADD COLUMN emisorregistro text NULL, ADD COLUMN sujetoregistro text NULL, ADD COLUMN emisoractualizacion text NULL, ADD COLUMN sujetoactualizacion text NULL'
);
PREPARE sentencia FROM @sql;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

SET @sql = IF(
    EXISTS(SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'servicios' AND COLUMN_NAME = 'emisorregistro'),
    'DO 0',
    'ALTER TABLE servicios ADD COLUMN emisorregistro text NULL, ADD COLUMN sujetoregistro text NULL, ADD COLUMN emisoractualizacion text NULL, ADD COLUMN sujetoactualizacion text NULL'
);
PREPARE sentencia FROM @sql;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;
