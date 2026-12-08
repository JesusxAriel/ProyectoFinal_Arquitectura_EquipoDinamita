[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Usuario,
    [Parameter(Mandatory = $true)][securestring]$Contrasena,
    [string]$Gateway = 'http://localhost:5000'
)

$ErrorActionPreference = 'Stop'
$Gateway = $Gateway.TrimEnd('/')
$raiz = Split-Path -Parent $PSScriptRoot
$invariante = [System.Globalization.CultureInfo]::InvariantCulture
$azar = New-Object System.Random 20261208
$cabeceras = @{}

$stockMinimo = 15
$stockMaximo = 150
# Productos que se dejan con poco stock para mostrar el rechazo por stock insuficiente.
$pocoStock = @{ 'EMB-001' = 3; 'SNA-002' = 2; 'LAC-003' = 4 }

$clientesDemo = @(
    @('6482913', 'Carolina Torrez', 'carolina.torrez@example.com', '76543210'),
    @('7129845', 'Laura Ponce', $null, '69876543'),
    @('5938172', 'Bernardo Cruz', 'bernardo.cruz@example.com', '71234567'),
    @('8341276', 'Marco Antonio Mamani', $null, '67891234'),
    @('4726519', 'Rosario Quispe', 'rosario.quispe@example.com', '72345678'),
    @('9015634', 'Daniela Choque', $null, '60123456'),
    @('6670248', 'Jhonny Condori', $null, '73456789'),
    @('7854391', 'Lucía Villca', 'lucia.villca@example.com', '68012345'),
    @('5182763', 'Fernando Rojas', $null, '74567890'),
    @('10384752', 'Gabriela Mendoza', 'gabriela.mendoza@example.com', '65432109'),
    @('4439087', 'Álvaro Vargas', $null, '75678901'),
    @('8827105', 'Patricia Flores', 'patricia.flores@example.com', '61234098'),
    @('3951824', 'Rodrigo Aliaga', $null, '77889900'),
    @('12056439', 'Sandra Camacho', 'sandra.camacho@example.com', '63322110'),
    @('6203918', 'Wilson Gutiérrez', $null, '79001122')
)

function Connect-Api {
    $credenciales = @{ username = $Usuario; password = [System.Net.NetworkCredential]::new('', $Contrasena).Password }
    $sesion = Send-Peticion -Metodo Post -Ruta 'api/auth/login' -Cuerpo $credenciales
    if ($sesion.rol -ne 'Administrador') { throw 'Se requiere un usuario con el rol Administrador.' }
    $cabeceras.Authorization = "Bearer $($sesion.accessToken)"
}

function Send-Peticion {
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

function Invoke-Api {
    param([string]$Metodo, [string]$Ruta, $Cuerpo)

    try {
        return Send-Peticion -Metodo $Metodo -Ruta $Ruta -Cuerpo $Cuerpo
    }
    catch {
        # El token de Keycloak vence a los pocos minutos: se pide otro y se repite una vez.
        if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 401) {
            $cabeceras.Remove('Authorization')
            Connect-Api
            return Send-Peticion -Metodo $Metodo -Ruta $Ruta -Cuerpo $Cuerpo
        }
        throw
    }
}

function Get-Todos {
    param([string]$Ruta)

    $pagina = 1
    do {
        $respuesta = Invoke-Api -Metodo Get -Ruta "$($Ruta)pagina=$pagina&tamanoPagina=100"
        $respuesta.items
        $pagina++
    } while (@($respuesta.items).Count -eq 100)
}

function Invoke-Sql {
    param([ValidateSet('ventas-db', 'reportes-db', 'productos-db')][string]$Servicio, [string]$Sql)

    $comando = if ($Servicio -eq 'productos-db') {
        'psql -q -At -v ON_ERROR_STOP=1 -U $POSTGRES_USER -d $POSTGRES_DB'
    }
    else {
        'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -uroot -N $MYSQL_DATABASE'
    }
    Push-Location $raiz
    try {
        $salida = $Sql | docker compose exec -T $Servicio sh -c $comando
        if ($LASTEXITCODE -ne 0) { throw "Falló la consulta en $Servicio." }
        return $salida
    }
    finally {
        Pop-Location
    }
}

