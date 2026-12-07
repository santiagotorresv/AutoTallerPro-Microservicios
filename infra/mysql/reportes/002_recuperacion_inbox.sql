-- Compatible con instalaciones existentes y repetición del arranque, sin modificar comprobantes.
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.columns
    WHERE table_schema=DATABASE() AND table_name='inbox_evento' AND column_name='propietario'),
    'SELECT 1', 'ALTER TABLE inbox_evento ADD COLUMN propietario CHAR(36) NULL');
PREPARE migracion FROM @ddl;
EXECUTE migracion;
DEALLOCATE PREPARE migracion;
