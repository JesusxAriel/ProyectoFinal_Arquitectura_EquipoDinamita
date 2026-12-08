# Datos de demostración

`scripts/seed-demo.ps1` carga los 7 proveedores y los 21 productos del sistema anterior, con su stock inicial.

## Requisitos

- El sistema levantado con `docker compose up -d --build` y todos los servicios en estado *healthy*.
- Un usuario con el rol `Administrador`.
- PowerShell en la misma máquina que Docker, desde la raíz del repositorio.

## Comando

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\seed-demo.ps1 -Usuario <usuario-administrador>
```

PowerShell pide la contraseña sin mostrarla. El usuario y la contraseña no se guardan en el script.

Si el Gateway usa otro puerto, agregue `-Gateway http://localhost:<puerto>`.

## Qué hace

1. Inicia sesión en el Gateway y obtiene un token de Keycloak.
2. Crea las 8 categorías y los 9 empaques que falten. Como no existe una API para esos catálogos, los inserta en `productos-db` con `docker compose exec`.
3. Crea los proveedores con `POST /api/proveedores`; los identificadores son los que asigna MongoDB.
4. Crea los productos con `POST /api/productos`, con su precio de venta, costo, proveedor y stock (la suma de sus lotes en el sistema anterior).

## Repetir la carga

El script se puede ejecutar varias veces: omite los proveedores cuyo nombre ya existe y los productos cuyo código o nombre ya existe. No modifica ni repone el stock de lo que ya está cargado.

Los teléfonos de los proveedores comienzan con 7 porque el sistema solo acepta celulares.
