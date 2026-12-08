using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Reportes;
using PuntoMarket.Frontend.Ventas;

namespace PuntoMarket.Frontend.Pages.Ventas;

public class NuevaModel(
    IVentasApiClient ventasApi,
    IClientesApiClient clientesApi,
    IProductosApiClient productosApi,
    IReportesApiClient reportesApi) : PaginaCatalogo
{
    private static bool TieneCaracteresNoPermitidos(string? texto) =>
        (texto ?? string.Empty).Any(caracter =>
            char.IsControl(caracter) || char.IsSurrogate(caracter)
            || caracter is '<' or '>'
            || char.GetUnicodeCategory(caracter) is UnicodeCategory.EnclosingMark
                or UnicodeCategory.Format or UnicodeCategory.OtherSymbol or UnicodeCategory.ModifierSymbol);

    private static string NormalizarEspacios(string? texto) =>
        Regex.Replace((texto ?? string.Empty).Trim(), @"\s+", " ");

    private static string? ValidarBusqueda(string? texto, out string busqueda)
    {
        busqueda = string.Empty;
        if (string.IsNullOrWhiteSpace(texto))
            return "Ingrese un término de búsqueda.";
        if (TieneCaracteresNoPermitidos(texto))
            return "La búsqueda contiene caracteres no permitidos.";

        busqueda = NormalizarEspacios(texto);
        return busqueda.Length > 150 ? "La búsqueda admite hasta 150 caracteres." : null;
    }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnGetBuscarClientesAsync(string? q, CancellationToken ct)
    {
        var errorBusqueda = ValidarBusqueda(q, out var busqueda);
        if (errorBusqueda is not null)
            return new JsonResult(new { ok = false, mensaje = errorBusqueda }) { StatusCode = 400 };

        var consulta = new ConsultaClientesVm(
            Busqueda: busqueda,
            Estado: "Activos",
            OrdenarPor: "RazonSocial",
            Descendente: false,
            Pagina: 1,
            TamanoPagina: 10);

        var r = await clientesApi.ListarAsync(consulta, ct);
        if (!r.Ok || r.Data is null)
            return new JsonResult(new { ok = false, mensaje = r.Mensaje ?? "No se pudieron buscar los clientes." }) { StatusCode = r.Status is >= 400 and < 600 ? r.Status : 502 };

        var items = r.Data.Items.Select(c => new
        {
            id = c.Id,
            nitCi = c.NitCi,
            razonSocial = c.RazonSocial,
            esGenerico = c.EsGenerico
        });

        return new JsonResult(new { ok = true, items });
    }

    public async Task<IActionResult> OnGetBuscarProductosAsync(string? q, CancellationToken ct)
    {
        var errorBusqueda = ValidarBusqueda(q, out var busqueda);
        if (errorBusqueda is not null)
            return new JsonResult(new { ok = false, mensaje = errorBusqueda }) { StatusCode = 400 };

        var r = await productosApi.ListarAsync(
            busqueda: busqueda,
            estado: "Activos",
            ordenarPor: "Nombre",
            descendente: false,
            pagina: 1,
            tamano: 10,
            ct);

        if (!r.Ok || r.Data is null)
            return new JsonResult(new { ok = false, mensaje = r.Mensaje ?? "No se pudieron buscar los productos." }) { StatusCode = r.Status is >= 400 and < 600 ? r.Status : 502 };

        var items = r.Data.Items.Select(p => new
        {
            id = p.Id,
            codigo = p.Codigo,
            nombre = p.Nombre,
            precioVenta = p.PrecioVenta,
            stock = p.Stock
        });

        return new JsonResult(new { ok = true, items });
    }

    public async Task<IActionResult> OnPostCrearClienteAsync([FromBody] ClienteFormVm form, CancellationToken ct)
    {
        if (form is null)
            return new JsonResult(new { ok = false, mensaje = "Revise los datos del cliente." }) { StatusCode = 400 };

        var camposConCaracteresNoPermitidos = new Dictionary<string, bool>
        {
            [nameof(form.NitCi)] = TieneCaracteresNoPermitidos(form.NitCi),
            [nameof(form.RazonSocial)] = form.RazonSocialContieneCaracteresNoPermitidos,
            [nameof(form.Correo)] = TieneCaracteresNoPermitidos(form.Correo),
            [nameof(form.Telefono)] = TieneCaracteresNoPermitidos(form.Telefono)
        };

        form.NitCi = form.NitCi?.Trim();
        form.Correo = string.IsNullOrWhiteSpace(form.Correo) ? null : form.Correo.Trim();
        form.Telefono = string.IsNullOrWhiteSpace(form.Telefono) ? null : form.Telefono.Trim();

        var erroresValidacion = new List<ValidationResult>();
        var valido = Validator.TryValidateObject(form, new ValidationContext(form), erroresValidacion, validateAllProperties: true);
        foreach (var (campo, tieneCaracteresNoPermitidos) in camposConCaracteresNoPermitidos)
        {
            if (tieneCaracteresNoPermitidos
                && !erroresValidacion.Any(error => error.MemberNames.Contains(campo, StringComparer.OrdinalIgnoreCase)))
            {
                erroresValidacion.Add(new ValidationResult(
                    "El campo contiene caracteres de control, HTML o símbolos no permitidos.",
                    [campo]));
            }
        }

        if (!valido || erroresValidacion.Count > 0)
        {
            var erroresCampos = erroresValidacion
                .SelectMany(error => error.MemberNames
                    .Where(nombre => !string.IsNullOrEmpty(nombre))
                    .Select(nombre => new { Nombre = char.ToLowerInvariant(nombre[0]) + nombre[1..], Mensaje = error.ErrorMessage ?? "Revise este campo." }))
                .GroupBy(error => error.Nombre)
                .ToDictionary(grupo => grupo.Key, grupo => grupo.Select(error => error.Mensaje).Distinct().ToArray());

            return new JsonResult(new
            {
                ok = false,
                mensaje = "Revise los campos indicados.",
                erroresCampos
            }) { StatusCode = 400 };
        }

        var r = await clientesApi.CrearAsync(form, ct);
        if (!r.Ok || r.Data is null)
        {
            return new JsonResult(new
            {
                ok = false,
                mensaje = r.Mensaje ?? "No se pudo registrar el cliente.",
                erroresCampos = r.ErroresCampos
            })
            { StatusCode = r.Status is >= 400 and < 600 ? r.Status : 400 };
        }

        return new JsonResult(new
        {
            ok = true,
            cliente = new
            {
                id = r.Data.Id,
                nitCi = r.Data.NitCi,
                razonSocial = r.Data.RazonSocial,
                esGenerico = r.Data.EsGenerico
            }
        });
    }

    public async Task<IActionResult> OnPostRegistrarVentaAsync([FromBody] CrearVentaVm comando, CancellationToken ct)
    {
        if (comando is null || comando.IdCliente <= 0)
            return new JsonResult(new { ok = false, mensaje = "Seleccione un cliente antes de registrar la venta." }) { StatusCode = 400 };

        if (comando.Lineas is null || comando.Lineas.Count == 0)
            return new JsonResult(new { ok = false, mensaje = "Agregue al menos un producto a la venta." }) { StatusCode = 400 };

        var lineasLimpias = new List<LineaNuevaVentaVm>();
        foreach (var l in comando.Lineas)
        {
            if (l is null)
                return new JsonResult(new { ok = false, mensaje = "Revise los datos de cada producto en la venta." }) { StatusCode = 400 };

            var desc = NormalizarEspacios(l.Descripcion);
            if (l.ProductoId <= 0 || string.IsNullOrWhiteSpace(desc) || desc.Length > 150
                || TieneCaracteresNoPermitidos(l.Descripcion) || l.Cantidad <= 0 || l.PrecioUnitario < 0)
                return new JsonResult(new { ok = false, mensaje = "Revise la cantidad y los datos de cada producto en la venta." }) { StatusCode = 400 };

            lineasLimpias.Add(l with { Descripcion = desc });
        }

        var r = await ventasApi.CrearAsync(new CrearVentaVm(comando.IdCliente, lineasLimpias), ct);
        if (!r.Ok || r.Data is null)
        {
            return new JsonResult(new
            {
                ok = false,
                mensaje = r.Mensaje ?? "No se pudo registrar la venta.",
                erroresCampos = r.ErroresCampos
            })
            { StatusCode = r.Status is >= 400 and < 600 ? r.Status : 400 };
        }

        return new JsonResult(new
        {
            ok = true,
            ventaId = r.Data.VentaId,
            nroComprobante = r.Data.NroComprobante,
            estado = r.Data.Estado
        })
        { StatusCode = 202 };
    }

    // La regla del descuento vive en Ventas: la pantalla solo la consulta.
    public async Task<IActionResult> OnGetDescuentoAsync(decimal subtotal, CancellationToken ct)
    {
        var r = await ventasApi.DescuentoEstimadoAsync(subtotal, ct);
        if (!r.Ok || r.Data is null)
            return new JsonResult(new { ok = false, mensaje = r.Mensaje ?? "No se pudo calcular el descuento." }) { StatusCode = r.Status is >= 400 and < 600 ? r.Status : 502 };

        return new JsonResult(new { ok = true, descuento = r.Data });
    }

    public async Task<IActionResult> OnGetEstadoVentaAsync(int id, CancellationToken ct)
    {
        if (id <= 0)
            return new JsonResult(new { ok = false, mensaje = "El identificador de venta no es válido." }) { StatusCode = 400 };

        var r = await ventasApi.ObtenerAsync(id, ct);
        if (!r.Ok || r.Data is null)
            return new JsonResult(new { ok = false, mensaje = r.Mensaje ?? "No se pudo consultar el estado de la venta." }) { StatusCode = r.Status is >= 400 and < 600 ? r.Status : 502 };

        return new JsonResult(new
        {
            ok = true,
            venta = new
            {
                id = r.Data.Id,
                nroComprobante = r.Data.NroComprobante,
                estado = r.Data.Estado,
                subtotal = r.Data.Subtotal,
                descuento = r.Data.Descuento,
                total = r.Data.Total,
                motivoAnulacion = r.Data.MotivoAnulacion,
                urlComprobante = reportesApi.UrlComprobante(id)
            }
        });
    }
}