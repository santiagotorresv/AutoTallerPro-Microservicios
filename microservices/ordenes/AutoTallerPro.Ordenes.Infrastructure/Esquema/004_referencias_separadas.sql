BEGIN;
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conrelid = 'ordenes_trabajo'::regclass
            AND conname = 'ordenes_trabajo_paso_check'
            AND pg_get_constraintdef(oid) LIKE '%ValidarVehiculo%'
    ) THEN
        ALTER TABLE ordenes_trabajo DROP CONSTRAINT IF EXISTS ordenes_trabajo_paso_check;
        ALTER TABLE ordenes_trabajo ADD CONSTRAINT ordenes_trabajo_paso_check
            CHECK (paso IN ('ValidarReferencia','ValidarCliente','ValidarVehiculo','ReservarServicios',
                'AsignarMecanico','Finalizada','LiberarRecursos'));
    END IF;
END $$;
COMMIT;