function ConvertTo-FechaUtc {
    param($Valor)

    if ($Valor -is [datetime]) { return $Valor.ToUniversalTime() }
    return [System.DateTimeOffset]::Parse($Valor, $invariante, [System.Globalization.DateTimeStyles]::AssumeUniversal).UtcDateTime
}

function Get-Barajado {
    param([object[]]$Lista)

    return @($Lista | Sort-Object { $azar.Next() })
}

function Wait-Venta {
    param([int]$Id, [string]$Distinto)

    for ($intento = 0; $intento -lt 120; $intento++) {
        $venta = Invoke-Api -Metodo Get -Ruta "api/ventas/$Id"
        if ($venta.estado -ne $Distinto) { return $venta }
        Start-Sleep -Milliseconds 500
    }
    throw "La venta $Id sigue en estado $Distinto después de 60 segundos. Revise que RabbitMQ y los servicios estén activos."
}

# Fechas (hora de Bolivia, UTC-4) de un mes: algunos días con varias ventas y otros sin ninguna.
function Get-FechasDelMes {
    param([datetime]$Mes, [int]$Cantidad, [datetime]$Limite)

    $dias = @()
    for ($dia = $Mes; $dia.Month -eq $Mes.Month; $dia = $dia.AddDays(1)) {
        if ($dia.AddHours(8).AddMinutes(15) -le $Limite) { $dias += $dia }
    }
    if ($dias.Count -eq 0) { return @() }

    $conVentas = @(Get-Barajado $dias | Select-Object -First ([Math]::Min($dias.Count, [int][Math]::Ceiling($Cantidad * 0.6))))
    $elegidos = @($conVentas)
    while ($elegidos.Count -lt $Cantidad) { $elegidos += $conVentas[$azar.Next($conVentas.Count)] }

    foreach ($dia in $elegidos) {
        $apertura = $dia.AddHours(8).AddMinutes(5)
        $cierre = $dia.AddHours(19).AddMinutes(30)
        if ($Limite -lt $cierre) { $cierre = $Limite }
        $apertura.AddSeconds($azar.Next(0, [int]($cierre - $apertura).TotalSeconds + 1))
    }
}

Connect-Api
$ahoraUtc = [datetime]::UtcNow
$ahoraBolivia = $ahoraUtc.AddHours(-4)
$mesActual = New-Object datetime $ahoraBolivia.Year, $ahoraBolivia.Month, 1
$primerMes = $mesActual.AddMonths(-2)

# 1. Clientes (idempotente por NIT/CI)
$clientes = @(Get-Todos 'api/clientes?estado=Todos&')
$creadosClientes = 0
foreach ($fila in $clientesDemo) {
    $nit, $nombre, $correo, $telefono = $fila
    if ($clientes | Where-Object { $_.nitCi -eq $nit }) { continue }
    $null = Invoke-Api -Metodo Post -Ruta 'api/clientes' -Cuerpo @{ nitCi = $nit; razonSocial = $nombre; correo = $correo; telefono = $telefono }
    $creadosClientes++
}
Write-Host "Clientes creados: $creadosClientes. Omitidos (NIT/CI ya registrado): $($clientesDemo.Count - $creadosClientes)."
$clientes = @(Get-Todos 'api/clientes?estado=Todos&')
$generico = $clientes | Where-Object { $_.esGenerico } | Select-Object -First 1
if (-not $generico) { throw 'No se encontró el cliente genérico.' }
$registrados = @(Get-Barajado @($clientesDemo | ForEach-Object { $nit = $_[0]; $clientes | Where-Object { $_.nitCi -eq $nit -and $_.estaActivo } }))

# 2. No duplicar: si ya hay ventas del primer mes, la carga ya se hizo
$yaCargadas = @(Get-Todos 'api/ventas?' | Where-Object { (ConvertTo-FechaUtc $_.fecha).AddHours(-4) -lt $primerMes.AddMonths(1) })
if ($yaCargadas.Count -gt 0) {
    Write-Warning "Ya existen $($yaCargadas.Count) ventas de $($primerMes.ToString('MM/yyyy')) o anteriores: las ventas de demostración ya se cargaron. No se crea ninguna."
    return
}

