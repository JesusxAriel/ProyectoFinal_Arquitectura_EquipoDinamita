-- Migración 002: aditiva y repetible; no restablece el stock de filas existentes.
ALTER TABLE producto
ADD COLUMN IF NOT EXISTS stock integer NOT NULL DEFAULT 0
CHECK (stock >= 0);

CREATE TABLE IF NOT EXISTS mensajes_procesados(
 mensaje_id varchar(64) PRIMARY KEY,
 procesado_en timestamptz NOT NULL DEFAULT now()
);

INSERT INTO productos_migracion(version) VALUES(2) ON CONFLICT DO NOTHING;
