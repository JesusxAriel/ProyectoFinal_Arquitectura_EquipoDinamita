# PuntoMarket

Sistema de punto de venta para un minimarket, construido como microservicios sobre .NET 10. Un frontend Razor Pages se comunica únicamente con un Gateway, que valida el JWT emitido por Keycloak y enruta hacia seis microservicios independientes, cada uno con su propia base de datos. La venta se completa con una saga coreografiada sobre RabbitMQ.

## Arquitectura

```text
Navegador ──► Frontend (Razor Pages) ──► Gateway (YARP) ──► Keycloak (realm puntomarket)
                                              │
      ┌───────────┬───────────┬───────────────┼────────────┬────────────┐
      ▼           ▼           ▼               ▼            ▼            ▼
   Clientes    Usuarios   Productos      Proveedores     Ventas      Reportes
   MySQL       MySQL      PostgreSQL     MongoDB         MySQL       MySQL
                              ▲                            ▲            ▲
                              └──────── RabbitMQ (saga.exchange) ───────┘
```

| Componente | Responsabilidad | Arquitectura | Tecnologías |
|---|---|---|---|
| Frontend | Interfaz con sesión de servidor; consume solo el Gateway | Razor Pages y adaptadores HTTP | ASP.NET Core, Bootstrap, Chart.js (todo local) |
| Gateway | Rutas, validación del JWT, políticas por rol, inicio y cierre de sesión | Proxy inverso | YARP |
| Keycloak | Identidad y roles (`Administrador`, `Cajero`) | Realm versionado en `docker/keycloak` | Keycloak 26 |
| Clientes | Directorio de clientes con baja lógica | Hexagonal | .NET 10, MySQL 8.4 |
| Usuarios | Usuarios, contraseña temporal, correo y sincronización con Keycloak | Clean Architecture | .NET 10, MySQL 8.4, SMTP |
| Productos | Catálogo, precios y stock; participa en la saga | Hexagonal | .NET 10, PostgreSQL 17, RabbitMQ |
| Proveedores | Directorio de proveedores con baja lógica | Clean Architecture | .NET 10, MongoDB 8 |
| Ventas | Ventas, detalle, descuento, anulación; inicia la saga | Clean Architecture | .NET 10, MySQL 8.4, RabbitMQ |
| Reportes | Comprobante, lista de ventas y resumen | Clean Architecture | .NET 10, MySQL 8.4, RabbitMQ |

Cada microservicio valida por sí mismo el JWT (firma, emisor, audiencia y vigencia) y aplica sus permisos. Las bases de datos no se comparten: los servicios se integran por HTTP o por eventos. Las validaciones de negocio devuelven `Result`; las excepciones quedan para fallos técnicos.

## Saga coreografiada

No hay un coordinador central: cada servicio reacciona a los eventos del intercambio `saga.exchange` (tipo `topic`).

| Evento | Publica | Consume (cola) | Efecto |
|---|---|---|---|
| `venta.creada` | Ventas | Productos (`productos.queue`) | La venta queda `Pendiente` y se pide el stock |
| `stock.descontado` | Productos | Ventas (`ventas.queue`) | La venta pasa a `Confirmada` |
| `stock.fallido` | Productos | Ventas (`ventas.queue`) | La venta pasa a `Cancelada` con el motivo |
| `venta.confirmada` | Ventas | Reportes (`reportes.queue`) | Se genera el comprobante |
| `venta.anulada` | Ventas | Productos y Reportes | Se devuelve el stock y se marca el comprobante |

La anulación es la compensación: no deshace transacciones anteriores, sino que ejecuta una operación nueva que devuelve el stock.

- **Outbox** (en Ventas): cada evento se guarda en la tabla `Outbox` y un proceso en segundo plano lo publica. Si RabbitMQ no responde, se reintenta sin límite con espera creciente (2, 4, 8… hasta 60 segundos).
- **Idempotencia**: Ventas, Productos y Reportes registran el `mensajeId` de cada evento procesado y descartan los repetidos.
- **Resiliencia**: las llamadas HTTP de Reportes usan reintentos, tiempo límite y Circuit Breaker.

El detalle de los mensajes está en [docs/contratos/eventos.md](docs/contratos/eventos.md).

## Reportes

