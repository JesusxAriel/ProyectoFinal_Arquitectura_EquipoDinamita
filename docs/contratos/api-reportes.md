# Contrato de la API de Reportes

> Contrato congelado. Si algún servicio necesita cambiar algo, se pide a Ari y se actualiza este archivo.

Todo pasa por el Gateway (`http://localhost:5000`) con el token de Keycloak. Los nombres de los campos son **camelCase**. El servicio escucha en el puerto interno `8080` (`http://reportes-ms:8080`) y se publica en `127.0.0.1:5007`.

## Rutas (`/api/reportes`)

| Método y ruta | Respuesta |
|---|---|
| `GET /api/reportes/salud` | `200` (sin token; solo para comprobar que el servicio está activo) |
| `POST /api/reportes/comprobantes/{ventaId}` | Genera (o regenera) el comprobante; `200` con `{ "ventaId", "nroComprobante" }` |
| `GET /api/reportes/comprobantes/{ventaId}` | El comprobante en HTML listo para imprimir a PDF desde el navegador. Un comprobante anulado muestra la marca **ANULADA** bien visible |
| `GET /api/reportes/lista-ventas?pagina=1&tamanoPagina=10` | Reporte 2: ventas ordenadas por fecha descendente con el nombre del cliente (mismo formato de página que el listado de ventas: `items`, `pagina`, `tamanoPagina`, `total`, `totalPaginas`) |
| `GET /api/reportes/resumen` | Reporte 3: `{ "porProducto": [ { "productoId", "descripcion", "unidades", "monto" } ], "porDia": [ { "fecha", "total" } ] }` para el gráfico |

## Reglas

- Reportes guarda su propia copia de lo que necesita (tablas `Comprobante` y `ComprobanteLinea`), alimentada por los eventos `venta.confirmada` y `venta.anulada` (ver `eventos.md`).
- El reporte 2 llama por HTTP a Ventas (`GET /api/ventas`), reenviando el token `Authorization`, con resiliencia (reintentos, tiempo máximo y *circuit breaker*). Si Ventas no responde, devuelve un mensaje claro: «El servicio de ventas no está disponible. Intente de nuevo en unos segundos.»
- `resumen` considera solo comprobantes en estado `CONFIRMADA`.
- Roles: `Cajero` y `Administrador` pueden consultar los reportes.
