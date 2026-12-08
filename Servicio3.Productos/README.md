# Servicio3.Productos — EC3

Microservicio .NET 10 con PostgreSQL y arquitectura hexagonal. Se completa el esqueleto existente; Domain no tiene paquetes externos y Application solo referencia Domain. El frontend común consume el Gateway con el JWT de la sesión; no accede al puerto de Productos ni a su base.

## Contrato HTTP

Prefijo `/api/productos` en API y Gateway. Lectura: Administrador o Cajero. Escritura: solo Administrador. JWT obligatorio también en la API: firma, issuer, audience y vigencia. Auditoría: claim `preferred_username` como texto, nunca un campo del formulario.

| Método | Ruta | Resultado |
|---|---|---|
| GET | `/api/productos` | Página `{items,pagina,tamanoPagina,total,totalPaginas}` |
| GET | `/api/productos/{id:int}` | Producto, incluido inactivo |
| GET | `/api/productos/catalogos` | `{categorias:[{id,nombre}],empaques:[{id,nombre}]}` |
| POST | `/api/productos` | 201, producto y Location |
| PUT | `/api/productos/{id:int}` | 200, producto actualizado |
| DELETE | `/api/productos/{id:int}` | 204, baja lógica |
| GET | `/api/salud` | 200 anónimo; Gateway lo expone en `/api/productos/salud` |

Listado: `busqueda` (código o nombre, literal, hasta 150 caracteres), `estado=Activos|Inactivos|Todos`, `ordenarPor=Nombre|Codigo|Costo|PrecioVenta|FechaCreacion`, `descendente=false`, `pagina=1`, `tamanoPagina=10` (normalizado a 1–100). Desempate por ID; conteo y página comparten una instantánea RepeatableRead. Ordenación mediante lista permitida y parámetros SQL para los valores.

Cuerpo de alta y edición (PUT completo):

```json
{"codigo":"SKU-001","nombre":"Producto de ejemplo","costo":10.00,"precioVenta":15.00,"categoriaId":1,"empaqueId":1,"proveedorId":"ID-TEXTO-DEL-PROVEEDOR","motivoCambioPrecio":null,"stock":50}
```

Usar IDs reales obtenidos de los selectores. No enviar usuario, estado ni fechas. Salida: los campos comerciales y `stock` entero más `id`, `estaActivo`, `idUsuarioCreacion`, `idUsuarioActualizacion`, `fechaCreacion` y `fechaActualizacion` UTC. Al cambiar precio de venta, enviar `motivoCambioPrecio`; el historial guarda precio anterior/nuevo, motivo, usuario y fecha en la misma transacción de la edición. No se agrega historial por alta o por cambio de costo sin cambio del precio de venta.

`codigo` es opcional. En POST, si se omite, el servidor lo genera como `PREFIJO-NNN` al guardar. El prefijo son tres letras del nombre: la inicial de cada una de las primeras tres palabras, completada con las letras siguientes, en mayúscula y sin tildes (Ñ pasa a N); los números y símbolos solo separan palabras. Con menos de tres letras se completa con `X` y sin letras se usa `PRD`. Por ejemplo, «Plátano» da `PLA-001`, «Dulce de leche» `DDL-001` y «Leche Entera PIL 1L» `LEP-001`. El número es el máximo existente de ese prefijo más uno (incluidos los productos desactivados y los códigos anteriores), con al menos tres cifras. Un candado `pg_advisory_xact_lock` por prefijo, dentro de la transacción, evita duplicados en altas simultáneas. El frontend nunca envía el código; el código explícito lo usa el script de datos de demostración. En PUT se conserva siempre el código guardado, aunque cambie el nombre o se envíe otro.

`GET /api/productos/codigo-sugerido?nombre=...` (autenticado) devuelve `{"codigo":"PLA-001"}`: el código que se asignaría en ese momento. No reserva el número.

`stock` admite enteros entre 0 y 2.147.483.647. En POST, omitirlo o enviar null crea el producto con cero; un valor explícito establece el stock inicial. En PUT, omitirlo o enviar null conserva el inventario. Un valor explícito igual al vigente permite la edición comercial; uno distinto devuelve 409 con `code=Producto.StockDesactualizado`, sin modificar el producto ni su historial. Un stock negativo devuelve 400 con `code=Producto.StockInvalido` y `errors.stock`; tipos o rangos incompatibles devuelven 400 `Solicitud.Invalida`.