| Reporte | Servicios que lo alimentan |
|---|---|
| Comprobante de venta | Ventas (eventos; el texto del descuento por HTTP) |
| Lista de ventas, ordenable por fecha, total o cliente | Ventas y Clientes (HTTP) |
| Gráfico por producto | Ventas (eventos) |
| Gráfico por día | Ventas (eventos) |
| Gráfico por categoría | Ventas (eventos) y Productos (HTTP) |

## Patrones aplicados

| Patrón | Dónde |
|---|---|
| Strategy | Descuento por volumen de la venta: [IEstrategiaDescuento](Servicio5.Ventas/src/PuntoMarket.Ventas.Domain/Descuentos/IEstrategiaDescuento.cs) y [SelectorDeEstrategia](Servicio5.Ventas/src/PuntoMarket.Ventas.Domain/Descuentos/SelectorDeEstrategia.cs) (ejemplo abajo) |
| Result | [Result de Ventas](Servicio5.Ventas/src/PuntoMarket.Ventas.Domain/Result.cs); cada servicio tiene el suyo |
| Adapter | [ClientesHttpClient](Servicio5.Ventas/src/PuntoMarket.Ventas.Infrastructure/Clientes/ClientesHttpClient.cs) y [ReportesApiClient](Frontend/Reportes/ReportesApiClient.cs) |
| Factory Method | [ClienteCreator](Servicio1.Clientes/src/PuntoMarket.Clientes.Domain/Creators/ClienteCreator.cs) y [ProveedorCreator](Servicio4.Proveedores/Proveedores.Domain/Creators/ProveedorCreator.cs) |
| Singleton | [TokenProvider](Frontend/Auth/TokenProvider.cs) y la conexión a RabbitMQ registrada como singleton en [Ventas](Servicio5.Ventas/src/PuntoMarket.Ventas.Infrastructure/DependencyInjection.cs) |
| Outbox | [OutboxEventPublisher](Servicio5.Ventas/src/PuntoMarket.Ventas.Infrastructure/Outbox/OutboxEventPublisher.cs) y [OutboxDispatcher](Servicio5.Ventas/src/PuntoMarket.Ventas.Infrastructure/Outbox/OutboxDispatcher.cs) |

### Ejemplo de Strategy

Cada tramo del descuento es una clase que implementa `IEstrategiaDescuento`:

| Subtotal de la venta | Estrategia | Descuento |
|---|---|---|
| Menor que Bs. 200,00 | `SinDescuento` | 0 % |
| Desde Bs. 200,00 y menor que Bs. 500,00 | `DescuentoBasico` | 3 % |
| Desde Bs. 500,00 | `DescuentoPreferencial` | 5 % |

```csharp
var subtotal = Venta.CalcularSubtotal(lineas);
var estrategia = SelectorDeEstrategia.Para(subtotal);   // elige el tramo
var venta = Venta.Crear(..., estrategia, ...);          // Venta solo conoce la interfaz
```

## Estructura de carpetas

```text
Frontend/                 Razor Pages (PuntoMarket.Frontend)
Frontend.Tests/           Pruebas del frontend (xUnit y node:test)
Gateway/                  Gateway YARP y login contra Keycloak
Gateway.Tests/            Pruebas del Gateway
Servicio1.Clientes/       Domain, Application, Adapters.In.Api, Adapters.Out.Persistence y tests
Servicio2.Usuarios/       Domain, Application, Infrastructure, Api y tests
Servicio3.Productos/      Domain, Application, Adapters (In.Api, In.Messaging, Out.Persistence) y tests
Servicio4.Proveedores/    Domain, Application, Infrastructure, API y Tests
Servicio5.Ventas/         Domain, Application, Infrastructure, Api, Migrations y tests
Servicio6.Reportes/       Domain, Application, Infrastructure, Api, Migrations y tests
docker/keycloak/          Realm de Keycloak importado al arrancar
docs/                     Contratos de eventos y APIs, y guía de datos de demostración
scripts/                  Carga de datos de demostración
docker-compose.yml        Los 16 contenedores del sistema
.env.example              Plantilla de variables de entorno
Proyecto_Microservicios.slnx   Solución con todos los proyectos
```

## Requisitos

- .NET SDK 10
- Docker Desktop con motor Linux y Compose

## Variables de entorno

