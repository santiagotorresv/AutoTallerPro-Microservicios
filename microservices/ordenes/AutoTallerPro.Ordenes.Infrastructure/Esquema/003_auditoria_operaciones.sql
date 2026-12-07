CREATE TABLE IF NOT EXISTS auditoria_operaciones (
    id VARCHAR(36) NOT NULL PRIMARY KEY,
    actor_emisor VARCHAR(255) NOT NULL,
    actor_sujeto VARCHAR(255) NOT NULL,
    usuario VARCHAR(255) NULL,
    metodo VARCHAR(16) NOT NULL,
    ruta VARCHAR(512) NOT NULL,
    recurso_id VARCHAR(255) NULL,
    correlacion_id VARCHAR(36) NOT NULL,
    inicio TIMESTAMPTZ NOT NULL,
    fin TIMESTAMPTZ NULL,
    estado_http INT NULL,
    resultado VARCHAR(16) NOT NULL,
    CONSTRAINT ck_operaciones_estado CHECK (resultado IN ('EnCurso', 'Exitoso', 'Fallido'))
);
CREATE INDEX IF NOT EXISTS ix_operaciones_actor_fecha ON auditoria_operaciones (actor_sujeto, inicio);
CREATE INDEX IF NOT EXISTS ix_operaciones_correlacion ON auditoria_operaciones (correlacion_id);
CREATE INDEX IF NOT EXISTS ix_operaciones_estado_fecha ON auditoria_operaciones (resultado, inicio);
