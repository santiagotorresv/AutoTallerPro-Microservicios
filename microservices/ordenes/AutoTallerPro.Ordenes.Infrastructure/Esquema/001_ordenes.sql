-- Microservicio Órdenes de Trabajo (P6). Base PostgreSQL propia; el script es idempotente.
BEGIN;

CREATE TABLE IF NOT EXISTS ordenes_trabajo (
    id uuid PRIMARY KEY,
    solicitud_id uuid NOT NULL,
    cliente_id uuid NOT NULL,
    cliente_nombre varchar(302) NOT NULL,
    vehiculo_id uuid NOT NULL,
    placa varchar(20) NOT NULL,
    mecanico_id varchar(24) NOT NULL,
    mecanico_nombre varchar(200) NOT NULL,
    subtotal numeric(12,2) NOT NULL CHECK (subtotal >= 0),
    impuesto numeric(12,2) NOT NULL DEFAULT 0 CHECK (impuesto >= 0),
    total numeric(12,2) NOT NULL,
    estado varchar(20) NOT NULL CHECK (estado IN ('Pendiente','Confirmada','Rechazada','Anulando','Anulada','Compensando')),
    paso varchar(30) NOT NULL CHECK (paso IN ('ValidarReferencia','ReservarServicios','AsignarMecanico','Finalizada','LiberarRecursos')),
    motivo varchar(120),
    reserva_id uuid NOT NULL UNIQUE,
    asignacion_id uuid NOT NULL UNIQUE,
    servicios_liberados boolean NOT NULL DEFAULT false,
    mecanico_liberado boolean NOT NULL DEFAULT false,
    reintentos integer NOT NULL DEFAULT 0,
    correlation_id uuid NOT NULL,
    emisor_creador varchar(512) NOT NULL,
    sujeto_creador varchar(255) NOT NULL,
    nombre_creador varchar(255),
    fecha_creacion timestamptz NOT NULL,
    fecha_actualizacion timestamptz NOT NULL,
    emisor_anulador varchar(512),
    sujeto_anulador varchar(255),
    nombre_anulador varchar(255),
    fecha_anulacion timestamptz,
    CONSTRAINT uq_ordenes_solicitud UNIQUE (emisor_creador, sujeto_creador, solicitud_id),
    CONSTRAINT ck_ordenes_total CHECK (total = subtotal + impuesto)
);
CREATE INDEX IF NOT EXISTS ix_ordenes_estado ON ordenes_trabajo (estado, fecha_actualizacion);
CREATE INDEX IF NOT EXISTS ix_ordenes_fecha ON ordenes_trabajo (fecha_creacion DESC);

-- Tabla muchos a muchos Orden–Servicio con el precio capturado al confirmar.
CREATE TABLE IF NOT EXISTS detalle_orden_trabajo (
    id uuid PRIMARY KEY,
    orden_id uuid NOT NULL REFERENCES ordenes_trabajo (id),
    servicio_id uuid NOT NULL,
    servicio_nombre varchar(120) NOT NULL,
    categoria varchar(100),
    cantidad integer NOT NULL CHECK (cantidad > 0),
    precio_unitario numeric(12,2) NOT NULL CHECK (precio_unitario > 0),
    importe numeric(12,2) NOT NULL,
    CONSTRAINT uq_detalle_orden_servicio UNIQUE (orden_id, servicio_id)
);

-- Outbox: comandos y eventos que se publican en RabbitMQ después del commit.
CREATE TABLE IF NOT EXISTS outbox_ordenes (
    id bigserial PRIMARY KEY,
    message_id uuid NOT NULL UNIQUE,
    orden_id uuid NOT NULL,
    routing_key varchar(80) NOT NULL,
    correlation_id uuid NOT NULL,
    cuerpo text NOT NULL,
    fecha_creacion timestamptz NOT NULL,
    disponible_desde timestamptz NOT NULL,
    fecha_publicacion timestamptz,
    intentos integer NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_outbox_pendientes ON outbox_ordenes (disponible_desde) WHERE fecha_publicacion IS NULL;

-- Inbox: respuestas de los participantes ya aplicadas (idempotencia del consumidor).
CREATE TABLE IF NOT EXISTS mensajes_recibidos (
    evento_id uuid PRIMARY KEY,
    orden_id uuid NOT NULL,
    resultado varchar(120) NOT NULL,
    fecha timestamptz NOT NULL
);

-- Bitácora de la saga y de las operaciones de Órdenes.
CREATE TABLE IF NOT EXISTS auditoria_orden (
    id bigserial PRIMARY KEY,
    actor_emisor varchar(512) NOT NULL,
    actor_sujeto varchar(255) NOT NULL,
    actor_nombre varchar(255),
    operacion varchar(60) NOT NULL,
    entidad varchar(40) NOT NULL,
    entidad_id uuid,
    resultado varchar(160) NOT NULL,
    codigo varchar(80),
    correlation_id varchar(64) NOT NULL,
    fecha timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_auditoria_orden_correlacion ON auditoria_orden (correlation_id);
CREATE INDEX IF NOT EXISTS ix_auditoria_orden_entidad ON auditoria_orden (entidad_id, fecha);

COMMIT;