# 3. Plan de ventas
$productos = @(Get-Todos 'api/productos?estado=Activos&' | Sort-Object codigo)
if ($productos.Count -lt 10) { throw 'Primero cargue los productos con scripts/seed-demo.ps1.' }
$inicial = @{}
foreach ($p in $productos) { $inicial[$p.codigo] = [int]$p.stock }

$limite = $ahoraBolivia.AddMinutes(-10)
$meses = @(
    @{ Mes = $primerMes; Cantidad = 12; Anuladas = 1; Canceladas = 1 },
    @{ Mes = $mesActual.AddMonths(-1); Cantidad = 18; Anuladas = 2; Canceladas = 1 },
    @{ Mes = $mesActual; Cantidad = 10; Anuladas = 1; Canceladas = 0 }
)
$plan = @()
foreach ($m in $meses) {
    $fechas = @(Get-FechasDelMes -Mes $m.Mes -Cantidad $m.Cantidad -Limite $limite | Sort-Object)
    if ($fechas.Count -eq 0) { Write-Warning "$($m.Mes.ToString('MM/yyyy')) todavía no tiene horario comercial transcurrido."; continue }
    $posiciones = @(Get-Barajado @(0..($fechas.Count - 1)))
    for ($i = 0; $i -lt $fechas.Count; $i++) {
        $orden = [array]::IndexOf($posiciones, $i)
        $tipo = if ($orden -lt $m.Anuladas) { 'Anulada' } elseif ($orden -lt $m.Anuladas + $m.Canceladas) { 'Cancelada' } else { 'Confirmada' }
        $plan += [pscustomobject]@{ Local = $fechas[$i]; Tipo = $tipo; Cliente = $null; Lineas = [ordered]@{}; Objetivo = 1 + $azar.Next(4); Id = 0; Numero = ''; Anulacion = $null }
    }
}

$confirmadas = @($plan | Where-Object { $_.Tipo -eq 'Confirmada' })

# Los productos de poco stock se agotan casi del todo con ventas confirmadas.
foreach ($codigo in @($pocoStock.Keys | Sort-Object)) {
    if (-not $inicial.ContainsKey($codigo)) { continue }
    $pendiente = $inicial[$codigo] - $pocoStock[$codigo]
    $destinos = @(Get-Barajado @($confirmadas | Where-Object { $_.Lineas.Count -lt 3 }) | Select-Object -First 5)
    for ($i = 0; $i -lt $destinos.Count -and $pendiente -gt 0; $i++) {
        $porcion = [int][Math]::Ceiling($pendiente / ($destinos.Count - $i))
        $destinos[$i].Lineas[$codigo] = $porcion
        $pendiente -= $porcion
    }
}

# El resto de las líneas, sin bajar ningún producto del mínimo.
$disponible = @{}
foreach ($p in $productos) {
    if (-not $pocoStock.ContainsKey($p.codigo)) { $disponible[$p.codigo] = [Math]::Max(0, $inicial[$p.codigo] - $stockMinimo) }
}
$bajos = @($disponible.Keys | Where-Object { $inicial[$_] -lt $stockMinimo })
if ($bajos.Count -gt 0) {
    Write-Warning "Estos productos ya tienen menos de $stockMinimo unidades y no se venderán (la API de Productos no permite aumentar el stock): $($bajos -join ', ')."
}
foreach ($venta in @($plan | Where-Object { $_.Tipo -ne 'Cancelada' })) {
    $lineas = [Math]::Max($venta.Objetivo, $venta.Lineas.Count)
    while ($venta.Lineas.Count -lt $lineas) {
        $candidatos = @($disponible.Keys | Where-Object { $disponible[$_] -gt 0 -and -not $venta.Lineas.Contains($_) } | Sort-Object)
        if ($candidatos.Count -eq 0) { break }
        $codigo = $candidatos[$azar.Next($candidatos.Count)]
        $cantidad = [Math]::Min(1 + $azar.Next(4), $disponible[$codigo])
        $venta.Lineas[$codigo] = $cantidad
        if ($venta.Tipo -eq 'Confirmada') { $disponible[$codigo] -= $cantidad }
    }
    if ($venta.Lineas.Count -eq 0) { throw 'El stock actual no alcanza para el plan de ventas y la API de Productos no permite aumentarlo.' }
}

