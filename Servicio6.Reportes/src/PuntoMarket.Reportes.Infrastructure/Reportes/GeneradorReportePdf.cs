using System.Globalization;
using PuntoMarket.Reportes.Application.Filtros;
using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Application.Pdf;
using PuntoMarket.Reportes.Application.VentasPorCategoria;
using PuntoMarket.Reportes.Domain;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PuntoMarket.Reportes.Infrastructure.Reportes;

public sealed class GeneradorReportePdf : IGeneradorReportePdf
{
    private const string Oscuro = "#1E293B";
    private const string Ambar = "#F59E0B";
    private const string Naranja = "#C2410C";
    private const string Suave = "#F8FAFC";
    private const string Borde = "#E2E8F0";
    private const string Gris = "#64748B";
    private const string Blanco = "#FFFFFF";
    private static readonly CultureInfo Bolivia = CultureInfo.GetCultureInfo("es-BO");
    private static readonly byte[] Logo = LeerLogo();

    static GeneradorReportePdf() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] ListaVentas(ReporteListaVentas reporte, FirmaDeReporte firma)
    {
        var filtros = new List<(string, string)>
        {
            ("Período", reporte.Periodo.Texto),
            ("Estado", reporte.Estado),
            ("Cliente", reporte.Cliente),
            ("Orden", $"{NombreDeColumna(reporte.OrdenarPor)} ({(reporte.Descendente ? "descendente" : "ascendente")})"),
            ("Límite", $"{ListaVentasService.LimiteDeVentas} ventas más recientes")
        };

        return Documento(PageSizes.A4.Landscape(), "Lista de ventas", reporte.Periodo.Texto, firma, contenido =>
        {
            contenido.Item().Element(c => Filtros(c, filtros));
            if (reporte.Aviso is { } aviso) contenido.Item().Text(aviso).FontColor(Naranja);
            if (reporte.Limitado) contenido.Item().Text(ListaVentasService.MensajeLimite).FontColor(Naranja);

            var totales = reporte.Totales;
            contenido.Item().Element(c => Tarjetas(c,
            [
                ("Ventas confirmadas", totales.Confirmadas.ToString("N0", Bolivia)),
                ("Monto total", Dinero(totales.MontoTotal)),
                ("Promedio por venta", Dinero(totales.Promedio)),
                ("Venta más alta", Dinero(totales.VentaMasAlta)),
                ("Ventas anuladas", totales.Anuladas.ToString("N0", Bolivia))
            ]));

            if (reporte.Ventas.Count == 0)
            {
                contenido.Item().PaddingVertical(24).AlignCenter().Text("No hay ventas con los filtros elegidos.").FontSize(12);
                return;
            }

            var confirmadas = reporte.Ventas.Where(v => EsEstado(v, "Confirmada")).ToList();
            if (confirmadas.Count > 0)
            {
                var porDia = confirmadas
                    .GroupBy(v => DateOnly.FromDateTime(HoraBolivia.DesdeUtc(v.Fecha)))
                    .OrderBy(g => g.Key)
                    .Select(g => new Dato(g.Key.ToString("dd/MM", CultureInfo.InvariantCulture), g.Sum(v => v.Total)))
                    .ToList();
                var porCliente = confirmadas
                    .GroupBy(v => v.RazonSocialCliente)
                    .Select(g => new Dato(g.Key, g.Sum(v => v.Total)))
                    .OrderByDescending(d => d.Valor)
                    .ToList();
                if (porCliente.Count > 7)
                    porCliente = [.. porCliente.Take(6), new Dato("Otros clientes", porCliente.Skip(6).Sum(d => d.Valor))];

                contenido.Item().ShowEntire().Row(fila =>
                {
                    fila.Spacing(10);
                    fila.RelativeItem().Element(c => Grafico(c, "Monto confirmado por día (Bs.)",
                        GraficosDeReporte.Columnas(porDia, 390, 170)));
                    fila.RelativeItem().Element(c => Grafico(c, "Participación por cliente",
                        GraficosDeReporte.Dona(porCliente, 390, 170)));
                });
            }

            contenido.Item().Text("Detalle de ventas").Bold().FontSize(11);
            contenido.Item().Table(tabla =>
            {
                tabla.ColumnsDefinition(columnas =>
                {
                    columnas.ConstantColumn(34);
                    columnas.RelativeColumn(2.3f);
                    columnas.RelativeColumn(1.6f);
                    columnas.RelativeColumn(1.2f);
                    columnas.RelativeColumn(2.6f);
                    columnas.RelativeColumn(1.4f);
                    columnas.RelativeColumn(1.1f);
                    columnas.RelativeColumn(1.3f);
                });
                Encabezados(tabla, ["N.°", "Comprobante", "Fecha y hora", "NIT/CI", "Cliente", "Usuario", "Estado", "Monto"], 7);

                for (var i = 0; i < reporte.Ventas.Count; i++)
                {
                    var venta = reporte.Ventas[i];
                    var anulada = EsEstado(venta, "Anulada");
                    string[] celdas =
                    [
                        venta.Id.ToString(CultureInfo.InvariantCulture),
                        venta.NroComprobante,
                        HoraBolivia.DesdeUtc(venta.Fecha).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                        venta.NitCiCliente ?? "—",
                        venta.RazonSocialCliente,
                        venta.Usuario,
                        venta.Estado,
                        Dinero(venta.Total)
                    ];
                    for (var columna = 0; columna < celdas.Length; columna++)
                    {
                        var celda = Celda(tabla.Cell(), i);
                        if (columna == celdas.Length - 1) celda = celda.AlignRight();
                        var texto = celda.Text(celdas[columna]);
                        if (anulada) texto.Strikethrough().FontColor(Naranja);
                    }
                }

                CeldaDeTotales(tabla.Cell().ColumnSpan(7)).Text(
                    $"Total de ventas confirmadas: {totales.Confirmadas}  ·  Anuladas: {totales.Anuladas}  ·  Ventas listadas: {reporte.Ventas.Count}");
                CeldaDeTotales(tabla.Cell()).AlignRight().Text(Dinero(totales.MontoTotal));
            });
        });
    }

    public byte[] VentasPorCategoria(VentasPorCategoriaDto reporte, FirmaDeReporte firma)
    {
        var periodo = new Periodo(reporte.Desde, reporte.Hasta).Texto;
        var filtros = new List<(string, string)>
        {
            ("Período", periodo),
            ("Categoría", reporte.Categoria),
            ("Primeras N categorías", reporte.Primeras?.ToString(CultureInfo.InvariantCulture) ?? "Sin límite")
        };

        return Documento(PageSizes.A4, "Ventas por categoría", periodo, firma, contenido =>
        {
            contenido.Item().Element(c => Filtros(c, filtros));
            contenido.Item().Element(c => Tarjetas(c,
            [
                ("Monto total", Dinero(reporte.MontoTotal)),
                ("Unidades vendidas", reporte.Unidades.ToString("N0", Bolivia)),
                ("Categorías", reporte.Categorias.Count.ToString(Bolivia)),
                ("Categoría líder", reporte.CategoriaLider ?? "—")
            ]));
            contenido.Item().Text("Montos de las ventas confirmadas, antes del descuento por cliente. Datos de Ventas y Productos.")
                .FontSize(8).FontColor(Gris);

            if (reporte.Categorias.Count == 0)
            {
                contenido.Item().PaddingVertical(24).AlignCenter().Text("No hay ventas con los filtros elegidos.").FontSize(12);
                return;
            }

            var porCategoria = reporte.Categorias.Select(c => new Dato(c.Categoria, c.Monto)).ToList();
            List<Dato> enDona = porCategoria.Count > 9
                ? [.. porCategoria.Take(8), new Dato("Otras categorías", porCategoria.Skip(8).Sum(d => d.Valor))]
                : porCategoria;
            var altoDeBarras = Math.Clamp(porCategoria.Count * 22, 80, 190);
            contenido.Item().Element(c => Grafico(c, "Monto por categoría",
                GraficosDeReporte.BarrasHorizontales(porCategoria.Take(10).ToList(), 520, altoDeBarras)));
            contenido.Item().Element(c => Grafico(c, "Participación por categoría", GraficosDeReporte.Dona(enDona, 520, 150)));
            contenido.Item().Element(c => Grafico(c, "Tendencia semanal (la fecha es el lunes de cada semana)",
                GraficosDeReporte.Tendencia(reporte.Semanas
                    .Select(s => new Dato(s.Semana.ToString("dd/MM", CultureInfo.InvariantCulture), s.Monto)).ToList(), 520, 120)));

            contenido.Item().PageBreak();

            contenido.Item().Text("Los 5 productos más vendidos").Bold().FontSize(11);
            contenido.Item().Table(tabla =>
            {
                tabla.ColumnsDefinition(columnas =>
                {
                    columnas.RelativeColumn(3);
                    columnas.RelativeColumn(2);
                    columnas.RelativeColumn(1);
                    columnas.RelativeColumn(1.4f);
                });
                Encabezados(tabla, ["Producto", "Categoría", "Unidades", "Monto"], 2);
                for (var i = 0; i < reporte.TopProductos.Count; i++)
                {
                    var producto = reporte.TopProductos[i];
                    Celda(tabla.Cell(), i).Text(producto.Producto);
                    Celda(tabla.Cell(), i).Text(producto.Categoria);
                    Celda(tabla.Cell(), i).AlignRight().Text(producto.Unidades.ToString("N0", Bolivia));
                    Celda(tabla.Cell(), i).AlignRight().Text(Dinero(producto.Monto));
                }
            });

            contenido.Item().PaddingTop(8).Text("Detalle por categoría").Bold().FontSize(11);
            contenido.Item().Table(tabla =>
            {
                tabla.ColumnsDefinition(columnas =>
                {
                    columnas.RelativeColumn(3);
                    columnas.RelativeColumn(1);
                    columnas.RelativeColumn(1.4f);
                    columnas.RelativeColumn(1.1f);
                });
                Encabezados(tabla, ["Categoría", "Unidades", "Monto", "Participación"], 1);
                for (var i = 0; i < reporte.Categorias.Count; i++)
                {
                    var fila = reporte.Categorias[i];
                    Celda(tabla.Cell(), i).Text(fila.Categoria);
                    Celda(tabla.Cell(), i).AlignRight().Text(fila.Unidades.ToString("N0", Bolivia));
                    Celda(tabla.Cell(), i).AlignRight().Text(Dinero(fila.Monto));
                    Celda(tabla.Cell(), i).AlignRight().Text($"{fila.Porcentaje.ToString("0.0", Bolivia)} %");
                }

                CeldaDeTotales(tabla.Cell()).Text("Total");
                CeldaDeTotales(tabla.Cell()).AlignRight().Text(reporte.Unidades.ToString("N0", Bolivia));
                CeldaDeTotales(tabla.Cell()).AlignRight().Text(Dinero(reporte.MontoTotal));
                CeldaDeTotales(tabla.Cell()).AlignRight().Text("100 %");
            });
        });
    }

    private static byte[] Documento(PageSize tamano, string titulo, string periodo, FirmaDeReporte firma,
        Action<ColumnDescriptor> contenido) =>
        Document.Create(documento => documento.Page(pagina =>
        {
            pagina.Size(tamano);
            pagina.Margin(28);
            pagina.DefaultTextStyle(estilo => estilo.FontSize(9).FontColor(Oscuro));

            pagina.Header().Background(Oscuro).BorderBottom(3).BorderColor(Ambar).Padding(10).Row(fila =>
            {
                fila.ConstantItem(44).Height(44).Image(Logo).FitArea();
                fila.RelativeItem().PaddingLeft(12).AlignMiddle().Column(columna =>
                {
                    columna.Item().Text("PuntoMarket").FontSize(10).Bold().FontColor(Ambar);
                    columna.Item().Text(titulo).FontSize(19).Bold().FontColor(Blanco);
                });
                fila.RelativeItem().AlignRight().AlignMiddle().Text(periodo).FontSize(10).FontColor(Blanco);
            });

            pagina.Content().PaddingVertical(10).Column(columna =>
            {
                columna.Spacing(8);
                contenido(columna);
            });

            pagina.Footer().BorderTop(1).BorderColor(Ambar).PaddingTop(5).Row(fila =>
            {
                fila.RelativeItem().Text(
                    $"Reporte generado: {firma.Usuario} - {firma.GeneradoEn.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}")
                    .FontSize(8);
                fila.ConstantItem(120).AlignRight().Text(texto =>
                {
                    texto.DefaultTextStyle(estilo => estilo.FontSize(8));
                    texto.Span("Página ");
                    texto.CurrentPageNumber();
                    texto.Span(" de ");
                    texto.TotalPages();
                });
            });
        })).GeneratePdf();

    private static void Filtros(IContainer contenedor, IReadOnlyList<(string Nombre, string Valor)> filtros) =>
        contenedor.Background(Suave).Padding(7).Text(texto =>
        {
            texto.Span("Filtros aplicados:  ").Bold();
            for (var i = 0; i < filtros.Count; i++)
            {
                if (i > 0) texto.Span("   |   ").FontColor(Gris);
                texto.Span($"{filtros[i].Nombre}: ").FontColor(Gris);
                texto.Span(filtros[i].Valor);
            }
        });

    private static void Tarjetas(IContainer contenedor, IReadOnlyList<(string Etiqueta, string Valor)> tarjetas) =>
        contenedor.Row(fila =>
        {
            fila.Spacing(8);
            foreach (var (etiqueta, valor) in tarjetas)
                fila.RelativeItem().Background(Suave).BorderLeft(4).BorderColor(Ambar).Padding(7).Column(columna =>
                {
                    columna.Item().Text(etiqueta).FontSize(8).FontColor(Gris);
                    columna.Item().Text(valor).FontSize(13).Bold();
                });
        });

    private static void Grafico(IContainer contenedor, string titulo, byte[] imagen) =>
        contenedor.ShowEntire().Border(1).BorderColor(Borde).Padding(6).Column(columna =>
        {
            columna.Item().PaddingBottom(3).Text(titulo).Bold().FontSize(10);
            columna.Item().Image(imagen).FitWidth();
        });

    private static void Encabezados(TableDescriptor tabla, IReadOnlyList<string> titulos, int primeraNumerica) =>
        tabla.Header(encabezado =>
        {
            for (var i = 0; i < titulos.Count; i++)
            {
                IContainer celda = encabezado.Cell().Background(Oscuro).Padding(4);
                if (i >= primeraNumerica) celda = celda.AlignRight();
                celda.Text(titulos[i]).Bold().FontColor(Blanco);
            }
        });

    private static IContainer Celda(IContainer celda, int indice) =>
        celda.Background(indice % 2 == 0 ? Blanco : "#F1F5F9").PaddingVertical(3).PaddingHorizontal(4);

    private static IContainer CeldaDeTotales(IContainer celda) =>
        celda.Background("#FEF3C7").BorderTop(1).BorderColor(Oscuro).Padding(4).DefaultTextStyle(estilo => estilo.Bold());

    private static bool EsEstado(VentaListadoDto venta, string estado) =>
        string.Equals(venta.Estado, estado, StringComparison.OrdinalIgnoreCase);

    private static string NombreDeColumna(string columna) => columna switch
    {
        "numero" => "N.°",
        "comprobante" => "Comprobante",
        "nit" => "NIT/CI",
        "cliente" => "Cliente",
        "usuario" => "Usuario",
        "estado" => "Estado",
        "total" => "Monto",
        _ => "Fecha y hora"
    };

    private static string Dinero(decimal monto) => $"Bs. {monto.ToString("N2", Bolivia)}";

    private static byte[] LeerLogo()
    {
        using var flujo = typeof(GeneradorReportePdf).Assembly.GetManifestResourceStream("Assets.logo.jpg")
            ?? throw new InvalidOperationException("Falta el logo del reporte.");
        using var copia = new MemoryStream();
        flujo.CopyTo(copia);
        return copia.ToArray();
    }
}
