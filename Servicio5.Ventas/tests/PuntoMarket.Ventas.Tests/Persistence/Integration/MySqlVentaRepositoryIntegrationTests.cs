using System.Collections.Concurrent;
using System.Data;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Dtos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Domain.Descuentos;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence.Integration;

[Trait("Categoria", "IntegracionMySql")]
public sealed class MySqlVentaRepositoryIntegrationTests
{
    private static readonly DateTime Fecha = new(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc);
    private const string Usuario = "caja.o'hara.ñ";

    [MySqlFact]
    public async Task Crea_una_linea_con_identidad_estado_importes_cliente_fechas_y_auditoria_exactos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Nueva(new NuevaLineaVenta(7, "Café ' ñ", 3, 9.50m));
        IVentaRepository repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        Assert.True(id > 0);
        Assert.Equal(0, venta.Id);
        await VerificarAlmacenadoAsync(bd, id, venta);
    }

    [MySqlFact]
    public async Task Crea_varias_lineas_en_la_misma_venta_y_recupera_su_orden_de_insercion()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Nueva(new NuevaLineaVenta(7, "Producto siete", 2, 123.45m), new(3, "Producto tres", 3, 7.89m));
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        await VerificarAlmacenadoAsync(bd, id, venta);
        var recuperada = Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct));
        VerificarReconstruida(venta, recuperada, id);
        Assert.Equal(new[] { 7, 3 }, recuperada.Lineas.Select(l => l.ProductoId));
    }

    [MySqlFact]
    public async Task Conserva_el_snapshot_sin_generar_comprobante_normalizar_validar_negocio_ni_recalcular()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        // La hidratación admite snapshots históricos que no pasarían las reglas actuales.
        var venta = Snapshot("COMPROBANTE-ORIGINAL-'ñ", 123.45m, 7.89m,
            [DetalleVenta.Reconstruir(7, "  Descripción '); SELECT 1; -- ñ  ", 2, 5m),
             DetalleVenta.Reconstruir(7, "Mismo producto en otra línea histórica", 1, 2m)]);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        await VerificarAlmacenadoAsync(bd, id, venta);
        var recuperada = Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct));
        VerificarReconstruida(venta, recuperada, id);
        Assert.Equal(115.56m, recuperada.Total);
        Assert.Equal(12m, recuperada.Lineas.Sum(l => l.Subtotal));
        Assert.Null(recuperada.MotivoAnulacion);
        Assert.Null(recuperada.UsuarioAnulacion);
        Assert.Null(recuperada.FechaAnulacion);
        Assert.Null(recuperada.UsuarioModificacion);
        Assert.Null(recuperada.FechaModificacion);
    }

    [MySqlFact]
    public async Task Fallo_en_el_segundo_detalle_revierte_cabecera_y_el_primer_detalle()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Snapshot("ROLLBACK-DETALLE", 10m, 0m,
            [DetalleVenta.Reconstruir(7, "Primera línea válida", 1, 9m),
             DetalleVenta.Reconstruir(3, "Cantidad rechazada por CHECK", 0, 1m)]);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var error = await Assert.ThrowsAsync<MySqlException>(() => repositorio.CrearPendienteAsync(venta, bd.Ct));
        Assert.Equal(3819, error.Number);
        Assert.Contains("CK_DetalleVenta_valores", error.Message);
        Assert.Equal(0L, await ContarAsync(bd, "Venta"));
        Assert.Equal(0L, await ContarAsync(bd, "DetalleVenta"));
        // La conexión posterior acredita que el rollback terminó y liberó los recursos.
        var id = await repositorio.CrearPendienteAsync(Nueva(new NuevaLineaVenta(9, "Nueva operación", 1, 1m)), bd.Ct);
        Assert.True(id > 0);
        Assert.Equal(1L, await ContarAsync(bd, "Venta"));
        Assert.Equal(1L, await ContarAsync(bd, "DetalleVenta"));
    }

    [MySqlFact]
    public async Task Comprobante_duplicado_no_deja_nuevas_cabeceras_ni_detalles_huerfanos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Nueva(new NuevaLineaVenta(7, "Uno", 2, 3m), new(3, "Dos", 1, 4m));
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        var error = await Assert.ThrowsAsync<MySqlException>(() => repositorio.CrearPendienteAsync(venta, bd.Ct));
        Assert.Equal(1062, error.Number);
        Assert.Equal(1L, await ContarAsync(bd, "Venta"));
        Assert.Equal(2L, await ContarAsync(bd, "DetalleVenta"));
        await VerificarAlmacenadoAsync(bd, id, venta);
    }

    [MySqlFact]
    public async Task Inserciones_concurrentes_asocian_cada_detalle_a_su_identidad_propia()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var ventas = Enumerable.Range(1, 4).Select(i => Snapshot($"CONCURRENTE-{i}", i, 0,
            [DetalleVenta.Reconstruir(i, $"Línea {i}", 1, i)])).ToArray();
        var ids = await Task.WhenAll(ventas.Select(v => repositorio.CrearPendienteAsync(v, bd.Ct)));
        Assert.Equal(4, ids.Distinct().Count());
        for (var i = 0; i < ids.Length; i++)
        {
            Assert.True(ids[i] > 0);
            await VerificarAlmacenadoAsync(bd, ids[i], ventas[i]);
        }
    }

    [MySqlFact]
    public async Task Reconstruye_los_cuatro_estados_y_sus_campos_opcionales_y_auditoria_UTC()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var original = Nueva(new NuevaLineaVenta(7, "Producto", 1, 10m));
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(original, bd.Ct);
        var modificacion = Fecha.AddHours(1);
        var anulacion = Fecha.AddHours(2);
        foreach (var (sql, estado) in new[]
        {
            ("PENDIENTE", EstadoVenta.Pendiente), ("CONFIRMADA", EstadoVenta.Confirmada),
            ("ANULADA", EstadoVenta.Anulada), ("CANCELADA", EstadoVenta.Cancelada)
        })
        {
            var modificada = estado != EstadoVenta.Pendiente;
            var anulada = estado == EstadoVenta.Anulada;
            await EjecutarAsync(bd, """
                UPDATE Venta SET estado = @estado, usuarioModificacion = @usuario,
                    fechaModificacion = @fecha, motivoAnulacion = @motivo,
                    usuarioAnulacion = @anulador, fechaAnulacion = @anulacion WHERE id = @id
                """, new MySqlParameter("@estado", sql), new MySqlParameter("@usuario", modificada ? Usuario : DBNull.Value),
                new MySqlParameter("@fecha", modificada ? modificacion : DBNull.Value),
                new MySqlParameter("@motivo", anulada ? "Corrección ' ñ" : DBNull.Value),
                new MySqlParameter("@anulador", anulada ? "admin.ñ" : DBNull.Value),
                new MySqlParameter("@anulacion", anulada ? anulacion : DBNull.Value), new MySqlParameter("@id", id));
            var recuperada = Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct));
            VerificarReconstruida(original, recuperada, id);
            Assert.Equal(estado, recuperada.Estado);
            Assert.Equal(modificada ? Usuario : null, recuperada.UsuarioModificacion);
            Assert.Equal(modificada ? modificacion : (DateTime?)null, recuperada.FechaModificacion);
            Assert.Equal(anulada ? "Corrección ' ñ" : null, recuperada.MotivoAnulacion);
            Assert.Equal(anulada ? "admin.ñ" : null, recuperada.UsuarioAnulacion);
            Assert.Equal(anulada ? anulacion : (DateTime?)null, recuperada.FechaAnulacion);
            if (modificada) Assert.Equal(DateTimeKind.Utc, recuperada.FechaModificacion!.Value.Kind);
            if (anulada) Assert.Equal(DateTimeKind.Utc, recuperada.FechaAnulacion!.Value.Kind);
        }
    }

    [MySqlFact]
    public async Task Venta_inexistente_devuelve_null()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        Assert.Null(await new MySqlVentaRepository(bd.Fabrica).ObtenerAsync(12345, bd.Ct));
    }

    [MySqlFact]
    public async Task Cabecera_historica_sin_lineas_se_hidrata_sin_validar_reglas_comerciales()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var venta = Nueva(new NuevaLineaVenta(7, "Línea", 1, 10m));
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        await EjecutarAsync(bd, "DELETE FROM DetalleVenta WHERE idVenta = @id", new MySqlParameter("@id", id));
        var recuperada = Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct));
        Assert.Empty(recuperada.Lineas);
        Assert.Equal(venta.Subtotal, recuperada.Subtotal);
        Assert.Equal(venta.Total, recuperada.Total);
    }

    [MySqlFact]
    public async Task Total_almacenado_inconsistente_se_informa_sin_corregirlo_silenciosamente()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(Nueva(new NuevaLineaVenta(7, "Producto", 1, 10m)), bd.Ct);
        await EjecutarAsync(bd, "UPDATE Venta SET montoTotal = @total WHERE id = @id", new MySqlParameter("@total", 999m), new MySqlParameter("@id", id));
        await Assert.ThrowsAsync<DataException>(() => repositorio.ObtenerAsync(id, bd.Ct));
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var consulta = new MySqlCommand("SELECT montoTotal FROM Venta WHERE id = @id", conexion);
        consulta.Parameters.AddWithValue("@id", id);
        Assert.Equal(999m, Convert.ToDecimal(await consulta.ExecuteScalarAsync(bd.Ct)));
    }

    [MySqlFact]
    public async Task Importes_no_representables_del_dominio_se_rechazan_sin_redondear_ni_insertar()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        foreach (var (precio, cantidad) in new[] { (1.001m, 1), (10000000000m, 1), (4999999999.99m, 3) })
        {
            var resultado = Venta.Crear(4, "123", "Cliente", [new(7, "Producto", cantidad, precio)], new SinDescuento(), Usuario, Fecha);
            Assert.True(resultado.IsOk); // Evidencia de la diferencia de precisión con el dominio.
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repositorio.CrearPendienteAsync(resultado.Value, bd.Ct));
        }
        Assert.Equal(0L, await ContarAsync(bd, "Venta"));
        Assert.Equal(0L, await ContarAsync(bd, "DetalleVenta"));
    }

    [MySqlFact]
    public async Task Limite_exacto_DECIMAL_12_2_se_conserva_sin_desbordamiento()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Snapshot("LIMITE-DECIMAL", 9999999999.99m, 0m,
            [DetalleVenta.Reconstruir(7, "Producto", 1, 9999999999.99m)]);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        await VerificarAlmacenadoAsync(bd, id, venta);
        VerificarReconstruida(venta, Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct)), id);
    }

    [MySqlFact]
    public async Task Cancelacion_previa_se_propaga_en_creacion_y_recuperacion_sin_insertar()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repositorio.CrearPendienteAsync(Nueva(new NuevaLineaVenta(7, "Producto", 1, 1m)), cancelacion.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repositorio.ObtenerAsync(1, cancelacion.Token));
        Assert.Equal(0L, await ContarAsync(bd, "Venta"));
        Assert.Equal(0L, await ContarAsync(bd, "DetalleVenta"));
    }

    [MySqlFact]
    public async Task Errores_reales_de_persistencia_se_propagan_en_ambos_metodos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync(inicializar: false);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var creacion = await Assert.ThrowsAsync<MySqlException>(() => repositorio.CrearPendienteAsync(Nueva(new NuevaLineaVenta(7, "Producto", 1, 1m)), bd.Ct));
        var lectura = await Assert.ThrowsAsync<MySqlException>(() => repositorio.ObtenerAsync(1, bd.Ct));
        Assert.Equal(1146, creacion.Number);
        Assert.Equal(1146, lectura.Number);
    }

    [MySqlFact]
    public async Task Crear_pendiente_no_convierte_silenciosamente_una_venta_confirmada()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Nueva(new NuevaLineaVenta(7, "Producto", 1, 1m));
        Assert.True(venta.Confirmar(Usuario, Fecha.AddHours(1)).IsOk);
        await Assert.ThrowsAsync<ArgumentException>(() => new MySqlVentaRepository(bd.Fabrica).CrearPendienteAsync(venta, bd.Ct));
        Assert.Equal(0L, await ContarAsync(bd, "Venta"));
    }

    [MySqlFact]
    public async Task Lista_todos_los_estados_sin_filtro_con_los_valores_predeterminados()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var ids = await PrepararListadoAsync(bd);
        var pagina = await new MySqlVentaRepository(bd.Fabrica).ListarAsync(new(), bd.Ct);
        Assert.Equal(1, pagina.Pagina);
        Assert.Equal(10, pagina.TamanoPagina);
        Assert.Equal(5, pagina.Total);
        Assert.Equal(1, pagina.TotalPaginas);
        Assert.Equal(new[] { ids[2], ids[1], ids[4], ids[3], ids[0] }, pagina.Items.Select(v => v.Id));
        Assert.Equal(new[] { "Anulada", "Cancelada", "Confirmada", "Pendiente" }, pagina.Items.Select(v => v.Estado).Distinct().Order());
    }

    [MySqlFact]
    public Task Lista_filtra_Pendiente_y_cuenta_todas_sus_paginas() => VerificarFiltroAsync("Pendiente", [2, 0]);

    [MySqlFact]
    public Task Lista_filtra_Confirmada() => VerificarFiltroAsync("Confirmada", [1]);

    [MySqlFact]
    public Task Lista_filtra_Cancelada() => VerificarFiltroAsync("Cancelada", [3]);

    [MySqlFact]
    public Task Lista_filtra_Anulada() => VerificarFiltroAsync("Anulada", [4]);

    [MySqlFact]
    public async Task Lista_estado_vacio_equivale_a_ausencia_de_filtro_como_en_el_controlador()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await PrepararListadoAsync(bd);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var sinEstado = await repositorio.ListarAsync(new(1, 10, null), bd.Ct);
        var vacio = await repositorio.ListarAsync(new(1, 10, ""), bd.Ct);
        Assert.Equal(sinEstado.Total, vacio.Total);
        Assert.Equal(sinEstado.TotalPaginas, vacio.TotalPaginas);
        Assert.Equal(sinEstado.Items, vacio.Items);
    }

    [MySqlFact]
    public async Task Lista_pagina_globalmente_sin_repetir_ni_omitir_ventas()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var ids = await PrepararListadoAsync(bd);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var vistos = new List<int>();
        for (var numero = 1; numero <= 3; numero++)
        {
            var pagina = await repositorio.ListarAsync(new(numero, 2), bd.Ct);
            Assert.Equal(numero, pagina.Pagina);
            Assert.Equal(2, pagina.TamanoPagina);
            Assert.Equal(5, pagina.Total);
            Assert.Equal(3, pagina.TotalPaginas);
            Assert.Equal(numero == 3 ? 1 : 2, pagina.Items.Count);
            vistos.AddRange(pagina.Items.Select(v => v.Id));
        }
        Assert.Equal(new[] { ids[2], ids[1], ids[4], ids[3], ids[0] }, vistos);
        Assert.Equal(5, vistos.Distinct().Count());
    }

    [MySqlFact]
    public async Task Lista_calcula_totalPaginas_sin_redondeos_incorrectos_ni_limites_arbitrarios()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await PrepararListadoAsync(bd);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        foreach (var (tamano, paginas) in new[] { (1, 5), (2, 3), (5, 1), (6, 1), (1000, 1) })
        {
            var resultado = await repositorio.ListarAsync(new(1, tamano), bd.Ct);
            Assert.Equal(5, resultado.Total);
            Assert.Equal(paginas, resultado.TotalPaginas);
            Assert.Equal(tamano, resultado.TamanoPagina);
            Assert.Equal(Math.Min(5, tamano), resultado.Items.Count);
        }
    }

    [MySqlFact]
    public async Task Lista_ordena_por_fecha_descendente_antes_de_aplicar_LIMIT()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var ids = await PrepararListadoAsync(bd);
        var resultado = await new MySqlVentaRepository(bd.Fabrica).ListarAsync(new(1, 2), bd.Ct);
        Assert.Equal(new[] { ids[2], ids[1] }, resultado.Items.Select(v => v.Id));
        Assert.True(resultado.Items[0].Fecha > resultado.Items[1].Fecha);
        Assert.All(resultado.Items, v => Assert.Equal(DateTimeKind.Utc, v.Fecha.Kind));
    }

    [MySqlFact]
    public async Task Lista_desempata_fechas_iguales_por_id_descendente_entre_paginas()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var ids = await PrepararListadoAsync(bd);
        await EjecutarAsync(bd, "UPDATE Venta SET fechaVenta = @fecha", new MySqlParameter("@fecha", Fecha));
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var paginaUno = await repositorio.ListarAsync(new(1, 2), bd.Ct);
        var paginaDos = await repositorio.ListarAsync(new(2, 2), bd.Ct);
        var paginaTres = await repositorio.ListarAsync(new(3, 2), bd.Ct);
        Assert.Equal(ids.Reverse(), paginaUno.Items.Concat(paginaDos.Items).Concat(paginaTres.Items).Select(v => v.Id));
    }

    [MySqlFact]
    public async Task Lista_base_vacia_devuelve_cero_resultados_y_cero_paginas()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var pagina = await new MySqlVentaRepository(bd.Fabrica).ListarAsync(new(), bd.Ct);
        Assert.Empty(pagina.Items);
        Assert.Equal(0, pagina.Total);
        Assert.Equal(0, pagina.TotalPaginas);
        Assert.Equal(1, pagina.Pagina);
        Assert.Equal(10, pagina.TamanoPagina);
    }

    [MySqlFact]
    public async Task Lista_filtro_sin_coincidencias_no_cuenta_ventas_de_otro_estado()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await PrepararListadoAsync(bd);
        await EjecutarAsync(bd, "UPDATE Venta SET estado = @estado", new MySqlParameter("@estado", "PENDIENTE"));
        var pagina = await new MySqlVentaRepository(bd.Fabrica).ListarAsync(new(1, 2, "Cancelada"), bd.Ct);
        Assert.Empty(pagina.Items);
        Assert.Equal(0, pagina.Total);
        Assert.Equal(0, pagina.TotalPaginas);
    }

    [MySqlFact]
    public async Task Lista_pagina_fuera_de_rango_conserva_el_total_y_la_pagina_solicitada()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await PrepararListadoAsync(bd);
        var pagina = await new MySqlVentaRepository(bd.Fabrica).ListarAsync(new(4, 2), bd.Ct);
        Assert.Empty(pagina.Items);
        Assert.Equal(5, pagina.Total);
        Assert.Equal(3, pagina.TotalPaginas);
        Assert.Equal(4, pagina.Pagina);
        Assert.Equal(2, pagina.TamanoPagina);
    }

    [MySqlFact]
    public async Task Lista_mapea_el_snapshot_y_montoTotal_almacenado_sin_recalcular()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var original = Snapshot("HISTORICO-'ñ", 123.45m, 7.89m, [DetalleVenta.Reconstruir(7, "Detalle", 1, 1m)]);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(original, bd.Ct);
        await EjecutarAsync(bd, """
            UPDATE Venta SET montoTotal = @total, estado = @estado,
                usuarioModificacion = @modificador WHERE id = @id
            """, new MySqlParameter("@total", 987.65m), new MySqlParameter("@estado", "ANULADA"),
            new MySqlParameter("@modificador", "otro.usuario"), new MySqlParameter("@id", id));
        var pagina = await repositorio.ListarAsync(new(), bd.Ct);
        var dto = Assert.Single(pagina.Items);
        Assert.Equal(new VentaResumenDto(id, original.NroComprobante, original.Fecha, original.IdCliente,
            original.RazonSocialCliente, 987.65m, "Anulada", original.UsuarioCreacion), dto);
        Assert.Equal(DateTimeKind.Utc, dto.Fecha.Kind);
        Assert.NotEqual(original.Total, dto.Total);
    }

    [MySqlFact]
    public async Task Lista_cancelacion_previa_se_propaga_y_no_modifica_los_datos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await PrepararListadoAsync(bd);
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new MySqlVentaRepository(bd.Fabrica).ListarAsync(new(), cancelacion.Token));
        Assert.Equal(5L, await ContarAsync(bd, "Venta"));
    }

    [MySqlFact]
    public async Task Lista_propaga_el_error_real_si_la_tabla_no_existe()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync(inicializar: false);
        var error = await Assert.ThrowsAsync<MySqlException>(() => new MySqlVentaRepository(bd.Fabrica).ListarAsync(new(), bd.Ct));
        Assert.Equal(1146, error.Number);
    }

    [MySqlFact]
    public async Task Lista_rechaza_paginas_tamanos_y_consulta_invalidos_sin_normalizarlos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        await Assert.ThrowsAsync<ArgumentNullException>(() => repositorio.ListarAsync(null!, bd.Ct));
        foreach (var valor in new[] { 0, -1, int.MinValue })
        {
            var pagina = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repositorio.ListarAsync(new(valor, 10), bd.Ct));
            Assert.Equal("Pagina", pagina.ParamName);
            var tamano = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repositorio.ListarAsync(new(1, valor), bd.Ct));
            Assert.Equal("TamanoPagina", tamano.ParamName);
        }
        Assert.Equal(0L, await ContarAsync(bd, "Venta"));
    }

    [MySqlFact]
    public async Task Lista_rechaza_estados_desconocidos_sin_convertirlos_en_ausencia_de_filtro()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await PrepararListadoAsync(bd);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        foreach (var estado in new[] { "Todos", "PENDIENTE", "pendiente", " Pendiente ", " ", "1", "Confirmado", "Pendiente' OR 1=1 --" })
            await Assert.ThrowsAsync<ArgumentException>(() => repositorio.ListarAsync(new(1, 10, estado), bd.Ct));
        Assert.Equal(5L, await ContarAsync(bd, "Venta"));
    }

    [MySqlFact]
    public async Task Lista_desplazamiento_Int64_no_desborda_con_enteros_maximos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await PrepararListadoAsync(bd);
        var pagina = await new MySqlVentaRepository(bd.Fabrica).ListarAsync(new(int.MaxValue, int.MaxValue), bd.Ct);
        Assert.Empty(pagina.Items);
        Assert.Equal(int.MaxValue, pagina.Pagina);
        Assert.Equal(int.MaxValue, pagina.TamanoPagina);
        Assert.Equal(5, pagina.Total);
        Assert.Equal(1, pagina.TotalPaginas);
    }

    [MySqlFact]
    public async Task Lista_conteo_y_filas_comparten_snapshot_aunque_se_inserte_una_venta_entre_ambos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var ids = await PrepararListadoAsync(bd);
        using var configuracionConexion = bd.Fabrica.CrearConexion();
        var opciones = new MySqlConnectionStringBuilder(configuracionConexion.ConnectionString)
        {
            CommandInterceptors = typeof(PausaListadoInterceptor).AssemblyQualifiedName
        };
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:MySqlConnection"] = opciones.ConnectionString
        }).Build();
        var pausa = new PausaListado();
        Assert.True(PausasListado.TryAdd(opciones.Database, pausa));
        var tarea = Task.Run(() => new MySqlVentaRepository(new ConexionMySql(configuracion)).ListarAsync(new(), bd.Ct));
        try
        {
            await pausa.AntesDePagina.Task.WaitAsync(TimeSpan.FromSeconds(10), bd.Ct);
            var nuevo = await new MySqlVentaRepository(bd.Fabrica).CrearPendienteAsync(
                Snapshot("ENTRE-CONTEO-Y-PAGINA", 1m, 0m, [DetalleVenta.Reconstruir(99, "Nueva venta", 1, 1m)]), bd.Ct);
            pausa.Continuar.TrySetResult();
            var pagina = await tarea.WaitAsync(bd.Ct);
            Assert.Equal(5, pagina.Total);
            Assert.Equal(5, pagina.Items.Count);
            Assert.Equal(ids.Order(), pagina.Items.Select(v => v.Id).Order());
            Assert.DoesNotContain(pagina.Items, v => v.Id == nuevo);
            var posterior = await new MySqlVentaRepository(bd.Fabrica).ListarAsync(new(), bd.Ct);
            Assert.Equal(6, posterior.Total);
            Assert.Equal(6, posterior.Items.Count);
            Assert.Contains(posterior.Items, v => v.Id == nuevo);
        }
        finally
        {
            pausa.Continuar.TrySetResult();
            try { await tarea.WaitAsync(TimeSpan.FromSeconds(10)); }
            finally { PausasListado.TryRemove(opciones.Database, out _); }
        }
    }

    private static async Task<int[]> PrepararListadoAsync(BaseDatosVentasPrueba bd)
    {
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var estados = new[] { "PENDIENTE", "CONFIRMADA", "PENDIENTE", "CANCELADA", "ANULADA" };
        var dias = new[] { 0, 2, 3, 1, 1 };
        var ids = new int[5];
        for (var i = 0; i < ids.Length; i++)
        {
            ids[i] = await repositorio.CrearPendienteAsync(Snapshot($"LISTADO-{i}", 10m, 0m,
                [DetalleVenta.Reconstruir(7, "Producto", 1, 10m)]), bd.Ct);
            await EjecutarAsync(bd, "UPDATE Venta SET estado = @estado, fechaVenta = @fecha WHERE id = @id",
                new MySqlParameter("@estado", estados[i]), new MySqlParameter("@fecha", Fecha.AddDays(dias[i])),
                new MySqlParameter("@id", ids[i]));
        }
        return ids;
    }

    private static async Task VerificarFiltroAsync(string estado, int[] posiciones)
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var ids = await PrepararListadoAsync(bd);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        for (var i = 0; i < posiciones.Length; i++)
        {
            var pagina = await repositorio.ListarAsync(new(i + 1, 1, estado), bd.Ct);
            Assert.Equal(posiciones.Length, pagina.Total);
            Assert.Equal(posiciones.Length, pagina.TotalPaginas);
            var item = Assert.Single(pagina.Items);
            Assert.Equal(ids[posiciones[i]], item.Id);
            Assert.Equal(estado, item.Estado);
        }
    }

    private static readonly ConcurrentDictionary<string, PausaListado> PausasListado = new(StringComparer.Ordinal);

    private sealed class PausaListado
    {
        public TaskCompletionSource AntesDePagina { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continuar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    // Instrumentación exclusiva de pruebas: pausa el comando, pero nunca reemplaza sus
    // resultados. COUNT, INSERT concurrente y SELECT se ejecutan realmente en MySQL.
    public sealed class PausaListadoInterceptor : BaseCommandInterceptor
    {
        public override bool ExecuteReader(string sql, CommandBehavior behavior, ref MySqlDataReader returnValue)
        {
            if (sql.Contains("ORDER BY fechaVenta DESC", StringComparison.Ordinal) &&
                PausasListado.TryGetValue(ActiveConnection.Database, out var pausa))
            {
                pausa.AntesDePagina.TrySetResult();
                if (!pausa.Continuar.Task.Wait(TimeSpan.FromSeconds(10)))
                    throw new TimeoutException("No se liberó el SELECT de la página dentro del límite de prueba.");
            }
            return false;
        }
    }

    private static Venta Nueva(params NuevaLineaVenta[] lineas)
    {
        var resultado = Venta.Crear(4, "1234567", "Cliente ' ñ", lineas, new DescuentoEstandar(), Usuario, Fecha);
        Assert.True(resultado.IsOk, resultado.Error);
        return resultado.Value;
    }

    private static Venta Snapshot(string comprobante, decimal subtotal, decimal descuento, IReadOnlyList<DetalleVenta> lineas) =>
        Venta.Reconstruir(0, comprobante, 4, "1234567", "Cliente ' ñ", Fecha.AddDays(-1), subtotal, descuento,
            EstadoVenta.Pendiente, null, null, null, Usuario, Fecha, null, null, lineas);

    private static void VerificarReconstruida(Venta original, Venta recuperada, int id)
    {
        Assert.Equal(id, recuperada.Id);
        Assert.Equal(original.NroComprobante, recuperada.NroComprobante);
        Assert.Equal(original.IdCliente, recuperada.IdCliente);
        Assert.Equal(original.NitCiCliente, recuperada.NitCiCliente);
        Assert.Equal(original.RazonSocialCliente, recuperada.RazonSocialCliente);
        Assert.Equal(original.Fecha, recuperada.Fecha);
        Assert.Equal(DateTimeKind.Utc, recuperada.Fecha.Kind);
        Assert.Equal(original.Subtotal, recuperada.Subtotal);
        Assert.Equal(original.Descuento, recuperada.Descuento);
        Assert.Equal(original.Total, recuperada.Total);
        Assert.Equal(original.UsuarioCreacion, recuperada.UsuarioCreacion);
        Assert.Equal(original.FechaCreacion, recuperada.FechaCreacion);
        Assert.Equal(DateTimeKind.Utc, recuperada.FechaCreacion.Kind);
        Assert.Equal(original.Lineas.Select(l => (l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Subtotal)),
            recuperada.Lineas.Select(l => (l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Subtotal)));
    }

    private static async Task VerificarAlmacenadoAsync(BaseDatosVentasPrueba bd, int id, Venta venta)
    {
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using (var consulta = new MySqlCommand("SELECT * FROM Venta WHERE id = @id", conexion))
        {
            consulta.Parameters.AddWithValue("@id", id);
            await using var lector = await consulta.ExecuteReaderAsync(bd.Ct);
            Assert.True(await lector.ReadAsync(bd.Ct));
            Assert.Equal(venta.NroComprobante, lector.GetString("nroComprobante"));
            Assert.Equal(venta.IdCliente, lector.GetInt32("idCliente"));
            Assert.Equal(venta.NitCiCliente, lector.GetString("nitCiCliente"));
            Assert.Equal(venta.RazonSocialCliente, lector.GetString("razonSocialCliente"));
            Assert.Equal(venta.Fecha, lector.GetDateTime("fechaVenta"));
            Assert.Equal(venta.Subtotal, lector.GetDecimal("subtotal"));
            Assert.Equal(venta.Descuento, lector.GetDecimal("descuento"));
            Assert.Equal(venta.Total, lector.GetDecimal("montoTotal"));
            Assert.Equal("PENDIENTE", lector.GetString("estado"));
            Assert.Equal(venta.UsuarioCreacion, lector.GetString("usuarioCreacion"));
            Assert.Equal(venta.FechaCreacion, lector.GetDateTime("fechaCreacion"));
            foreach (var campo in new[] { "motivoAnulacion", "usuarioAnulacion", "fechaAnulacion", "usuarioModificacion", "fechaModificacion" })
                Assert.True(lector.IsDBNull(lector.GetOrdinal(campo)));
            Assert.False(await lector.ReadAsync(bd.Ct));
        }
        await using var detalles = new MySqlCommand("SELECT * FROM DetalleVenta WHERE idVenta = @id ORDER BY id", conexion);
        detalles.Parameters.AddWithValue("@id", id);
        await using var filas = await detalles.ExecuteReaderAsync(bd.Ct);
        foreach (var linea in venta.Lineas)
        {
            Assert.True(await filas.ReadAsync(bd.Ct));
            Assert.True(filas.GetInt32("id") > 0);
            Assert.Equal(id, filas.GetInt32("idVenta"));
            Assert.Equal(linea.ProductoId, filas.GetInt32("idProducto"));
            Assert.Equal(linea.Descripcion, filas.GetString("descripcion"));
            Assert.Equal(linea.Cantidad, filas.GetInt32("cantidad"));
            Assert.Equal(linea.PrecioUnitario, filas.GetDecimal("precioUnitario"));
            Assert.Equal(linea.Subtotal, filas.GetDecimal("subtotal"));
            Assert.Equal(venta.UsuarioCreacion, filas.GetString("usuarioCreacion"));
            Assert.Equal(venta.FechaCreacion, filas.GetDateTime("fechaCreacion"));
        }
        Assert.False(await filas.ReadAsync(bd.Ct));
    }

    private static async Task EjecutarAsync(BaseDatosVentasPrueba bd, string sql, params MySqlParameter[] parametros)
    {
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var comando = new MySqlCommand(sql, conexion);
        comando.Parameters.AddRange(parametros);
        await comando.ExecuteNonQueryAsync(bd.Ct);
    }

    private static async Task<long> ContarAsync(BaseDatosVentasPrueba bd, string tabla)
    {
        // Los identificadores SQL son constantes internas de estas pruebas, nunca datos externos.
        var sql = tabla switch
        {
            "Venta" => "SELECT COUNT(*) FROM Venta",
            "DetalleVenta" => "SELECT COUNT(*) FROM DetalleVenta",
            _ => throw new ArgumentOutOfRangeException(nameof(tabla))
        };
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var comando = new MySqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(bd.Ct));
    }
}
