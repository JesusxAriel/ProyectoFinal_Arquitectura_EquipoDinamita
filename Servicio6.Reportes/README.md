# Servicio de Reportes

Genera el comprobante de venta (Reporte 1), la lista de ventas (Reporte 2) y las ventas por categoría (Reporte 3). Los reportes 2 y 3 se descargan en PDF.

## Endpoints

| Método y ruta | Roles | Descripción |
|---|---|---|
| `GET /api/reportes/comprobantes/{ventaId}` | Administrador, Cajero | Comprobante en HTML |
| `POST /api/reportes/comprobantes/{ventaId}` | Administrador, Cajero | Regenera y registra quién y cuándo |
| `GET /api/reportes/lista-ventas` y `/pdf` | Administrador, Cajero | Lista de ventas; filtros `desde`, `hasta`, `estado`, `clienteId`; orden `ordenarPor` (`numero`, `comprobante`, `fecha`, `nit`, `cliente`, `usuario`, `estado`, `total`) y `descendente`; máximo 1000 ventas |
| `GET /api/reportes/ventas-por-categoria` y `/pdf` | Administrador, Cajero | Ventas confirmadas por categoría; filtros `desde`, `hasta`, `categoria`, `primeras` |
| `GET /api/reportes/resumen` | Administrador, Cajero | Datos sumariados para los gráficos |
| `GET /api/reportes/salud` | Anónimo | Estado del servicio |

Contrato completo: [docs/contratos/api-reportes.md](../docs/contratos/api-reportes.md).

## Origen de los datos

| Reporte | Fuente |
|---|---|
| Comprobante | Base propia, alimentada por `venta.confirmada` y `venta.anulada` |
| Lista de ventas | Ventas y Clientes (razón social y NIT actuales), por HTTP |
| Resumen: por producto y por día | Ventas (eventos guardados en la base propia) |
| Resumen: por categoría | Ventas (eventos) y Productos (categoría de cada producto, por HTTP) |

## Auditoría del comprobante

`Migrations/002_auditoria_comprobante.sql` agrega `generado_por`, `generado_en`, `anulado_por` y `anulado_en`. Es repetible y se aplica al iniciar sobre bases nuevas o ya creadas. Al confirmarse la venta se registra su usuario; al regenerar, el usuario autenticado.

## Resiliencia e idempotencia

Las llamadas HTTP a otros servicios usan reintentos, tiempo límite y Circuit Breaker. Si Productos no responde, el resumen muestra los demás gráficos y un aviso; si Clientes no responde, la lista usa los nombres guardados en cada venta y avisa. La tabla `ProcessedMessages` descarta eventos repetidos.

## Configuración

`ConnectionStrings__MySqlConnection`, `RabbitMQ__*`, `Ventas__BaseUrl`, `Productos__BaseUrl`, `Clientes__BaseUrl` y `Authentication__Jwt__*`.

## Pruebas

```powershell
dotnet test Servicio6.Reportes/tests/PuntoMarket.Reportes.Tests
```