# Clientes: cerca de un tercio al genérico y el resto repartido entre los registrados.
$turno = 0
$posicion = 0
foreach ($venta in Get-Barajado $plan) {
    if ($posicion++ % 3 -eq 0 -or $registrados.Count -eq 0) { $venta.Cliente = $generico }
    else { $venta.Cliente = $registrados[$turno++ % $registrados.Count] }
}

# 4. Crear las ventas por la API, en orden cronológico, para que pasen por la saga completa
$porCodigo = @{}
foreach ($p in $productos) { $porCodigo[$p.codigo] = $p }
$creadas = @()
$fallo = $null
try {
    foreach ($venta in @($plan | Sort-Object Local)) {
        if ($venta.Tipo -eq 'Cancelada') {
            $candidatos = @($disponible.Keys | Sort-Object)
            $codigo = $candidatos[$azar.Next($candidatos.Count)]
            $actual = Invoke-Api -Metodo Get -Ruta "api/productos/$($porCodigo[$codigo].id)"
            $venta.Lineas = [ordered]@{ $codigo = [int]$actual.stock + 5 }
        }
        $lineas = @(foreach ($codigo in @($venta.Lineas.Keys)) {
            $p = $porCodigo[$codigo]
            @{ productoId = $p.id; descripcion = $p.nombre; cantidad = $venta.Lineas[$codigo]; precioUnitario = $p.precioVenta }
        })
        $respuesta = Invoke-Api -Metodo Post -Ruta 'api/ventas' -Cuerpo @{ idCliente = $venta.Cliente.id; lineas = $lineas }
        $venta.Id = $respuesta.ventaId
        $venta.Numero = $respuesta.nroComprobante
        $creadas += $venta

        $resultado = Wait-Venta -Id $venta.Id -Distinto 'Pendiente'
        $esperado = if ($venta.Tipo -eq 'Cancelada') { 'Cancelada' } else { 'Confirmada' }
        if ($resultado.estado -ne $esperado) { throw "La venta $($venta.Id) quedó $($resultado.estado) y se esperaba $esperado. $($resultado.motivoAnulacion)" }
        Write-Host ("Venta {0,3}  {1:dd/MM HH:mm}  {2}  {3}" -f $venta.Id, $venta.Local, $resultado.estado, $venta.Cliente.razonSocial)
    }

    # Reportes genera el comprobante de forma asíncrona: se espera antes de anular.
    $idsConComprobante = @($creadas | Where-Object { $_.Tipo -ne 'Cancelada' } | ForEach-Object { $_.Id })
    for ($intento = 0; $intento -lt 60; $intento++) {
        $hay = [int](Invoke-Sql reportes-db "SELECT COUNT(*) FROM Comprobante WHERE ventaId IN ($($idsConComprobante -join ','));")
        if ($hay -eq $idsConComprobante.Count) { break }
        Start-Sleep -Seconds 1
    }
    if ($hay -ne $idsConComprobante.Count) { throw "Reportes tiene $hay de $($idsConComprobante.Count) comprobantes." }

    foreach ($venta in @($creadas | Where-Object { $_.Tipo -eq 'Anulada' })) {
        $null = Invoke-Api -Metodo Post -Ruta "api/ventas/$($venta.Id)/anular" -Cuerpo @{ motivo = 'Devolución del cliente (dato de demostración)' }
        $minutos = 15 + $azar.Next(120)
        $anulacion = $venta.Local.AddMinutes($minutos)
        $cierre = $venta.Local.Date.AddHours(20).AddMinutes(-1)
        if ($anulacion -gt $cierre) { $anulacion = $cierre }
        if ($anulacion -gt $limite) { $anulacion = $limite.AddMinutes(5) }
        $venta.Anulacion = $anulacion
        Write-Host "Venta $($venta.Id) anulada."
    }
}
catch {
    $fallo = $_
    Write-Warning "La carga se interrumpió: $($_.Exception.Message) Se fecharán las ventas ya creadas."
}

if ($creadas.Count -eq 0) { throw $fallo }

