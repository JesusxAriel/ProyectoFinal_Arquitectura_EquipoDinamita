# Servicio de Ventas

Registra ventas y su detalle (relación muchos a muchos entre venta y producto), calcula el descuento, permite anular y coordina su parte de la saga.

## Capas

| Proyecto | Contenido |
|---|---|
| Domain | `Venta`, `DetalleVenta`, estados, estrategias de descuento y `Result` |
| Application | Casos de uso (crear, listar, obtener, anular y procesar respuestas de stock) y puertos |
| Infrastructure | MySQL, cliente HTTP de Clientes, RabbitMQ y Outbox |
| Api | Controladores, autenticación con Keycloak y políticas |

## Endpoints

| Método y ruta | Roles | Descripción |
|---|---|---|
| `POST /api/ventas` | Administrador, Cajero | Registra una venta `Pendiente` |
| `GET /api/ventas` | Administrador, Cajero | Lista paginada |
| `GET /api/ventas/{id}` | Administrador, Cajero | Detalle |
| `POST /api/ventas/{id}/anular` | Administrador | Anula con motivo |
| `GET /api/ventas/salud` | Anónimo | Estado del servicio |

Contrato completo: [docs/contratos/api-ventas.md](../docs/contratos/api-ventas.md).

## Estados y saga

`Pendiente` pasa a `Confirmada` o `Cancelada` según la respuesta de Productos. Una venta `Confirmada` puede pasar a `Anulada`. Cada paso queda en la tabla `BitacoraSaga` con el usuario y la fecha.

## Descuento

Patrón Strategy: descuento por volumen según el subtotal, igual para todos los clientes (incluido el genérico).

| Subtotal | Estrategia | Descuento |
|---|---|---|
| Menor que Bs. 200,00 | `SinDescuento` | 0 % |
| Desde Bs. 200,00 y menor que Bs. 500,00 | `DescuentoBasico` | 3 % |
| Desde Bs. 500,00 | `DescuentoPreferencial` | 5 % |

Cada tramo implementa `IEstrategiaDescuento`; `SelectorDeEstrategia` elige según el subtotal y `Venta` solo conoce la interfaz y `CalculadoraDeDescuento`. La pantalla de nueva venta pregunta a `GET /api/ventas/descuento-estimado`, así la regla no se repite fuera del dominio. Las ventas ya guardadas no se recalculan.

## Confiabilidad

- **Outbox:** los eventos se guardan en la tabla `Outbox`; `OutboxDispatcher` los publica y reintenta sin límite con espera creciente hasta 60 segundos. Revisa cada 500 ms (`Outbox:IntervaloMs`) si se guardó un mensaje nuevo; la base solo se consulta en ese caso o cada 2 segundos.
- **Idempotencia:** la tabla `ProcessedMessages` evita aplicar dos veces una respuesta de stock.

## Configuración

`ConnectionStrings__MySqlConnection`, `RabbitMQ__Host`, `RabbitMQ__User`, `RabbitMQ__Password`, `RabbitMQ__Exchange`, `Clientes__BaseUrl` y `Authentication__Jwt__*`. El esquema (`Migrations/001_ventas.sql`) se aplica al iniciar.

## Pruebas

```powershell
dotnet test Servicio5.Ventas/tests/PuntoMarket.Ventas.Tests
```
