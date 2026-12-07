-- Preparada para revisión. Aplicar antes de desplegar la API que lee estos campos.
-- Aditiva: conserva documentos, nombres completos, propietarios, año, color y auditoría.
BEGIN;
ALTER TABLE clientes ADD COLUMN IF NOT EXISTS nombres varchar(100);
ALTER TABLE clientes ADD COLUMN IF NOT EXISTS primerapellido varchar(100);
ALTER TABLE clientes ADD COLUMN IF NOT EXISTS segundoapellido varchar(100);
ALTER TABLE clientes ALTER COLUMN nombre TYPE varchar(302);
ALTER TABLE vehiculos ADD COLUMN IF NOT EXISTS kilometraje integer CHECK (kilometraje >= 0);
ALTER TABLE vehiculos ADD COLUMN IF NOT EXISTS observaciones varchar(250);
ALTER TABLE vehiculos ALTER COLUMN anio DROP NOT NULL;
-- No se dividen nombres históricos ni se inventan kilometrajes o años.
COMMIT;
