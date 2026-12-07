-- Base de Reportes (MySQL, reportes-db).
-- Reportes guarda su propia copia de lo que necesita (CQRS simple): se alimenta de los eventos
-- venta.confirmada y venta.anulada, sin llaves foráneas hacia Ventas, Clientes ni Productos.
-- El script es repetible: puede ejecutarse en cada arranque sin perder datos.

CREATE TABLE IF NOT EXISTS Comprobante (
  ventaId INT NOT NULL,
  nroComprobante VARCHAR(50) NOT NULL,
  fecha DATETIME NOT NULL,
  usuario VARCHAR(100) NOT NULL,
  clienteId INT NOT NULL,
  nitCi VARCHAR(30) NOT NULL,
  razonSocial VARCHAR(150) NOT NULL,
  subtotal DECIMAL(12,2) NOT NULL,
  descuento DECIMAL(12,2) NOT NULL,
  total DECIMAL(12,2) NOT NULL,
  estado ENUM('CONFIRMADA','ANULADA') NOT NULL DEFAULT 'CONFIRMADA',
  motivoAnulacion VARCHAR(255) DEFAULT NULL,
  PRIMARY KEY (ventaId),
  UNIQUE KEY UQ_Comprobante_nro (nroComprobante),
  KEY IX_Comprobante_fecha (fecha)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS ComprobanteLinea (
  id INT NOT NULL AUTO_INCREMENT,
  ventaId INT NOT NULL,
  productoId INT NOT NULL,
  descripcion VARCHAR(150) NOT NULL,
  cantidad INT NOT NULL,
  precioUnitario DECIMAL(12,2) NOT NULL,
  subtotal DECIMAL(12,2) NOT NULL,
  PRIMARY KEY (id),
  KEY IX_Linea_venta (ventaId),
  CONSTRAINT FK_Linea_Comprobante FOREIGN KEY (ventaId) REFERENCES Comprobante (ventaId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Idempotencia: el mensajeId de cada evento ya procesado (igual que ProcessedMessages del demo).
CREATE TABLE IF NOT EXISTS ProcessedMessages (
  messageId VARCHAR(64) NOT NULL,
  processedAt DATETIME NOT NULL,
  PRIMARY KEY (messageId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
