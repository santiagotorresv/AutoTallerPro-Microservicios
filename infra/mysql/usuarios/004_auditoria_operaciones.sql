CREATE TABLE IF NOT EXISTS auditoria_operaciones (
    id CHAR(36) NOT NULL PRIMARY KEY,
    actor_emisor VARCHAR(255) NOT NULL,
    actor_sujeto VARCHAR(255) NOT NULL,
    usuario VARCHAR(255) NULL,
    metodo VARCHAR(16) NOT NULL,
    ruta VARCHAR(512) NOT NULL,
    recurso_id VARCHAR(255) NULL,
    correlacion_id CHAR(36) NOT NULL,
    inicio DATETIME(6) NOT NULL,
    fin DATETIME(6) NULL,
    estado_http INT NULL,
    resultado VARCHAR(16) NOT NULL,
    INDEX ix_operaciones_actor_fecha (actor_sujeto, inicio),
    INDEX ix_operaciones_correlacion (correlacion_id),
    INDEX ix_operaciones_estado_fecha (resultado, inicio)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
