CREATE TABLE IF NOT EXISTS comprobante_orden (
    ordenid CHAR(36) NOT NULL,
    estado VARCHAR(16) NOT NULL,
    pdf MEDIUMBLOB NULL,
    generadoen DATETIME(6) NULL,
    actoremisor VARCHAR(255) NULL,
    actorsujeto VARCHAR(255) NULL,
    actornombre VARCHAR(255) NULL,
    correlacionid CHAR(36) NOT NULL,
    intentos INT NOT NULL DEFAULT 0,
    ultimoerror VARCHAR(512) NULL,
    actualizadoen DATETIME(6) NOT NULL,
    PRIMARY KEY (ordenid)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS auditoria_reporte (
    id BIGINT NOT NULL AUTO_INCREMENT,
    actoremisor VARCHAR(255) NOT NULL,
    actorsujeto VARCHAR(255) NOT NULL,
    actornombre VARCHAR(255) NULL,
    operacion VARCHAR(64) NOT NULL,
    entidad VARCHAR(64) NOT NULL,
    entidadid CHAR(36) NULL,
    fecha DATETIME(6) NOT NULL,
    resultado VARCHAR(64) NOT NULL,
    codigo VARCHAR(64) NULL,
    correlacionid CHAR(36) NOT NULL,
    PRIMARY KEY (id),
    INDEX ix_auditoria_reporte_fecha (fecha),
    INDEX ix_auditoria_reporte_entidad (entidad, entidadid),
    INDEX ix_auditoria_reporte_correlacion (correlacionid)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS inbox_evento (
    messageid CHAR(36) NOT NULL,
    huella CHAR(64) NOT NULL,
    ordenid CHAR(36) NOT NULL,
    resultado VARCHAR(16) NOT NULL,
    error VARCHAR(512) NULL,
    procesadoen DATETIME(6) NULL,
    actualizadoen DATETIME(6) NOT NULL,
    PRIMARY KEY (messageid),
    INDEX ix_inbox_evento_orden (ordenid)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
