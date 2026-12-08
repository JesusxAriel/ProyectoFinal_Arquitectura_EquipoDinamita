# Ventas de demostración

`scripts/seed-ventas-demo.ps1` carga 15 clientes y unas 40 ventas históricas repartidas en los dos meses anteriores y el mes en curso (12, 18 y 10), en horario comercial de Bolivia (08:00 a 20:00) y sin fechas futuras.

## Requisitos

- El sistema levantado y todos los servicios en estado *healthy*.
- Los productos cargados con [seed-demo.ps1](seed-demo.md).
- Un usuario con el rol `Administrador`.
- PowerShell en la misma máquina que Docker, desde la raíz del repositorio.

## Comando

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\seed-ventas-demo.ps1 -Usuario <usuario-administrador>
```

PowerShell pide la contraseña sin mostrarla. El usuario y la contraseña no se guardan.

Si el Gateway usa otro puerto, agregue `-Gateway http://localhost:<puerto>`.

## Qué hace

1. Crea los clientes con `POST /api/clientes`; omite los NIT/CI que ya existen.
2. Calcula cuánto saldrá de cada producto antes de vender.
3. Crea cada venta con `POST /api/ventas`, para que pase por la saga completa: descuento de stock, bitácora y comprobante en Reportes. Unas 4 se anulan (el stock vuelve) y 2 quedan canceladas por stock insuficiente.
4. Reescribe las fechas en UTC y el número de comprobante, con una transacción en `ventas-db` y otra en `reportes-db`.
5. Comprueba que no haya números repetidos ni fechas futuras, que Ventas y Reportes coincidan y que el stock sea `inicial − vendido + anulado`. Muestra esa tabla y los conteos por mes y estado.

## Stock

El stock final de cada producto queda entre 15 y 150 unidades, salvo tres que quedan casi agotados para mostrar el rechazo por stock insuficiente:

| Producto | Stock que queda |
|---|---|
| `EMB-001` Chorizo Parrillero Sofía 500g | 3 |
| `SNA-002` Bon o Bon Leche Display x18 | 2 |
| `LAC-003` Mantequilla con Sal PIL 200g | 4 |

La API de Productos no permite aumentar el stock de un producto existente. Si alguno ya tiene menos de 15 unidades, el script no lo vende y lo avisa.

## Repetir la carga

Si ya existen ventas del primer mes, el script lo avisa y no crea ninguna venta (los clientes que falten sí se crean). No borra ni modifica las ventas que no creó.

Si una carga se interrumpe, las ventas ya creadas quedan fechadas y el script no las completa al repetirlo.
