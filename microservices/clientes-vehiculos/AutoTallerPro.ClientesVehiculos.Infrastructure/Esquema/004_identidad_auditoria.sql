BEGIN;

ALTER TABLE clientes
    ADD COLUMN IF NOT EXISTS emisorregistro text,
    ADD COLUMN IF NOT EXISTS sujetoregistro text,
    ADD COLUMN IF NOT EXISTS emisoractualizacion text,
    ADD COLUMN IF NOT EXISTS sujetoactualizacion text;

ALTER TABLE vehiculos
    ADD COLUMN IF NOT EXISTS emisorregistro text,
    ADD COLUMN IF NOT EXISTS sujetoregistro text,
    ADD COLUMN IF NOT EXISTS emisoractualizacion text,
    ADD COLUMN IF NOT EXISTS sujetoactualizacion text;

COMMIT;
