# Contrato de la API de Reportes

Todo pasa por el Gateway (`http://localhost:5000`) con el token de Keycloak. Los nombres de los campos son **camelCase**. El servicio escucha en el puerto interno `8080` (`http://reportes-ms:8080`) y se publica en `127.0.0.1:5007`.

## Rutas (`/api/reportes`)

| Método y ruta | Respuesta |
|---|---|
| `GET /api/reportes/salud` | `200` (sin token; solo para comprobar que el servicio está activo) |
| `POST /api/reportes/comprobantes/{ventaId}` | Regenera el comprobante y registra quién y cuándo; `200` con `{ "ventaId", "nroComprobante" }` |
| `GET /api/reportes/comprobantes/{ventaId}` | El comprobante en HTML listo para imprimir a PDF desde el navegador. Un comprobante anulado muestra la marca **ANULADA** bien visible |
| `GET /api/reportes/lista-ventas?pagina=1&tamanoPagina=10` | Reporte 2: ventas ordenadas por fecha descendente con el nombre del cliente (mismo formato de página que el listado de ventas: `items`, `pagina`, `tamanoPagina`, `total`, `totalPaginas`) |
| `GET /api/reportes/resumen` | Reporte 3: `{ "porProducto": [ { "productoId", "descripcion", "unidades", "monto" } ], "porDia": [ { "fecha", "total" } ], "porCategoria": [ { "categoria", "unidades", "monto" } ], "avisoCategorias" }` para los gráficos |

## Reglas

- Reportes guarda su propia copia de lo que necesita (tablas `Comprobante` y `ComprobanteLinea`), alimentada por los eventos `venta.confirmada` y `venta.anulada` (ver `eventos.md`).
- El reporte 2 llama por HTTP a Ventas (`GET /api/ventas`), reenviando el token `Authorization`, con resiliencia (reintentos, tiempo máximo y *circuit breaker*). Si Ventas no responde, devuelve un mensaje claro: «El servicio de ventas no está disponible. Intente de nuevo en unos segundos.» Además consulta a Clientes la razón social y el NIT actuales; admite `ordenarPor` (`fecha`, `total`, `cliente`) y `descendente`. Si Clientes no responde, usa los nombres guardados en la venta y lo indica en `aviso`.
- `resumen` considera solo comprobantes en estado `CONFIRMADA`.
- `porCategoria` combina lo vendido (eventos de Ventas) con la categoría de cada producto, que se pide por HTTP a Productos con la misma resiliencia. Si Productos no responde, la lista va vacía y `avisoCategorias` explica el motivo.
- Roles: `Cajero` y `Administrador` pueden consultar los reportes.