Esta política conserva clientes anteriores que no envían stock. Los ajustes intencionales de inventario quedan pendientes de acordar con Ari; el PUT comercial no los realiza. La comprobación se repite con la fila bloqueada y el UPDATE enumera columnas sin escribir stock, para no sobrescribir un descuento concurrente. No se agrega un campo de versión ni se cambian contratos de eventos. El frontend envía stock inicial solo en POST y omite cualquier campo de inventario en PUT, aunque se manipule el formulario.

Errores de negocio usan ProblemDetails con `code` estable, `detail` en español y `errors` por campo cuando corresponde: 400 validación/catálogos/proveedor inválido, 404 producto inexistente, 409 código duplicado o producto inactivo, 503 persistencia o Proveedores no disponible. Identidad ausente/inválida: 401; rol insuficiente: 403. Los errores técnicos no exponen SQL, credenciales ni respuestas internas.

## Reglas y supuestos verificables

El código previo de este servicio solo contenía Result y salud: no había límites comerciales anteriores ni SQL de precios que recuperar. Se adoptan y documentan estos supuestos para revisión del equipo:

- Código de negocio único para todo el historial de productos, incluidos inactivos. Trim y mayúsculas ASCII; 1–50 caracteres, comienza con letra/número y admite punto, guion y guion bajo. Evita reutilizar una identidad comercial desactivada. No se exige que sea EAN ni se inventa un código de barras.
- Nombre obligatorio hasta 150 caracteres después de normalizar: recorta extremos y reduce espacios ordinarios interiores repetidos (U+0020) a uno. Ejemplo: `"  Arroz   1 kg  "` → `"Arroz 1 kg"`. Conserva tildes, ñ, emojis y símbolos; rechaza controles interiores y HTML. No usa `\s+` ni convierte tabulaciones, saltos de línea o NUL interiores en espacios permitidos. Código y nombre no identifican tipos de producto artificiales.
- Costo positivo y venta mayor o igual al costo, ambos con dos decimales como máximo, hasta 9.999.999.999,99 por `numeric(12,2)`. No se supone margen mínimo/máximo ni porcentaje comercial.
- Categoría y empaque deben existir en la misma base. Proveedor es un ID externo de texto de hasta 100 caracteres. No hay FK externa, tabla maestra de Proveedores ni conexión MongoDB.
- Motivo obligatorio si cambia la venta, hasta 250 caracteres sin controles ni HTML. No se editan productos inactivos; no hay reactivación en este CRUD.
- La fila se bloquea durante edición/baja. Se vuelve a validar el precio contra la fila bloqueada y se guarda historial atómicamente. No se implementa ETag: dos formularios antiguos pueden tener la política de última escritura; cada cambio efectivo de precio queda auditado.
- La comprobación remota del proveedor es previa a la transacción local. No hay transacción distribuida: un proveedor puede cambiar de estado después de validarlo. No se activa el bloqueo de bajas de Proveedores.
- Stock inicial no negativo en el CRUD y adaptadores PostgreSQL para descuento/restauración y registro de mensajes procesados. El consumidor permanece sin activar en Program.cs. No se implementan ajustes manuales de stock, sincronización ni lotes en esta etapa.

## Esquema y migración

```mermaid
erDiagram
    categoria ||--o{ producto : categoria_id
    empaque ||--o{ producto : empaque_id
    producto ||--o{ historial_precio : producto_id
    categoria { int id PK }
    empaque { int id PK }
    producto {
        int id PK
        string codigo UK
        decimal costo
        decimal precio_venta
        int stock
        string proveedor_id "ID externo sin FK"
        boolean esta_activo
        string id_usuario_creacion
        string id_usuario_actualizacion
    }
    historial_precio {
        bigint id PK
        int producto_id FK
        decimal precio_anterior
        decimal precio_nuevo
        string motivo
        string usuario_id
    }
```

`src/PuntoMarket.Productos.Adapters.Out.Persistence/Migrations/001_productos.sql` es la migración 001 aditiva/repetible, integrada como recurso del ensamblado. `ProductosDatabaseInitializer.cs` la ejecuta en transacción y con advisory lock por base; `productos_migracion` registra la versión. No borra datos. `CREATE TABLE IF NOT EXISTS` presupone una instalación vacía o previamente creada por esta migración; no reconcilia esquemas ajenos incompatibles. Futuras modificaciones requieren nuevas migraciones versionadas.

