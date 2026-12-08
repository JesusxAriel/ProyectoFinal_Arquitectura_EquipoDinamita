[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Usuario,
    [Parameter(Mandatory = $true)][securestring]$Contrasena,
    [string]$Gateway = 'http://localhost:5000'
)

$ErrorActionPreference = 'Stop'
$Gateway = $Gateway.TrimEnd('/')
$raiz = Split-Path -Parent $PSScriptRoot
$cabeceras = @{}

function Invoke-Api {
    param([string]$Metodo, [string]$Ruta, $Cuerpo)

    $parametros = @{ Method = $Metodo; Uri = "$Gateway/$Ruta"; Headers = $cabeceras; UseBasicParsing = $true }
    if ($null -ne $Cuerpo) {
        $parametros.Body = [System.Text.Encoding]::UTF8.GetBytes(($Cuerpo | ConvertTo-Json -Depth 5))
        $parametros.ContentType = 'application/json; charset=utf-8'
    }
    $respuesta = Invoke-WebRequest @parametros
    $texto = [System.Text.Encoding]::UTF8.GetString($respuesta.RawContentStream.ToArray())
    if ($texto) { return $texto | ConvertFrom-Json }
}

function Get-DetalleDeError {
    param($Fallo)

    $texto = if ($Fallo.ErrorDetails) { $Fallo.ErrorDetails.Message }
    if (-not $texto -and $Fallo.Exception.Response -is [System.Net.HttpWebResponse]) {
        $flujo = $Fallo.Exception.Response.GetResponseStream()
        $flujo.Position = 0
        $texto = (New-Object System.IO.StreamReader($flujo, [System.Text.Encoding]::UTF8)).ReadToEnd()
    }
    if (-not $texto) { return $Fallo.Exception.Message }
    try { $cuerpo = $texto | ConvertFrom-Json } catch { return $texto }
    if ($cuerpo.detail) { return $cuerpo.detail }
    if ($cuerpo.error) { return $cuerpo.error }
    return $texto
}

function ConvertTo-LiteralSql {
    param([string]$Texto)

    $partes = foreach ($caracter in $Texto.ToCharArray()) {
        if ([int]$caracter -gt 127) { '\{0:X4}' -f [int]$caracter }
        elseif ($caracter -eq "'") { "''" }
        else { [string]$caracter }
    }
    return "U&'$(-join $partes)'"
}

function Get-Todos {
    param([string]$Ruta)

    $pagina = 1
    do {
        $respuesta = Invoke-Api -Metodo Get -Ruta "$($Ruta)&pagina=$pagina&tamanoPagina=100"
        $respuesta.items
        $pagina++
    } while (@($respuesta.items).Count -eq 100)
}

$categorias = @(
    'Lácteos y Derivados', 'Bebidas y Gaseosas', 'Abarrotes', 'Embutidos y Fiambres',
    'Snacks y Galletas', 'Limpieza del Hogar', 'Cuidado Personal', 'Panadería y Repostería'
)
$empaques = @(
    'Bolsa', 'Botella Plástica', 'Envase Plástico', 'Botella Vidrio', 'Paquete',
    'Paquete Sellado', 'Barra', 'Tubo', 'Lata'
)

$proveedores = @(
    @{ Clave = 'pil'; Nombre = 'PIL Andina S.A.'; Telefono = '74112233'; Correo = 'ventas.cbba@pilandina.com.bo'; Autogestionado = $false }
    @{ Clave = 'embol'; Nombre = 'EMBOL S.A. (Coca-Cola)'; Telefono = '74556677'; Correo = 'pedidos.cbba@embol.com.bo'; Autogestionado = $false }
    @{ Clave = 'sofia'; Nombre = 'Sofía SHE S.A.'; Telefono = '74889900'; Correo = 'contacto.cbba@sofia.com.bo'; Autogestionado = $true }
    @{ Clave = 'cbn'; Nombre = 'CBN (Cervecería Boliviana Nacional)'; Telefono = '74224466'; Correo = 'distribucion@cbn.com.bo'; Autogestionado = $false }
    @{ Clave = 'unilever'; Nombre = 'Unilever Bolivia'; Telefono = '74335577'; Correo = 'atencion@unilever.com'; Autogestionado = $false }
    @{ Clave = 'venado'; Nombre = 'Industrias Venado S.A. (Kris)'; Telefono = '74118899'; Correo = 'ventas@venado.com.bo'; Autogestionado = $false }
    @{ Clave = 'arcor'; Nombre = 'Arcor Bolivia'; Telefono = '74778811'; Correo = 'pedidos@arcor.com.bo'; Autogestionado = $false }
)