# Espera a que terminen todos los mensajes antes de reescribir fechas.
$ids = ($creadas | ForEach-Object { $_.Id }) -join ','
$anuladas = @($creadas | Where-Object { $_.Anulacion })
for ($intento = 0; $intento -lt 60; $intento++) {
    $sinEnviar = [int](Invoke-Sql ventas-db "SELECT COUNT(*) FROM Outbox WHERE estado <> 'CONFIRMADO' AND JSON_EXTRACT(payload,'$.ventaId') IN ($ids);")
    $marcadas = [int](Invoke-Sql reportes-db "SELECT COUNT(*) FROM Comprobante WHERE estado='ANULADA' AND ventaId IN ($ids);")
    if ($sinEnviar -eq 0 -and $marcadas -ge $anuladas.Count) { break }
    Start-Sleep -Seconds 1
}

# 5. Reescribir las fechas (UTC) y el número de comprobante: una transacción por base
$sqlVentas = "START TRANSACTION;`n"
$sqlReportes = "START TRANSACTION;`n"
foreach ($venta in $creadas) {
    $utc = $venta.Local.AddHours(4)
    $t = "'$($utc.ToString('yyyy-MM-dd HH:mm:ss', $invariante))'"
    $a = if ($venta.Anulacion) { "'$($venta.Anulacion.AddHours(4).ToString('yyyy-MM-dd HH:mm:ss', $invariante))'" } else { 'NULL' }
    $iso = $utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $invariante)
    $viejo = $venta.Numero
    $nuevo = "V-$($venta.Local.ToString('yyyyMMdd-HHmmss', $invariante))-$($viejo.Substring($viejo.Length - 4))"
    $venta.Numero = $nuevo
    $id = $venta.Id

    $sqlVentas += @"
SET @c := (SELECT fechaCreacion FROM Venta WHERE id=$id);
SET @a := (SELECT fechaAnulacion FROM Venta WHERE id=$id);
UPDATE BitacoraSaga SET
  detalle = REPLACE(detalle, '$viejo', '$nuevo'),
  fecha = IF(@a IS NOT NULL AND fecha >= @a,
             DATE_ADD($a, INTERVAL TIMESTAMPDIFF(SECOND, @a, fecha) SECOND),
             DATE_ADD($t, INTERVAL GREATEST(TIMESTAMPDIFF(SECOND, @c, fecha), 0) SECOND))
WHERE idVenta=$id;
UPDATE DetalleVenta SET fechaCreacion=$t WHERE idVenta=$id;
UPDATE Outbox SET
  fechaEnvio = DATE_ADD(IF(routingKey='venta.anulada', $a, $t), INTERVAL GREATEST(TIMESTAMPDIFF(SECOND, IF(routingKey='venta.anulada', @a, @c), fechaEnvio), 0) SECOND),
  fechaCreacion = IF(routingKey='venta.anulada', $a, $t),
  payload = IF(routingKey='venta.confirmada', JSON_SET(payload, '$.nroComprobante', '$nuevo', '$.fecha', '$iso'), payload)
WHERE JSON_EXTRACT(payload,'$.ventaId')=$id;
UPDATE Venta SET nroComprobante='$nuevo', fechaVenta=$t, fechaCreacion=$t,
  fechaModificacion = IF(@a IS NULL, DATE_ADD($t, INTERVAL 2 SECOND), $a),
  fechaAnulacion = IF(@a IS NULL, NULL, $a)
WHERE id=$id;

"@
    $sqlReportes += "UPDATE Comprobante SET nroComprobante='$nuevo', fecha=$t, generado_en=DATE_ADD($t, INTERVAL 2 SECOND), anulado_en=IF(anulado_en IS NULL, NULL, DATE_ADD($a, INTERVAL 2 SECOND)) WHERE ventaId=$id;`n"
}
$null = Invoke-Sql ventas-db ($sqlVentas + "COMMIT;`n")
$null = Invoke-Sql reportes-db ($sqlReportes + "COMMIT;`n")

# 6. Comprobaciones
$problemas = @()
$repetidos = [int](Invoke-Sql ventas-db 'SELECT COUNT(*) - COUNT(DISTINCT nroComprobante) FROM Venta;') +
    [int](Invoke-Sql reportes-db 'SELECT COUNT(*) - COUNT(DISTINCT nroComprobante) FROM Comprobante;')