La migración `002_stock.sql` se ejecuta después de 001 y antes del seed en la misma transacción. Añade `producto.stock integer NOT NULL DEFAULT 0 CHECK (stock >= 0)` y `mensajes_procesados(mensaje_id varchar(64) PRIMARY KEY, procesado_en timestamptz NOT NULL DEFAULT now())`, y registra la versión 2. Las filas anteriores comienzan en cero; repetir la migración no restablece cantidades ni elimina mensajes. Una columna stock preexistente con un esquema incompatible requiere revisión: `IF NOT EXISTS` no la reconcilia.

`Migrations/Seed_desarrollo.sql` conserva categorías (Alimentos, Bebidas, Limpieza) y empaques (Unidad, Caja, Bolsa) con ON CONFLICT. Opcionalmente crea `DEV-ARROZ-1KG`, `DEV-AGUA-1L` y `DEV-DETERGENTE`, todos con stock inicial 50. Resuelve los IDs de catálogo por nombre, sin suponer IDs numéricos fijos.

Para crear esos productos se debe configurar un proveedor real y activo de Proveedores en la opción PostgreSQL `Options=-c puntomarket.seed_proveedor_id=<ID_PROVEEDOR_REAL>` de la cadena de conexión de desarrollo. Sin ese valor se insertan únicamente catálogos: no se inventa un ID externo. El seed SQL no llama a Proveedores ni acredita su existencia/estado; quien configura el entorno debe comprobarlos. La opción no se añadió a .env ni a Program.cs. `Productos:SeedEnabled` sigue siendo el control general y debe permanecer deshabilitado en producción.

El INSERT de productos usa `ON CONFLICT(codigo) DO NOTHING`, sin UPDATE. Si un código ya existe, no altera cantidades, precios, proveedor, estado ni auditoría. Repetir migraciones/seed o reiniciar el servicio no repone unidades vendidas. Los productos nuevos reciben el actor técnico `seed-desarrollo`; las pruebas usan un proveedor ficticio únicamente dentro de su esquema aislado.

## Evidencia de los patrones

Rutas relativas a Servicio3.Productos:

| Patrón | Archivos y uso real |
|---|---|
| Singleton | `src/PuntoMarket.Productos.Adapters.In.Api/Program.cs`: `AddSingleton<NpgsqlDataSource>`. Un pool por proceso, conexiones abiertas y liberadas por operación/transacción. No hay conexión abierta compartida. |
| Factory Method | `src/PuntoMarket.Productos.Application/Ports/Out/PuertosDeSalida.cs`: creador abstracto `ProductoRepositoryCreator.Crear`; `src/PuntoMarket.Productos.Adapters.Out.Persistence/PostgresProductoRepository.cs`: override en `PostgresProductoRepositoryCreator`. DI resuelve IProductoRepository invocando el creador en Program.cs. |
| Adapter | `src/PuntoMarket.Productos.Adapters.In.Api/Controllers/ProductosController.cs` delega a los puertos de entrada; `PostgresProductoRepository.cs` implementa IProductoRepository; `src/PuntoMarket.Productos.Adapters.In.Api/Integrations/ProveedorApiAdapter.cs` implementa IProveedorApiClient. El adaptador HTTP de salida vive en el host para acceder al Bearer, sin dependencias HTTP en Application. |
| Result | `src/PuntoMarket.Productos.Domain/Result.cs`, reglas en `Producto.cs`, coordinación en `Application/UseCases/ProductosUseCases.cs`; `src/PuntoMarket.Productos.Adapters.In.Api/Http/ResultHttpMapper.cs` traduce errores tipados al contrato HTTP. |

## Integración y configuración

Compose raíz: `productos-ms`, `productos-db`, volumen original conservado y `ConnectionStrings__PostgresConnection`. Gateway YARP ya tenía rutas de Productos, salud y cluster; no se duplicaron. Frontend común añade `/Productos`, cliente tipado con AddGatewayAdapter/BearerTokenHandler, filtros/recarga/páginas, alta/edición, baja con confirmación y antiforgery. Se valida el permiso también en cada handler. El selector obtiene los proveedores activos paginando el contrato real del Gateway, nunca una lista fija. Los errores preservan formulario y se muestran en español.

