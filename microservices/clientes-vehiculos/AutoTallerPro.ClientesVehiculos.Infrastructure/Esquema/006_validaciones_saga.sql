-- Validación de solo lectura de Cliente/Vehículo: inbox, respuesta outbox y bitácora.
-- No modifica clientes ni vehículos ni consume recursos de negocio.
BEGIN;
CREATE TABLE IF NOT EXISTS validaciones_referencia (
    message_id uuid PRIMARY KEY,
    huella varchar(64) NOT NULL,
    orden_id uuid NOT NULL,
    evento_id uuid NOT NULL UNIQUE,
    cuerpo text NOT NULL,
    creado_en timestamptz NOT NULL,
    disponible_desde timestamptz NOT NULL,
    publicado_en timestamptz,
    arrendamiento uuid,
    arrendado_hasta timestamptz,
    intentos integer NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_validaciones_por_publicar ON validaciones_referencia (disponible_desde)
    WHERE publicado_en IS NULL;
CREATE TABLE IF NOT EXISTS auditoria_referencia (
    id bigserial PRIMARY KEY,
    message_id uuid NOT NULL UNIQUE REFERENCES validaciones_referencia(message_id),
    orden_id uuid NOT NULL,
    cliente_id uuid NOT NULL,
    vehiculo_id uuid NOT NULL,
    correlation_id uuid NOT NULL,
    actor_emisor varchar(512) NOT NULL,
    actor_sujeto varchar(255) NOT NULL,
    resultado varchar(100) NOT NULL,
    fecha timestamptz NOT NULL
);
COMMIT;
