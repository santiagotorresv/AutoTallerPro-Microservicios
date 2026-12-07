-- Conserva las órdenes existentes y permite el nuevo primer paso de la Saga.
BEGIN;
ALTER TABLE ordenes_trabajo DROP CONSTRAINT IF EXISTS ordenes_trabajo_paso_check;
ALTER TABLE ordenes_trabajo ADD CONSTRAINT ordenes_trabajo_paso_check
    CHECK (paso IN ('ValidarReferencia','ReservarServicios','AsignarMecanico','Finalizada','LiberarRecursos'));
-- El nombre compuesto de Clientes admite hasta 302 caracteres.
ALTER TABLE ordenes_trabajo ALTER COLUMN cliente_nombre TYPE varchar(302);
COMMIT;