Variables:

- `ConnectionStrings__PostgresConnection`: conexión PostgreSQL propia, obligatoria. No se incluye credencial predeterminada.
- `Productos__InitializeOnStartup=true`: aplica migración; desactivar solo cuando se haya aplicado externamente.
- `Productos__SeedEnabled=false`: seed local opcional. Compose de desarrollo lo habilita; puede desactivarse tras preparar catálogos.
- `ProveedoresApi__BaseUrl=http://proveedores-ms:8080/`: API real por red común, timeout 10 segundos. Reenvía el mismo Bearer del usuario. Para ejecución local configurar el destino alcanzable o el Gateway. No se añade depends_on que cree ciclos Gateway/Productos.
- `Authentication__Jwt__Authority=http://keycloak:8080/realms/puntomarket`, `Audience=productos-api`, `UserIdClaim=preferred_username`, roles en `realm_access.roles` y `resource_access.productos-api.roles`. Administrador/admin y Cajero/cajero se mapean a los roles internos. `RequireHttpsMetadata=false` corresponde exclusivamente al Keycloak HTTP del entorno común de desarrollo; usar HTTPS y true en producción. Si se separa discovery interno, `MetadataAddress` no sustituye el issuer del token.

Se contrastó el mapper `audiencia-productos-api` en `docker/keycloak/realm-puntomarket.json` y las políticas de Clientes/Proveedores. Clientes permite a Cajero crear clientes por caja; Productos sigue la escritura solo para Administrador solicitada, como Proveedores. La API Proveedores exige también `proveedores-api` en el JWT reenviado: un 401/403 remoto se informa como imposibilidad de verificar (503), nunca como inexistencia ni validación exitosa. El archivo de importación no demuestra las audiences del realm persistido. No se desactivan firma, audiencia, issuer ni vencimiento.

Se comprobó en `Servicio4.Proveedores/Proveedores.Infrastructure/Integrations/ProductosApiSettings.cs` el contrato inverso propuesto: `GET api/productos/proveedor/{proveedorId}/activos/conteo` → `200 {"cantidad":entero >= 0}`. **No se implementa ese endpoint ni se activa ProductosApi o se modifica el CRUD de Proveedores**; sigue siendo una integración futura, que necesitará autenticación y acuerdo del equipo.

## Ejecución y pruebas

### Adaptadores PostgreSQL de stock y mensajes

`PostgresStockRepository` implementa `IStockRepository` sin cambiar sus firmas. Antes de abrir una conexión valida listas no nulas ni vacías, líneas no nulas, IDs positivos y cantidades mayores que cero. Agrupa las repeticiones con suma comprobada contra `int.MaxValue`, sin modificar las líneas originales, y procesa los IDs en orden ascendente. Así evita descuentos parciales por duplicados y reduce los interbloqueos entre operaciones del adaptador.

Cada llamada abre una conexión de vida corta y una transacción. El descuento ejecuta `UPDATE ... SET stock=stock-@cantidad WHERE id=@id AND esta_activo AND stock>=@cantidad`; la condición se vuelve a evaluar después de esperar un bloqueo concurrente. Si una línea falla, devuelve Result con `Stock.ProductoNoEncontrado`, `Stock.ProductoInactivo` o `Stock.Insuficiente` y revierte todas las líneas anteriores. Las entradas inválidas devuelven `Stock.LineasInvalidas` de tipo Validation. Solo confirma cuando todas las líneas tuvieron éxito. Las excepciones PostgreSQL y de infraestructura, así como las cancelaciones, se propagan y provocan rollback; no se convierten en un rechazo de negocio.

La restauración incrementa stock atómicamente, también para productos inactivos, con condición `stock<=int.MaxValue-cantidad`. No ignora productos ausentes ni permite exceder el rango entero. Como el puerto devuelve Task sin Result, usa `ArgumentException` para líneas inválidas o suma de cantidades fuera de rango, `InvalidOperationException` para un producto inexistente y `OverflowException` para stock resultante fuera de rango. Cualquier fallo revierte la restauración completa. No se cambia la firma oficial.

