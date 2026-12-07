-- Reservas de la saga (P2), aprobadas e integradas por P6. Se aplica con infra/levantar-entorno.cjs.
-- No crea capacidad: el entorno siembra 10 cupos por servicio sin reiniciar el saldo disponible.
CREATE TABLE IF NOT EXISTS capacidad_servicio (
 servicio_id char(36) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY,
 capacidad int NOT NULL, disponible int NOT NULL,
 CONSTRAINT fk_cupo_servicio FOREIGN KEY (servicio_id) REFERENCES servicios(id) ON DELETE RESTRICT,
 CONSTRAINT ck_cupo_valido CHECK (capacidad >= 0 AND disponible >= 0 AND disponible <= capacidad)
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS reservas_orden (
 orden_id char(36) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY,
 reserva_id char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL UNIQUE,
 estado varchar(16) NOT NULL,
 huella char(64) CHARACTER SET ascii COLLATE ascii_bin NULL,
 respuesta_reserva json NULL, respuesta_liberacion json NULL,
 creado_utc datetime(6) NOT NULL, actualizado_utc datetime(6) NOT NULL,
 CONSTRAINT ck_estado_reserva CHECK (estado IN ('Pendiente','Reservada','Liberada','Rechazada'))
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS detalle_reserva (
 reserva_id char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 servicio_id char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 cantidad int NOT NULL CHECK (cantidad > 0), PRIMARY KEY (reserva_id, servicio_id),
 CONSTRAINT fk_detalle_reserva FOREIGN KEY (reserva_id) REFERENCES reservas_orden(reserva_id),
 CONSTRAINT fk_detalle_cupo FOREIGN KEY (servicio_id) REFERENCES capacidad_servicio(servicio_id)
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS mensajes_reserva (
 message_id char(36) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY,
 huella char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 respuesta json NOT NULL, procesado_utc datetime(6) NOT NULL
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS auditoria_reserva (
 id char(36) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY,
 orden_id char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 reserva_id char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 message_id char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 operacion_id char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 correlation_id char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 actor_emisor varchar(512) NOT NULL, actor_sujeto varchar(255) NOT NULL,
 operacion varchar(32) NOT NULL, resultado varchar(80) NOT NULL,
 fecha_utc datetime(6) NOT NULL, INDEX ix_auditoria_orden (orden_id, fecha_utc)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS outbox_reserva (
 id char(36) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY,
 message_id char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL UNIQUE,
 payload json NOT NULL, creado_utc datetime(6) NOT NULL,
 publicado_utc datetime(6) NULL, intentos int NOT NULL DEFAULT 0,
 arrendamiento char(36) CHARACTER SET ascii COLLATE ascii_bin NULL,
 disponible_utc datetime(6) NOT NULL,
 INDEX ix_outbox_pendiente (publicado_utc, disponible_utc, creado_utc)
) ENGINE=InnoDB;