Copie la plantilla y complete los valores. El archivo `.env` es privado y no se versiona.

```powershell
Copy-Item .env.example .env
```

| Grupo | Variables |
|---|---|
| Keycloak | `KEYCLOAK_ADMIN_USER`, `KEYCLOAK_ADMIN_PASSWORD` |
| Administrador inicial | `PUNTOMARKET_ADMIN_USERNAME`, `PUNTOMARKET_ADMIN_PASSWORD`, `PUNTOMARKET_ADMIN_EMAIL`, `PUNTOMARKET_ADMIN_NOMBRE` |
| Base de Usuarios | `USUARIOS_DB_NAME`, `USUARIOS_DB_USER`, `USUARIOS_DB_PASSWORD`, `USUARIOS_DB_ROOT_PASSWORD` |
| Base de Productos | `PRODUCTOS_DB_NAME`, `PRODUCTOS_DB_USER`, `PRODUCTOS_DB_PASSWORD` |
| Base de Clientes | `CLIENTES_DB_NAME`, `CLIENTES_DB_USER`, `CLIENTES_DB_PASSWORD`, `CLIENTES_DB_ROOT_PASSWORD` |
| Base de Proveedores | `PROVEEDORES_DB_NAME`, `PROVEEDORES_DB_USER`, `PROVEEDORES_DB_PASSWORD` |
| Base de Ventas | `VENTAS_DB_NAME`, `VENTAS_DB_USER`, `VENTAS_DB_PASSWORD`, `VENTAS_DB_ROOT_PASSWORD` |
| Base de Reportes | `REPORTES_DB_NAME`, `REPORTES_DB_USER`, `REPORTES_DB_PASSWORD`, `REPORTES_DB_ROOT_PASSWORD` |
| RabbitMQ | `RABBITMQ_USER`, `RABBITMQ_PASSWORD` |
| Correo SMTP (opcional) | `SMTP_HOST`, `SMTP_PORT`, `SMTP_ENABLE_SSL`, `SMTP_FROM_ADDRESS`, `SMTP_FROM_NAME`, `SMTP_USER_NAME`, `SMTP_PASSWORD` |
| Enlace de acceso en el correo (opcional) | `FRONTEND_PUBLIC_URL` (por defecto `http://localhost:5100`); el correo de credenciales incluye `<URL>/Auth/Login` |
| Puertos publicados (opcionales) | `KEYCLOAK_PUBLISHED_PORT`, `GATEWAY_PUBLISHED_PORT`, `FRONTEND_PUBLISHED_PORT`, `USUARIOS_PUBLISHED_PORT`, `CLIENTES_PUBLISHED_PORT`, `PRODUCTOS_PUBLISHED_PORT`, `PROVEEDORES_PUBLISHED_PORT`, `VENTAS_PUBLISHED_PORT`, `REPORTES_PUBLISHED_PORT`, `RABBITMQ_PUBLISHED_PORT`, `RABBITMQ_MANAGEMENT_PUBLISHED_PORT` y los `*_DB_PUBLISHED_PORT` de cada base |

Reglas importantes:

- `PUNTOMARKET_ADMIN_USERNAME` es el mismo valor para Keycloak y para Usuarios; el administrador inicial se crea en ambos.
- `PUNTOMARKET_ADMIN_PASSWORD` debe cumplir la política: mínimo 8 caracteres, con mayúscula, minúscula, número y carácter especial.
- El SMTP es opcional. Con las variables vacías el servicio arranca igual: el alta de un usuario responde 201 con `correoEnviado=false` y se puede usar el reenvío de acceso cuando haya correo configurado.

## Cómo levantar el sistema

```powershell
docker compose config --quiet
docker compose up --build -d
docker compose ps
```

Espere a que los 16 contenedores estén `healthy`. Los servicios esperan a sus bases de datos, a Keycloak y, cuando lo usan, a RabbitMQ.

Para detener el sistema conservando contenedores y volúmenes:

```powershell
docker compose stop
```

No use `docker compose down -v`: elimina los volúmenes y con ellos los datos de todas las bases.

## Datos de demostración

