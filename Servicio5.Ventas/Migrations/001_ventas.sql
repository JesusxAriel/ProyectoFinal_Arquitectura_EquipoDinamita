CREATE TABLE IF NOT EXISTS Venta (
  id INT NOT NULL AUTO_INCREMENT,
  nroComprobante VARCHAR(50) NOT NULL,
  idCliente INT NOT NULL,
  nitCiCliente VARCHAR(30) NOT NULL,
  razonSocialCliente VARCHAR(150) NOT NULL,
  fechaVenta DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  subtotal DECIMAL(12,2) NOT NULL DEFAULT 0,
  descuento DECIMAL(12,2) NOT NULL DEFAULT 0,
  montoTotal DECIMAL(12,2) NOT NULL DEFAULT 0,
  estado ENUM('PENDIENTE','CONFIRMADA','ANULADA','CANCELADA') NOT NULL DEFAULT 'PENDIENTE',
  motivoAnulacion VARCHAR(255) DEFAULT NULL,
  usuarioAnulacion VARCHAR(100) DEFAULT NULL,
  fechaAnulacion DATETIME DEFAULT NULL,
  usuarioCreacion VARCHAR(100) NOT NULL,
  fechaCreacion DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  usuarioModificacion VARCHAR(100) DEFAULT NULL,
  fechaModificacion DATETIME DEFAULT NULL,
  PRIMARY KEY (id),
  UNIQUE KEY UQ_Venta_nroComprobante (nroComprobante),
  KEY IX_Venta_fecha (fechaVenta),
  CONSTRAINT CK_Venta_montos CHECK (montoTotal >= 0 AND subtotal >= 0 AND descuento >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Tabla de detalle: es la relación muchos a muchos entre Venta y Producto.
CREATE TABLE IF NOT EXISTS DetalleVenta (
  id INT NOT NULL AUTO_INCREMENT,
  idVenta INT NOT NULL,
  idProducto INT NOT NULL,
  descripcion VARCHAR(150) NOT NULL,
  cantidad INT NOT NULL,
  precioUnitario DECIMAL(12,2) NOT NULL,
  subtotal DECIMAL(12,2) GENERATED ALWAYS AS (cantidad * precioUnitario) STORED,
  usuarioCreacion VARCHAR(100) NOT NULL,
  fechaCreacion DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (id),
  KEY IX_DetalleVenta_venta (idVenta),
  CONSTRAINT FK_DetalleVenta_Venta FOREIGN KEY (idVenta) REFERENCES Venta (id),
  CONSTRAINT CK_DetalleVenta_valores CHECK (cantidad > 0 AND precioUnitario >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Un registro por paso de la saga (lo que el magíster va a mirar en la base).
CREATE TABLE IF NOT EXISTS BitacoraSaga (
  id BIGINT NOT NULL AUTO_INCREMENT,
  idVenta INT NOT NULL,
  paso VARCHAR(60) NOT NULL,          -- VentaRegistrada, StockSolicitado, StockDescontado, StockFallido, VentaConfirmada, VentaCancelada, VentaAnulada
  estado VARCHAR(30) NOT NULL,        -- Iniciado, Exitoso, Fallido, Compensado
  usuario VARCHAR(100) NOT NULL,      -- preferred_username
  detalle VARCHAR(500) DEFAULT NULL,
  fecha DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (id),
  KEY IX_BitacoraSaga_venta (idVenta, fecha)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Idempotencia (igual que ProcessedMessages del demo).
CREATE TABLE IF NOT EXISTS ProcessedMessages (
  messageId VARCHAR(64) NOT NULL,
  processedAt DATETIME NOT NULL,
  PRIMARY KEY (messageId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Outbox (plus; lo construye Ariel): eventos pendientes de publicar y su estado.
CREATE TABLE IF NOT EXISTS Outbox (
  id BIGINT NOT NULL AUTO_INCREMENT,
  mensajeId VARCHAR(64) NOT NULL,
  routingKey VARCHAR(100) NOT NULL,
  payload JSON NOT NULL,
  estado ENUM('PENDIENTE','CONFIRMADO','FALLIDO') NOT NULL DEFAULT 'PENDIENTE',
  intentos INT NOT NULL DEFAULT 0,
  fechaCreacion DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  fechaEnvio DATETIME DEFAULT NULL,
  PRIMARY KEY (id),
  UNIQUE KEY UQ_Outbox_mensaje (mensajeId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