$productos = @(
    @('LAC-001', 'Leche Entera PIL 1L', 'Lácteos y Derivados', 'Bolsa', 6.50, 5.20, 120, 'pil'),
    @('LAC-002', 'Yogurt Frutado PIL 1kg', 'Lácteos y Derivados', 'Botella Plástica', 12.00, 9.50, 45, 'pil'),
    @('LAC-003', 'Mantequilla con Sal PIL 200g', 'Lácteos y Derivados', 'Envase Plástico', 14.50, 11.80, 30, 'pil'),
    @('BEB-001', 'Coca-Cola Sabor Original 2L', 'Bebidas y Gaseosas', 'Botella Plástica', 11.00, 9.00, 80, 'embol'),
    @('BEB-002', 'Fanta Naranja 2L', 'Bebidas y Gaseosas', 'Botella Plástica', 10.50, 8.50, 50, 'embol'),
    @('BEB-003', 'Agua Vital Sin Gas 2L', 'Bebidas y Gaseosas', 'Botella Plástica', 6.00, 4.50, 100, 'embol'),
    @('BEB-004', 'Cerveza Paceña 620ml', 'Bebidas y Gaseosas', 'Botella Vidrio', 12.00, 9.80, 150, 'cbn'),
    @('ABA-001', 'Mayonesa Kris 500g', 'Abarrotes', 'Bolsa', 14.00, 11.20, 60, 'venado'),
    @('ABA-002', 'Ketchup Kris 500g', 'Abarrotes', 'Bolsa', 12.50, 10.00, 55, 'venado'),
    @('ABA-003', 'Salsa de Tomate Kris 400g', 'Abarrotes', 'Bolsa', 8.00, 6.20, 70, 'venado'),
    @('EMB-001', 'Chorizo Parrillero Sofía 500g', 'Embutidos y Fiambres', 'Paquete', 28.50, 23.50, 25, 'sofia'),
    @('EMB-002', 'Jamón Premium Sofía 200g', 'Embutidos y Fiambres', 'Paquete Sellado', 18.00, 14.50, 40, 'sofia'),
    @('EMB-003', 'Salchicha de Pollo Sofía 500g', 'Embutidos y Fiambres', 'Paquete', 16.50, 13.00, 35, 'sofia'),
    @('SNA-001', 'Galletas Moka Arcor 110g', 'Snacks y Galletas', 'Paquete', 4.50, 3.20, 90, 'arcor'),
    @('SNA-002', 'Bon o Bon Leche Display x18', 'Snacks y Galletas', 'Paquete', 27.00, 21.50, 30, 'arcor'),
    @('LIM-001', 'Detergente OMO Multiacción 800g', 'Limpieza del Hogar', 'Bolsa', 15.00, 12.00, 60, 'unilever'),
    @('LIM-002', 'Lavavajillas Ola Limón 500ml', 'Limpieza del Hogar', 'Botella Plástica', 8.50, 6.80, 40, 'unilever'),
    @('CUI-001', 'Jabón Lux Suave 125g', 'Cuidado Personal', 'Barra', 5.50, 4.10, 80, 'unilever'),
    @('CUI-002', 'Crema Dental Colgate Triple Acción 90g', 'Cuidado Personal', 'Tubo', 9.00, 7.00, 50, 'unilever'),
    @('PAN-001', 'Tostadas Trigo PIL 200g', 'Panadería y Repostería', 'Bolsa', 7.50, 5.80, 40, 'pil'),
    @('PAN-002', 'Royal Polvo de Hornear 100g', 'Panadería y Repostería', 'Lata', 6.00, 4.50, 65, 'venado')
)

$credenciales = @{ username = $Usuario; password = [System.Net.NetworkCredential]::new('', $Contrasena).Password }
try {
    $sesion = Invoke-Api -Metodo Post -Ruta 'api/auth/login' -Cuerpo $credenciales
}
catch {
    throw "No se pudo iniciar sesión en $Gateway. $(Get-DetalleDeError $_)"
}
if ($sesion.rol -ne 'Administrador') { throw 'Se requiere un usuario con el rol Administrador.' }
$cabeceras.Authorization = "Bearer $($sesion.accessToken)"