Con el sistema levantado, cargue proveedores y productos con un usuario `Administrador` (la contraseña se pide sin mostrarla):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\seed-demo.ps1 -Usuario <usuario-administrador>
```

Más detalle en [docs/operacion/seed-demo.md](docs/operacion/seed-demo.md).

## Puertos

Los puertos del host son configurables con las variables `*_PUBLISHED_PORT`. Valores predeterminados:

| Servicio | Puerto | Base o mensajería | Puerto |
|---|---:|---|---:|
| Frontend | 5100 | MySQL Usuarios | 3308 |
| Gateway | 5000 | MySQL Clientes | 3310 |
| Keycloak | 8180 | PostgreSQL Productos | 5433 |
| Clientes | 5001 | MongoDB Proveedores | 27018 |
| Usuarios | 5003 | MySQL Ventas | 3311 |
| Productos | 5004 | MySQL Reportes | 3312 |
| Proveedores | 5005 | RabbitMQ (AMQP) | 5672 |
| Ventas | 5006 | RabbitMQ (consola) | 15672 |
| Reportes | 5007 | | |

Dentro de la red de Docker los servicios se resuelven por nombre y escuchan en el puerto 8080.

## Usuarios y roles

Al iniciar por primera vez se crea el administrador definido en `PUNTOMARKET_ADMIN_*`. Desde `http://localhost:5100/Auth/Login` inicie sesión con ese usuario y cree los demás desde la pantalla Usuarios.

| Rol | Permisos |
|---|---|
| Administrador | Gestión de usuarios (alta, edición, baja lógica y reenvío de acceso); lectura y escritura en Clientes, Productos y Proveedores; registrar, consultar y anular ventas; reportes |
| Cajero | Lectura de Clientes, Productos y Proveedores; alta y edición de clientes; registrar y consultar ventas; reportes; sin anulación ni gestión de usuarios |

Funcionamiento de las cuentas:

- El nombre de usuario se genera a partir del nombre y el apellido paterno (`jperez`, `jperez2`, ...).
- La contraseña temporal se genera automáticamente, se fija en Keycloak y se envía por correo. La contraseña no se guarda en la base de Usuarios.
- En el primer inicio de sesión el usuario debe cambiar su contraseña.
- El administrador puede desactivar y reactivar usuarios, y reenviar el acceso de un usuario activo con `POST /api/usuarios/{id}/reenviar-acceso`.
- Las tablas de Usuarios guardan auditoría con el nombre de usuario del token: usuario y fecha de creación, y usuario y fecha de la última modificación.

Rutas principales del Gateway:

| Ruta | Acceso |
|---|---|
| `POST /api/auth/login`, `POST /api/auth/logout` | Anónimo |
| `/api/usuarios/**` | Administrador |
| `GET /api/usuarios/perfil`, `PUT /api/usuarios/perfil/password` | Cualquier usuario autenticado |
| `/api/clientes/**`, `/api/productos/**`, `/api/proveedores/**`, `/api/ventas/**`, `/api/reportes/**` | Token válido; cada servicio aplica el rol por operación |
| `/api/*/salud` | Anónimo |

## Pruebas

```powershell
dotnet restore Proyecto_Microservicios.slnx
dotnet build Proyecto_Microservicios.slnx --no-restore
dotnet test Proyecto_Microservicios.slnx --no-restore
```

Las pruebas de JavaScript del Frontend se ejecutan con Node:

```powershell
node --test Frontend.Tests/js/*.test.mjs
```

Las pruebas contra infraestructura real se omiten salvo que se definan estas variables con instancias exclusivas de pruebas: `PRODUCTOS_TEST_POSTGRES`, `PRODUCTOS_TEST_RABBITMQ`, `PROVEEDORES_TEST_MONGO`, `VENTAS_TEST_MYSQL`, `VENTAS_TEST_RABBITMQ` y `REPORTES_TEST_MYSQL`.

## Documentación por componente

- [Gateway](Gateway/README.md)
- [Frontend](Frontend/README.md)
- [Clientes](Servicio1.Clientes/README.md)
- [Usuarios](Servicio2.Usuarios/README.md)
- [Productos](Servicio3.Productos/README.md)
- [Proveedores](Servicio4.Proveedores/README.md)
- [Ventas](Servicio5.Ventas/README.md)
- [Reportes](Servicio6.Reportes/README.md)

Nunca publique contraseñas, tokens ni archivos `.env`.