if ($repetidos -ne 0) { $problemas += "Hay $repetidos números de comprobante repetidos." }

$futuras = [int](Invoke-Sql ventas-db @'
SELECT (SELECT COUNT(*) FROM Venta WHERE GREATEST(fechaVenta, fechaCreacion, IFNULL(fechaModificacion, fechaVenta), IFNULL(fechaAnulacion, fechaVenta)) > UTC_TIMESTAMP())
     + (SELECT COUNT(*) FROM DetalleVenta WHERE fechaCreacion > UTC_TIMESTAMP())
     + (SELECT COUNT(*) FROM BitacoraSaga WHERE fecha > UTC_TIMESTAMP())
     + (SELECT COUNT(*) FROM Outbox WHERE GREATEST(fechaCreacion, IFNULL(fechaEnvio, fechaCreacion)) > UTC_TIMESTAMP());
'@) + [int](Invoke-Sql reportes-db 'SELECT COUNT(*) FROM Comprobante WHERE GREATEST(fecha, IFNULL(generado_en, fecha), IFNULL(anulado_en, fecha)) > UTC_TIMESTAMP();')
if ($futuras -ne 0) { $problemas += "Hay $futuras registros con fecha posterior a ahora." }

$enVentas = @(Invoke-Sql ventas-db "SELECT CONCAT(id,'|',nroComprobante,'|',fechaVenta) FROM Venta WHERE id IN ($ids) AND estado IN ('CONFIRMADA','ANULADA') ORDER BY id;")
$enReportes = @(Invoke-Sql reportes-db "SELECT CONCAT(ventaId,'|',nroComprobante,'|',fecha) FROM Comprobante WHERE ventaId IN ($ids) ORDER BY ventaId;")
if (($enVentas -join "`n") -ne ($enReportes -join "`n")) { $problemas += 'Ventas y Reportes no coinciden en número o fecha de algún comprobante.' }

$stockEnBase = @{}
foreach ($fila in Invoke-Sql productos-db 'SELECT codigo, stock FROM producto;') {
    $codigo, $cantidad = $fila.Split('|')
    $stockEnBase[$codigo] = [int]$cantidad
}
$tabla = foreach ($p in $productos) {
    $vendido = 0
    $anulado = 0
    foreach ($venta in $creadas) {
        if ($venta.Tipo -eq 'Cancelada' -or -not $venta.Lineas.Contains($p.codigo)) { continue }
        $vendido += $venta.Lineas[$p.codigo]
        if ($venta.Anulacion) { $anulado += $venta.Lineas[$p.codigo] }
    }
    $final = $inicial[$p.codigo] - $vendido + $anulado
    if ($stockEnBase[$p.codigo] -ne $final) { $problemas += "Stock de $($p.codigo): se esperaba $final y la base dice $($stockEnBase[$p.codigo])." }
    if (-not $pocoStock.ContainsKey($p.codigo) -and ($final -lt $stockMinimo -or $final -gt $stockMaximo)) {
        $problemas += "Stock de $($p.codigo) fuera del rango $stockMinimo-${stockMaximo}: $final."
    }
    [pscustomobject]@{ Codigo = $p.codigo; Producto = $p.nombre; Inicial = $inicial[$p.codigo]; Vendido = $vendido; Anulado = $anulado; Final = $final; EnBase = $stockEnBase[$p.codigo] }
}
$tabla | Format-Table -AutoSize | Out-String -Width 160 | Write-Host

Write-Host 'Ventas por mes (hora de Bolivia) y estado, en toda la base:'
Invoke-Sql ventas-db "SELECT DATE_FORMAT(DATE_SUB(fechaVenta, INTERVAL 4 HOUR), '%Y-%m') AS mes, estado, COUNT(*) FROM Venta GROUP BY mes, estado ORDER BY mes, estado;" |
    ForEach-Object { Write-Host "  $($_ -replace "`t", '  ')" }

if ($fallo) { $problemas += "La carga se interrumpió: $($fallo.Exception.Message)" }
if ($problemas.Count -gt 0) {
    $problemas | ForEach-Object { Write-Warning $_ }
    exit 1
}
Write-Host "Terminado: $($creadas.Count) ventas creadas y fechadas; sin números repetidos ni fechas futuras."
