using System.Globalization;
using SkiaSharp;

namespace PuntoMarket.Reportes.Infrastructure.Reportes;

internal sealed record Dato(string Etiqueta, decimal Valor);

// Gráficos como imagen PNG, dibujados en el servidor con la fuente incluida en el proyecto
// para que no dependan de las fuentes del sistema (la imagen Docker no trae ninguna).
internal static class GraficosDeReporte
{
    private const float Escala = 3;
    private static readonly SKTypeface Regular = Fuente("Fuentes.Lato-Regular.ttf");
    private static readonly SKTypeface Negrita = Fuente("Fuentes.Lato-Bold.ttf");
    private static readonly SKColor Ambar = SKColor.Parse("#F59E0B");
    private static readonly SKColor Oscuro = SKColor.Parse("#1E293B");
    private static readonly SKColor Gris = SKColor.Parse("#64748B");
    private static readonly SKColor Guia = SKColor.Parse("#E2E8F0");

    private static readonly string[] Paleta =
        ["#F59E0B", "#1E293B", "#10B981", "#EF4444", "#3B82F6", "#8B5CF6", "#14B8A6", "#64748B", "#EC4899", "#84CC16"];

    public static byte[] Columnas(IReadOnlyList<Dato> datos, int ancho, int alto) => Ejes(datos, ancho, alto, (lienzo, puntos, pie, paso) =>
    {
        using var relleno = Relleno(Ambar);
        var grosor = Math.Min(paso * 0.7f, 34);
        foreach (var punto in puntos)
            lienzo.DrawRect(new SKRect(punto.X - grosor / 2, punto.Y, punto.X + grosor / 2, pie), relleno);
    });

    public static byte[] Tendencia(IReadOnlyList<Dato> datos, int ancho, int alto) => Ejes(datos, ancho, alto, (lienzo, puntos, _, _) =>
    {
        using var trazo = new SKPaint { Color = Oscuro, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
        using var marca = Relleno(Ambar);
        for (var i = 1; i < puntos.Count; i++)
            lienzo.DrawLine(puntos[i - 1], puntos[i], trazo);
        foreach (var punto in puntos)
            lienzo.DrawCircle(punto, 3.5f, marca);
    });

    public static byte[] BarrasHorizontales(IReadOnlyList<Dato> datos, int ancho, int alto) => Dibujar(ancho, alto, lienzo =>
    {
        const float margenEtiquetas = 130, margenValores = 80;
        using var texto = new SKFont(Regular, 10);
        using var tinta = Relleno(Oscuro);
        using var relleno = Relleno(Ambar);
        var maximo = Math.Max(datos.Max(d => d.Valor), 1);
        var paso = Math.Min((alto - 8f) / datos.Count, 30);

        for (var i = 0; i < datos.Count; i++)
        {
            var centro = 4 + paso * i + paso / 2;
            var largo = (float)(datos[i].Valor / maximo) * (ancho - margenEtiquetas - margenValores);
            lienzo.DrawText(Recortar(datos[i].Etiqueta, 24), margenEtiquetas - 6, centro + 3.5f, SKTextAlign.Right, texto, tinta);
            lienzo.DrawRect(new SKRect(margenEtiquetas, centro - paso * 0.32f, margenEtiquetas + largo, centro + paso * 0.32f), relleno);
            lienzo.DrawText($"Bs. {Numero(datos[i].Valor)}", margenEtiquetas + largo + 5, centro + 3.5f, SKTextAlign.Left, texto, tinta);
        }
    });

    public static byte[] Dona(IReadOnlyList<Dato> datos, int ancho, int alto) => Dibujar(ancho, alto, lienzo =>
    {
        var total = datos.Sum(d => d.Valor);
        var diametro = Math.Min(alto - 12f, ancho * 0.42f);
        var circulo = new SKRect(6, (alto - diametro) / 2, 6 + diametro, (alto + diametro) / 2);
        var grosor = diametro * 0.22f;
        circulo.Inflate(-grosor / 2, -grosor / 2);

        using var texto = new SKFont(Regular, 10);
        using var tinta = Relleno(Oscuro);
        var angulo = -90f;
        var fila = Math.Min((alto - 8f) / Math.Max(datos.Count, 1), 18);
        var arriba = (alto - fila * datos.Count) / 2;
        for (var i = 0; i < datos.Count; i++)
        {
            var color = SKColor.Parse(Paleta[i % Paleta.Length]);
            var parte = total == 0 ? 0 : (float)(datos[i].Valor / total);
            using var trazo = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = grosor };
            if (parte >= 0.999f) lienzo.DrawOval(circulo, trazo);
            else lienzo.DrawArc(circulo, angulo, parte * 360, false, trazo);
            angulo += parte * 360;

            var y = arriba + fila * i + fila / 2;
            using var muestra = Relleno(color);
            lienzo.DrawRect(new SKRect(diametro + 22, y - 5, diametro + 31, y + 4), muestra);
            var porcentaje = (parte * 100).ToString("0.0", CultureInfo.GetCultureInfo("es-BO"));
            lienzo.DrawText($"{Recortar(datos[i].Etiqueta, 24)} ({porcentaje} %)", diametro + 37, y + 3.5f, SKTextAlign.Left, texto, tinta);
        }
    });