$catalogos = Invoke-Api -Metodo Get -Ruta 'api/productos/catalogos'
$faltanCategorias = @($categorias | Where-Object { $catalogos.categorias.nombre -notcontains $_ })
$faltanEmpaques = @($empaques | Where-Object { $catalogos.empaques.nombre -notcontains $_ })

if ($faltanCategorias.Count -gt 0 -or $faltanEmpaques.Count -gt 0) {
    $sql = ''
    foreach ($nombre in $faltanCategorias) { $sql += "INSERT INTO categoria(nombre) VALUES ($(ConvertTo-LiteralSql $nombre)) ON CONFLICT(nombre) DO NOTHING;`n" }
    foreach ($nombre in $faltanEmpaques) { $sql += "INSERT INTO empaque(nombre) VALUES ($(ConvertTo-LiteralSql $nombre)) ON CONFLICT(nombre) DO NOTHING;`n" }

    Push-Location $raiz
    try {
        $sql | docker compose exec -T productos-db sh -c 'psql -q -v ON_ERROR_STOP=1 -U $POSTGRES_USER -d $POSTGRES_DB'
        if ($LASTEXITCODE -ne 0) { throw 'No se pudieron crear las categorías y los empaques en productos-db.' }
    }
    finally {
        Pop-Location
    }
    $catalogos = Invoke-Api -Metodo Get -Ruta 'api/productos/catalogos'
    Write-Host "Catálogos creados: $($faltanCategorias.Count) categorías y $($faltanEmpaques.Count) empaques."
}

$creados = 0
$omitidos = 0
$fallidos = 0

$idsDeProveedor = @{}
$existentes = @(Get-Todos 'api/proveedores?estado=Todos')
foreach ($proveedor in $proveedores) {
    $actual = $existentes | Where-Object { $_.nombreEmpresa -eq $proveedor.Nombre -and $_.estaActivo } | Select-Object -First 1
    if ($actual) {
        $idsDeProveedor[$proveedor.Clave] = $actual.id
        $omitidos++
        Write-Host "Proveedor omitido (ya existe): $($proveedor.Nombre)"
        continue
    }
    try {
        $nuevo = Invoke-Api -Metodo Post -Ruta 'api/proveedores' -Cuerpo @{
            nombreEmpresa     = $proveedor.Nombre
            numeroEmpresa     = $proveedor.Telefono
            correoReferencia  = $proveedor.Correo
            esAutogestionado  = $proveedor.Autogestionado
        }
        $idsDeProveedor[$proveedor.Clave] = $nuevo.id
        $creados++
        Write-Host "Proveedor creado: $($proveedor.Nombre)"
    }
    catch {
        $fallidos++
        Write-Warning "No se pudo crear el proveedor $($proveedor.Nombre). $(Get-DetalleDeError $_)"
    }
}

$registrados = @(Get-Todos 'api/productos?estado=Todos')
foreach ($fila in $productos) {
    $codigo, $nombre, $categoria, $empaque, $precioVenta, $costo, $stock, $clave = $fila
    if ($registrados | Where-Object { $_.codigo -eq $codigo -or $_.nombre -eq $nombre }) {
        $omitidos++
        Write-Host "Producto omitido (ya existe): $nombre"
        continue
    }
    if (-not $idsDeProveedor.ContainsKey($clave)) {
        $fallidos++
        Write-Warning "No se pudo crear $nombre porque falta su proveedor."
        continue
    }
    try {
        $null = Invoke-Api -Metodo Post -Ruta 'api/productos' -Cuerpo @{
            codigo      = $codigo
            nombre      = $nombre
            costo       = $costo
            precioVenta = $precioVenta
            categoriaId = ($catalogos.categorias | Where-Object { $_.nombre -eq $categoria }).id
            empaqueId   = ($catalogos.empaques | Where-Object { $_.nombre -eq $empaque }).id
            proveedorId = $idsDeProveedor[$clave]
            stock       = $stock
        }
        $creados++
        Write-Host "Producto creado: $nombre (stock $stock)"
    }
    catch {
        $fallidos++
        Write-Warning "No se pudo crear el producto $nombre. $(Get-DetalleDeError $_)"
    }
}

Write-Host "Terminado. Creados: $creados. Omitidos: $omitidos. Con error: $fallidos."
if ($fallidos -gt 0) { exit 1 }
