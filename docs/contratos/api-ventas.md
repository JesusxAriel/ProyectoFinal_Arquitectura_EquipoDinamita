# Contrato de la API de Ventas

> Contrato congelado. Si algún servicio necesita cambiar algo, se pide a Ari y se actualiza este archivo.

Todo pasa por el Gateway (`http://localhost:5000`) con el token de Keycloak (`Authorization: Bearer ...`). Los nombres de los campos son **camelCase**. El servicio escucha en el puerto interno `8080` (`http://ventas-ms:8080`) y se publica en `127.0.0.1:5006`.

## Rutas (`/api/ventas`)

| Método y ruta | Cuerpo | Respuesta |
|---|---|---|
| `GET /api/ventas/salud` | — | `200` (sin token; solo para comprobar que el servicio está activo) |
| `POST /api/ventas` | `{ "idCliente": 4, "lineas": [ { "productoId": 3, "descripcion": "Arroz 1 kg", "cantidad": 2, "precioUnitario": 9.50 } ] }` | `202 Accepted` con `{ "ventaId": 12, "nroComprobante": "V-20261208-063000-0012", "estado": "Pendiente" }` |
| `GET /api/ventas?pagina=1&tamanoPagina=10&estado=` | — | `{ "items": [ { "id", "nroComprobante", "fecha", "idCliente", "razonSocialCliente", "total", "estado", "usuario" } ], "pagina", "tamanoPagina", "total", "totalPaginas" }` |
| `GET /api/ventas/{id}` | — | Venta completa: los mismos campos del listado más `subtotal`, `descuento`, `motivoAnulacion`, `nitCiCliente`, `usuarioAnulacion`, `fechaAnulacion` y `lineas` (`productoId`, `descripcion`, `cantidad`, `precioUnitario`, `subtotal`) |
| `POST /api/ventas/{id}/anular` | `{ "motivo": "texto" }` (solo rol Administrador) | `202 Accepted` con `{ "ventaId": 12, "estado": "Anulada" }` |

## Estados de una venta

`Pendiente`, `Confirmada`, `Anulada`, `Cancelada` (escritos siempre igual). En la base de datos se guardan en mayúsculas: `PENDIENTE`, `CONFIRMADA`, `ANULADA`, `CANCELADA`.

## Reglas

- `GET /api/ventas` devuelve primero las ventas más recientes (`fecha` descendente); Reportes lo usa para su lista de ventas y también ordena cada página por fecha descendente.
- El `precioUnitario` y la `descripcion` de cada línea los manda la interfaz tomándolos de la búsqueda de productos (queda como foto del precio al momento de vender).
- Roles: `Cajero` y `Administrador` pueden registrar y consultar ventas; solo `Administrador` puede anular.
- Los errores de negocio se devuelven como `ProblemDetails` con mensajes en español correcto (tildes, ñ y punto final).
- El usuario que se guarda en la venta y en la bitácora es el `preferred_username` del token.

## APIs de otros servicios que usa Ventas

- **Clientes**: `GET /api/clientes/{id}` devuelve `id`, `nitCi`, `razonSocial`, `correo`, `telefono`, `estaActivo` y `esGenerico` (el rol `Cajero` o `Administrador` puede leerlo). `GET /api/clientes?busqueda=` lista con búsqueda y devuelve el mismo formato de página.
- **Productos**: `GET /api/productos?busqueda=` ya existe (por defecto lista solo productos activos) y devuelve el mismo formato de página.
- Dentro de Docker Ventas llama a Clientes en `Clientes__BaseUrl=http://clientes-ms:8080`, reenviando el token `Authorization` de la solicitud.