Ambas operaciones actualizan `fecha_actualizacion` con `now()`, igual que el CRUD. No fabrican un usuario: el puerto no recibe el actor y el trabajador de mensajes no tiene contexto HTTP. Por ello no cambian `id_usuario_actualizacion`; ese campo conserva el último actor del CRUD y no acredita la autoría del movimiento de Saga. Incorporar auditoría completa exige coordinar el contexto de procesamiento con Ori y Ari.

`PostgresMensajesProcesadosRepository` consulta con `SELECT EXISTS` y registra con `INSERT ... ON CONFLICT(mensaje_id) DO NOTHING`. La clave primaria hace único el registro concurrente del mismo texto y el conflicto no cambia su fecha original. Exige un GUID no vacío, longitud máxima 64 y ausencia de espacios exteriores; rechaza argumentos inválidos mediante ArgumentException. Conserva literalmente el identificador aceptado: no aplica Trim, no cambia mayúsculas ni reformatea GUIDs. Dos representaciones textuales distintas siguen siendo claves distintas.

**Límite de idempotencia:** consultar y marcar son operaciones independientes del movimiento de stock y de RabbitMQ. No reservan el mensaje ni garantizan efectos únicos. Los casos de uso actuales aún pueden repetir descuentos/restauraciones tras un fallo parcial o procesar duplicados simultáneos. Una anulación con otro ID tampoco prueba que corresponda a un descuento anterior. No hay Outbox ni transacción compartida entre estos pasos; los adaptadores no resuelven por sí solos la idempotencia completa de la Saga.