    private static byte[] Ejes(IReadOnlyList<Dato> datos, int ancho, int alto,
        Action<SKCanvas, IReadOnlyList<SKPoint>, float, float> series) => Dibujar(ancho, alto, lienzo =>
    {
        const float izquierda = 48, derecha = 10, arriba = 10, abajo = 22;
        using var texto = new SKFont(Regular, 9);
        using var fuerte = new SKFont(Negrita, 9);
        using var gris = Relleno(Gris);
        using var guia = new SKPaint { Color = Guia, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
        var maximo = Redondear(datos.Max(d => d.Valor));
        var pie = alto - abajo;

        for (var i = 0; i <= 4; i++)
        {
            var y = pie - (pie - arriba) * i / 4;
            lienzo.DrawLine(izquierda, y, ancho - derecha, y, guia);
            var valor = (maximo * i / 4).ToString("N0", CultureInfo.GetCultureInfo("es-BO"));
            lienzo.DrawText(valor, izquierda - 6, y + 3, SKTextAlign.Right, fuerte, gris);
        }

        var paso = (ancho - izquierda - derecha) / datos.Count;
        var puntos = datos
            .Select((d, i) => new SKPoint(izquierda + paso * i + paso / 2, pie - (float)(d.Valor / maximo) * (pie - arriba)))
            .ToList();
        series(lienzo, puntos, pie, paso);

        var salto = Math.Max(1, (int)Math.Ceiling(34 / paso));
        for (var i = 0; i < datos.Count; i += salto)
            lienzo.DrawText(datos[i].Etiqueta, puntos[i].X, alto - 7, SKTextAlign.Center, texto, gris);
    });

    private static byte[] Dibujar(int ancho, int alto, Action<SKCanvas> contenido)
    {
        using var superficie = SKSurface.Create(new SKImageInfo((int)(ancho * Escala), (int)(alto * Escala)));
        superficie.Canvas.Clear(SKColors.White);
        superficie.Canvas.Scale(Escala);
        contenido(superficie.Canvas);
        using var imagen = superficie.Snapshot();
        using var datos = imagen.Encode(SKEncodedImageFormat.Png, 100);
        return datos.ToArray();
    }

    private static decimal Redondear(decimal maximo)
    {
        if (maximo <= 0) return 4;
        var magnitud = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)maximo)));
        return Math.Ceiling(maximo / (magnitud / 2)) * (magnitud / 2);
    }

    private static string Recortar(string texto, int largo) => texto.Length <= largo ? texto : texto[..(largo - 1)] + "…";

    private static string Numero(decimal valor) => valor.ToString("N2", CultureInfo.GetCultureInfo("es-BO"));

    private static SKPaint Relleno(SKColor color) => new() { Color = color, IsAntialias = true };

    private static SKTypeface Fuente(string recurso)
    {
        using var flujo = typeof(GraficosDeReporte).Assembly.GetManifestResourceStream(recurso)
            ?? throw new InvalidOperationException($"Falta el recurso {recurso}.");
        return SKTypeface.FromStream(flujo)
            ?? throw new InvalidOperationException($"No se pudo cargar la fuente {recurso}.");
    }
}
