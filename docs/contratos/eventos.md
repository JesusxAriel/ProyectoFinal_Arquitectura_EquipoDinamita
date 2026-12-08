# Contrato de eventos (RabbitMQ)

> Contrato congelado. Si algún servicio necesita cambiar algo, se pide a Ari y se actualiza este archivo.

Todos los servicios usan **un solo exchange** llamado `saga.exchange`, de tipo **topic** y durable. El routing key es el nombre del evento. Los mensajes son JSON en **camelCase** (`JsonSerializerDefaults.Web` en todos los servicios) y se publican persistentes (`DeliveryMode = 2`).

## Eventos

| Evento (routing key) | Lo publica | Lo escucha (cola) | Qué significa |
|---|---|---|---|
| `venta.creada` | Ventas | Productos (`productos.queue`) | Se registró una venta en estado Pendiente; hay que descontar stock |
| `stock.descontado` | Productos | Ventas (`ventas.queue`) | El stock se descontó bien; la venta puede confirmarse |
| `stock.fallido` | Productos | Ventas (`ventas.queue`) | No alcanzó el stock; la venta se cancela |
| `venta.confirmada` | Ventas | Reportes (`reportes.queue`) | La venta quedó Confirmada; Reportes genera el comprobante |
| `venta.anulada` | Ventas | Productos (`productos.queue`) y Reportes (`reportes.queue`) | Se anuló; Productos restaura el stock y Reportes marca el comprobante como anulado |

## Colas y bindings

| Cola | Routing keys enlazadas |
|---|---|
| `productos.queue` | `venta.creada`, `venta.anulada` |
| `ventas.queue` | `stock.descontado`, `stock.fallido` |
| `reportes.queue` | `venta.confirmada`, `venta.anulada` |

Las colas son durables. Los consumidores usan `autoAck: false`, con `BasicAck` al terminar y `BasicNack` si falla.

## Campos comunes

- `mensajeId`: un GUID nuevo por mensaje. Sirve para la idempotencia.
- `ventaId`: identificador de la venta.
- `usuario`: el `preferred_username` de quien hizo la operación. Productos no recibe el token por RabbitMQ, por eso viaja aquí.

## Mensajes de ejemplo

```json
// venta.creada
{ "mensajeId": "guid", "ventaId": 12, "usuario": "jperez",
  "lineas": [ { "productoId": 3, "cantidad": 2 }, { "productoId": 7, "cantidad": 1 } ] }

// stock.descontado
{ "mensajeId": "guid", "ventaId": 12, "usuario": "jperez" }

// stock.fallido
{ "mensajeId": "guid", "ventaId": 12, "usuario": "jperez", "motivo": "Stock insuficiente del producto 7" }

// venta.confirmada (lleva todo lo que Reportes necesita para armar el comprobante, sin llamar a nadie)
{ "mensajeId": "guid", "ventaId": 12, "usuario": "jperez", "nroComprobante": "V-20261208-063000-0012",
  "fecha": "2026-12-08T10:30:00Z", "cliente": { "id": 4, "nitCi": "1234567", "razonSocial": "Juan Pérez" },
  "lineas": [ { "productoId": 3, "descripcion": "Arroz 1 kg", "cantidad": 2, "precioUnitario": 9.50, "subtotal": 19.00 } ],
  "subtotal": 19.00, "descuento": 0.95, "total": 18.05 }

// venta.anulada
{ "mensajeId": "guid", "ventaId": 12, "usuario": "jperez", "motivo": "Error de digitación",
  "lineas": [ { "productoId": 3, "cantidad": 2 } ] }
```

El `nroComprobante` tiene el formato `V-aaaaMMdd-HHmmss-NNNN`: fecha y hora de Bolivia (UTC−4) y un sufijo aleatorio de cuatro dígitos.

## Idempotencia

El consumidor de cada servicio guarda el `mensajeId` en una tabla de mensajes procesados (`ProcessedMessages` en Ventas y Reportes; `mensajes_procesados` en Productos) y, si el mensaje ya se procesó, no hace nada. Es el mismo mecanismo del demo del magíster (`CuentaService.ApplyDepositAsync` y `CuentaRepository.HasProcessedMessageAsync`).

## Configuración de RabbitMQ en los servicios

- Paquete: `RabbitMQ.Client` versión **6.6.0** (clases `IConnection` e `IModel`).
- Variables (en `appsettings.json` o variables de entorno de Docker): `RabbitMQ__Host`, `RabbitMQ__User`, `RabbitMQ__Password`, `RabbitMQ__Exchange`.
- Dentro de Docker el host es `rabbitmq` (nombre del servicio), no `localhost`. Puertos publicados: `5672` (AMQP) y `15672` (panel de administración).
- Las contraseñas **no** van en archivos versionados: se leen desde `.env` (ver `.env.example`).

## Convenciones del repo que aplican a los servicios nuevos

- Dentro de Docker todos los servicios escuchan en el puerto interno `8080`.
- La cadena de conexión de MySQL se llama `ConnectionStrings__MySqlConnection` (igual que Usuarios y Clientes), no `ConnectionStrings__Ventas`.
- Autenticación JWT con `Authentication__Jwt__Authority`, `Authentication__Jwt__Audience` (`ventas-api`, `reportes-api`) y `Authentication__Jwt__RequireHttpsMetadata`.
- El usuario de auditoría y de la bitácora es `preferred_username`.