`AddProductosStock()` registra ambos puertos como Scoped mediante TryAddScoped, conserva registros previos y reutiliza el NpgsqlDataSource Singleton del host. No abre conexiones, no crea conexiones globales compartidas, no migra datos ni inicia consumidores. Persistencia declara explícitamente `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.0, ya disponible transitivamente; Domain y Application no incorporan paquetes nuevos.

La integración final permanece pendiente: Ari debe registrar `builder.Services.AddProductosStock()` antes de la condición de mensajería en Program.cs, con `using PuntoMarket.Productos.Adapters.Out.Persistence;` y el NpgsqlDataSource existente. **La condición actual activará entonces el consumidor RabbitMQ**: coordinar antes con Ori configuración, auditoría, compensaciones y limitaciones de idempotencia. Program.cs no se modificó y no se activó RabbitMQ en esta etapa.

El listado y detalle muestran stock, incluido cero; el alta solicita un entero no negativo y la edición muestra el stock vigente como solo lectura. Se mantienen filtros, paginación, permisos y formatos de Bolivia. El buscador de Nueva Venta conserva su respuesta pública y no excluye automáticamente productos con stock cero. El modelo del formulario y el dominio normalizan nombres antes de validar la longitud; Application y el repositorio usan esa misma normalización del dominio. Código y motivo conservan su trimeo previo, sin reducir sus espacios interiores. No se cambian nombres históricos en lectura ni mediante migraciones; guardar explícitamente una edición sí normaliza su nombre. Razor codifica los valores y el modal de baja usa texto, sin interpretar los nombres como HTML.

Desde la raíz, con .env privado configurado (sin sobrescribir uno existente), la comprobación de configuración es:

```powershell
docker compose config --quiet
```

El inicio de la pila y la activación de consumidores deben coordinarse con Ariana, Oriana y Ventas. Para el recorrido manual acordado: abrir `/Auth/Login` y después `/Productos` en el frontend. Conservar los puertos sobrescritos por variables locales. No borrar volúmenes ni recrear Keycloak para actualizar audiences.

```powershell
dotnet restore Servicio3.Productos/PuntoMarket.Productos.slnx
dotnet restore Frontend.Tests/PuntoMarket.Frontend.Tests.csproj
dotnet build Servicio3.Productos/PuntoMarket.Productos.slnx --no-restore
dotnet build Frontend.Tests/PuntoMarket.Frontend.Tests.csproj --no-restore
dotnet test Servicio3.Productos/PuntoMarket.Productos.slnx --no-build --no-restore
dotnet test Frontend.Tests/PuntoMarket.Frontend.Tests.csproj --no-build --no-restore
$archivosJs = @(Get-ChildItem Frontend.Tests/js/*.test.mjs | ForEach-Object { $_.FullName })
node --test @archivosJs
```

La prueba PostgreSQL se omite sin `PRODUCTOS_TEST_POSTGRES`. Configurar esa variable con la cadena de una base **exclusiva de pruebas**, nunca producción: crea un esquema `productos_test_<GUID>`, aplica migración dos veces y prueba catálogo, CRUD, duplicados/FK, auditoría, historial y rollback forzado. En finally elimina únicamente su esquema generado. No crea ni elimina bases o volúmenes existentes.

```powershell
# Definir PRODUCTOS_TEST_POSTGRES de forma privada con el destino aislado.
dotnet test Servicio3.Productos/PuntoMarket.Productos.slnx --filter FullyQualifiedName~PostgresPersistenceTests
```

Las pruebas de autorización firman JWT de prueba y recorren JwtBearer real (sin identity de producción simulada); comprueban 401 sin token, issuer/audience incorrectos y lectura/escritura Administrador/Cajero. Las pruebas HTTP de proveedores usan handler controlado y no acreditan un servicio real.

Para disponer de un PostgreSQL de pruebas desechable con Docker, en una terminal separada:

```powershell
# Elegir un nombre nuevo y comprobar antes que 55439 está libre.
docker run -d --name productos-ec3-pruebas -p 127.0.0.1:55439:5432 --mount type=tmpfs,destination=/var/lib/postgresql/data,tmpfs-size=536870912 -e POSTGRES_HOST_AUTH_METHOD=trust postgres:17
# Esperar hasta que responda y comprobar que no hay esquemas de pruebas previos:
docker exec productos-ec3-pruebas psql -h 127.0.0.1 -U postgres -d postgres -Atc 'SHOW server_version'
# En la terminal de pruebas:
$env:PRODUCTOS_TEST_POSTGRES='Host=127.0.0.1;Port=55439;Database=postgres;Username=postgres'
$env:PRODUCTOS_TEST_RABBITMQ=''
dotnet test Servicio3.Productos/PuntoMarket.Productos.slnx --no-build --no-restore
# Al terminar, detener únicamente ese contenedor de pruebas:
docker stop productos-ec3-pruebas
```

Ese contenedor usa tmpfs y no monta volúmenes ni bases del Compose común. Verificar su identidad y montajes antes de ejecutar pruebas o detenerlo; si el nombre existe o el puerto está ocupado, detener el procedimiento. Las pruebas eliminan únicamente sus propios esquemas; al detener esta instancia se descarta su almacenamiento temporal. La autenticación trust solo corresponde al proceso desechable publicado exclusivamente en loopback; no utilizarla para el servicio común. RabbitMQ vacío se reporta como omitido (Skipped/NotExecuted), nunca como aprobado sin ejecutar.

Para cerrar el smoke funcional con la pila real: login Administrador → listar → alta con proveedor real activo → editar con motivo → precio menor al costo (mostrar error y conservar datos) → baja → consultar inactivos → reiniciar solo Productos y volver a consultar persistencia. Repetir lectura con Cajero y comprobar 403 de POST/PUT/DELETE, más 401 sin Bearer. Revisar preferred_username de auditoría sin imprimir tokens. Este recorrido con Keycloak queda separado de los resultados automatizados.

## Verificación final — etapa 5, 8 de diciembre de 2026

Compilaciones de Productos y frontend con .NET 10: cero errores y advertencias. PostgreSQL 17.12 real, instancia nueva publicada solo en `127.0.0.1:55439`, con datos en tmpfs y sin volúmenes existentes. Al terminar solo quedó el esquema público y se detuvo únicamente esa instancia. No se inició RabbitMQ ni Compose.

| Suite | Aprobadas | Fallidas | Omitidas |
|---|---:|---:|---:|
| Productos (incluye 24 pruebas PostgreSQL reales) | 419 | 0 | 14 de RabbitMQ |
| Frontend .NET (incluye aplicación Razor real con Gateway controlado) | 325 | 0 | 0 |
| Frontend JavaScript (`node:test`, dobles DOM) | 66 | 0 | 0 |
| Total | 810 | 0 | 14 |

Frente a las 794 aprobadas de la etapa 4 se añaden nueve casos de Productos y siete del frontend .NET. Se conservaron los métodos de la línea base; tres nombres de métodos y sus expectativas de espacios se adaptaron al requisito explícito de la etapa 5. No se debilitó la validación de controles ni se modificaron pruebas de stock para obtener estos resultados.

Se comprobaron normalización en POST/PUT y PostgreSQL, longitud después de reducir espacios, conservación de nombres históricos al reinicializar, tildes y símbolos, rechazo de controles interiores, auditoría CRUD con JWT firmado de prueba y `preferred_username`, rechazo de escrituras sin ese claim (sin usar `sub` ni usuario del cuerpo), descuento/restauración, rollback, concurrencia, mensajes únicos, seed sin reposición, búsqueda literal/paginación, POST con stock, PUT sin stock, compatibilidad del buscador de Ventas y formatos de Bolivia. Los tests HTTP usan proveedores/identidad controlados; no acreditan Keycloak ni Proveedores reales.

Pendientes de integración: registrar `AddProductosStock()` antes de la condición de mensajería en Program.cs y activar `AddVentasApplication()` en Ventas, coordinando el arranque del consumidor. La extensión de Ventas existe pero su registro continúa comentado. Permanecen sin garantizar la idempotencia integral y la Saga completa; no hay actor de stock en los puertos ni ajuste manual ni reactivación. Las 14 pruebas RabbitMQ y la revisión visual en navegador siguen pendientes. Las evidencias de etapas anteriores que siguen son históricas, con sus límites de ese momento.

## Verificación del backend de stock — etapa 1, 7 de diciembre de 2026

Se ejecutaron `dotnet build Servicio3.Productos/PuntoMarket.Productos.slnx` y `dotnet test Servicio3.Productos/PuntoMarket.Productos.slnx --no-build` con las variables `PRODUCTOS_TEST_POSTGRES` y `PRODUCTOS_TEST_RABBITMQ` vacías únicamente en el proceso de pruebas. Compilación: cero errores y advertencias. Pruebas: 326 aprobadas, cero fallidas y 20 omitidas. La línea base era 297 aprobadas y 15 omitidas; se añadieron 29 casos ejecutados y cinco pruebas PostgreSQL que permanecen omitidas. No se eliminaron pruebas existentes.

Las nuevas pruebas ejecutadas verifican validación con Result, stock cero/positivo/negativo, trimeo conservado, alta y consultas con stock, permisos HTTP existentes, tipos/rangos inválidos, compatibilidad sin el campo y conflicto 409 ante stock distinto. Cinco pruebas PostgreSQL preparadas cubren actualización de esquema 001 a 002, repetición sin reiniciar cantidades, persistencia del CRUD, restricciones SQL, mensajes únicos y edición concurrente con un descuento SQL simulado. Esas cinco pruebas no se ejecutaron; tampoco acreditan una Saga real.

En esa primera etapa, la repetibilidad de la migración y la protección concurrente en PostgreSQL quedaron pendientes de ejecución posterior en una base aislada. No se ejecutaron migraciones ni seeds contra bases existentes. Program.cs, Compose, frontend, consumidores y casos de uso de eventos permanecieron sin cambios. Todavía no se habían implementado los repositorios de stock/mensajes ni Outbox.

## Verificación de adaptadores PostgreSQL — etapa 2

Docker Desktop Linux estaba disponible. Se creó únicamente `productos-stock-pg17-pruebas-20261207-79722e`, imagen postgres:17, con PostgreSQL 17.12, puerto publicado exclusivamente en 127.0.0.1:55439 y datos en tmpfs de 512 MiB. La inspección confirmó cero montajes de volúmenes existentes. No se utilizó el PostgreSQL 18 de Windows ni el contenedor común de Productos. PRODUCTOS_TEST_POSTGRES se definió solo en los procesos de pruebas y PRODUCTOS_TEST_RABBITMQ permaneció vacío.

| Comprobación | Resultado |
|---|---|
| `dotnet build Servicio3.Productos/PuntoMarket.Productos.slnx` | Correcto, cero errores y advertencias |
| `dotnet test Servicio3.Productos/PuntoMarket.Productos.slnx --no-build` | 373 aprobadas, cero fallidas, 14 omitidas de RabbitMQ |
| Pruebas PostgreSQL reales | 20 aprobadas, ninguna fallida ni omitida |
| Línea base de etapa 1 | Se conservan las 326 pruebas aprobadas; seis antes omitidas de PostgreSQL se ejecutan ahora |
| Casos añadidos en etapa 2 | 27 unitarios y 14 de integración PostgreSQL |

Las pruebas reales cubren agotamiento exacto, rechazo por insuficiencia, productos ausentes/inactivos, repetidos, sumas fuera de rango, operaciones de varias líneas, rollback ante fallos de negocio y errores PostgreSQL, descuentos que compiten por las últimas unidades, restauraciones concurrentes sin perder incrementos, cancelación durante un bloqueo y registro concurrente de mensajes sin duplicar filas. También se ejecutaron las pruebas de migración y CRUD de la etapa anterior.

La nueva prueba del seed configura el proveedor únicamente en su conexión de pruebas: crea productos nuevos con stock 50, conserva íntegro un producto previo con el mismo código y mantiene el stock en 47 después de descontar tres unidades y repetir dos veces la inicialización. No acredita la existencia de ese proveedor en un servicio real ni una Saga completa.

Los esquemas creados por estas pruebas se retiran al terminar. Las pruebas no arrancaron RabbitMQ ni el Compose completo y no modificaron datos, volúmenes o contenedores preexistentes. La integración final en Program.cs, la auditoría por actor de eventos y la idempotencia completa de Saga continúan pendientes; no hay Outbox en Productos.

## Evidencia de verificación — 21 de noviembre de 2026

Punto de partida confirmado: origin JesusxAriel/ProyectoFinal_Arquitectura_EquipoDinamita, rama feature/productos-postgresql, árbol limpio. Git requirió safe.directory solo para cada comando por diferencia de propietario del sandbox; no se cambió la configuración global.

| Comando/verificación ejecutada | Resultado final |
|---|---|
| dotnet restore Proyecto_Microservicios.slnx; restore solución Productos tras añadir Tests | Correctos. El primer build no pudo descargar paquetes por restricción de red; la restauración autorizada resolvió ese bloqueo. |
| dotnet build Servicio3.Productos/PuntoMarket.Productos.slnx --no-restore | Correcto, 0 advertencias y 0 errores |
| dotnet build Proyecto_Microservicios.slnx --no-restore | Correcto, 0 advertencias y 0 errores |
| dotnet test Servicio3.Productos/PuntoMarket.Productos.slnx --no-build --no-restore | 33 aprobadas, 1 omitida (PostgreSQL real aislado) |
| dotnet test Proyecto_Microservicios.slnx --no-restore | 562 aprobadas, 0 fallidas, 15 omitidas (14 de MongoDB y 1 de PostgreSQL) |
| dotnet test Servicio4.Proveedores/Proveedores.slnx --no-restore | 167 aprobadas, 0 fallidas, 14 omitidas de MongoDB |
| docker compose config --quiet | Bloqueado por ausencia de variables privadas del entorno común |
| docker --config artifacts/docker-config-test compose --env-file artifacts/productos-compose.env.tmp config --quiet | Correcto con valores sintéticos temporales; solo sintaxis/configuración, sin arrancar servicios |
| git diff --check | Correcto |

Desglose raíz: Clientes 54, Usuarios 186, Gateway 16, Frontend 106, Productos 33 aprobadas/1 omitida, Proveedores 167 aprobadas/14 omitidas.

Persistencia: se inicializó un cluster PostgreSQL 18.6 nuevo en artifacts/productos-pg-<GUID>, publicado exclusivamente en 127.0.0.1:55439, usando binarios locales, sin tocar instancias existentes. La prueba creó y retiró su propio esquema. Se comprobó migración repetible, catálogos, CRUD, restricciones, historial, rollback y auditoría. El proceso temporal se detuvo al finalizar; los archivos locales de prueba quedan excluidos de Git. Compose utiliza PostgreSQL 17; su ejecución en contenedor no se verificó aquí.

Límites: Docker no tiene daemon accesible y no hay .env común configurado. No se arrancó la pila, no se verificó el realm persistido ni login/CRUD real en navegador, ni el 401/403 contra Keycloak efectivo. Esas respuestas sí se verificaron automáticamente con JWT firmado de prueba y el pipeline real de autorización. Sin servidor MongoDB exclusivo se omitieron sus 14 pruebas. No se publicaron secretos, se borraron volúmenes, se modificó el CRUD de Proveedores ni se hizo commit/push.
