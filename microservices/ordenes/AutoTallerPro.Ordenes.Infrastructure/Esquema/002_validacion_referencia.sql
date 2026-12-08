-- Conserva las órdenes existentes y permite el nuevo primer paso de la Saga.
BEGIN;
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conrelid = 'ordenes_trabajo'::regclass
            AND conname = 'ordenes_trabajo_paso_check'
            AND pg_get_constraintdef(oid) LIKE '%ValidarReferencia%'
    ) THEN
        ALTER TABLE ordenes_trabajo DROP CONSTRAINT IF EXISTS ordenes_trabajo_paso_check;
        ALTER TABLE ordenes_trabajo ADD CONSTRAINT ordenes_trabajo_paso_check
            CHECK (paso IN ('ValidarReferencia','ReservarServicios','AsignarMecanico','Finalizada','LiberarRecursos'));
    END IF;
END $$;
-- El nombre compuesto de Clientes admite hasta 302 caracteres.
ALTER TABLE ordenes_trabajo ALTER COLUMN cliente_nombre TYPE varchar(302);
COMMIT;
