-- Auditoría del comprobante: quién y cuándo lo generó (o regeneró) y lo anuló.
-- Es repetible: solo agrega las columnas si la tabla todavía no las tiene.

DROP PROCEDURE IF EXISTS agregar_auditoria_comprobante;

CREATE PROCEDURE agregar_auditoria_comprobante()
BEGIN
  IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Comprobante' AND COLUMN_NAME = 'generado_por') THEN
    ALTER TABLE Comprobante
      ADD COLUMN generado_por VARCHAR(100) DEFAULT NULL,
      ADD COLUMN generado_en DATETIME DEFAULT NULL,
      ADD COLUMN anulado_por VARCHAR(100) DEFAULT NULL,
      ADD COLUMN anulado_en DATETIME DEFAULT NULL;
  END IF;
END;

CALL agregar_auditoria_comprobante();

DROP PROCEDURE agregar_auditoria_comprobante;
