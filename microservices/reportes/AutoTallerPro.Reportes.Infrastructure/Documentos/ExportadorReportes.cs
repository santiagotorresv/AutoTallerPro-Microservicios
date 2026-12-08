using System.Globalization;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.Reportes.Application.Puertos;
using QuestPDF.Infrastructure;

namespace AutoTallerPro.Reportes.Infrastructure.Documentos;

public sealed class ExportadorReportes(TimeProvider reloj) : IExportadorReportes
{
    static ExportadorReportes() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Ordenes(IReadOnlyList<FilaReporteR2> filas, string criterio, bool descendente, DatosExportacion datos)
    {
        var tabla = new DocumentoReporte("Reporte de órdenes de trabajo", "Órdenes",
            $"{Periodo(datos.Filtro)} · Orden por {(criterio == "total" ? "total" : "fecha")} {(descendente ? "descendente" : "ascendente")}",
            datos.GeneradoPor, FechaBolivia(reloj.GetUtcNow()),
            [new("Orden (ID)", 28), new("Fecha", 18), new("Cliente", 28), new("Placa", 18),
                new("Servicios y categorías", 45), new("Total", 16, Numerica: true), new("Estado", 17)],
            filas.Select(fila => new object[]
            {
                fila.OrdenId, FechaBolivia(fila.Fecha).Date, fila.ClienteNombre ?? fila.ClienteId.ToString(), fila.Placa ?? fila.VehiculoId.ToString(),
                string.Join("\n", fila.Servicios.Select(x => $"{x.Nombre} ({x.Categoria})")),
                fila.Total, fila.Estado.ToString()
            }).ToArray(),
            [("Órdenes encontradas", filas.Count)], "No se encontraron órdenes en el período seleccionado.", Horizontal: true);
        return Generar(tabla, datos.Formato);
    }

    public byte[] Servicios(ReporteR3 reporte, DatosExportacion datos)
    {
        var tabla = new DocumentoReporte("Reporte sumarizado de servicios", "Servicios", Periodo(datos.Filtro),
            datos.GeneradoPor, FechaBolivia(reloj.GetUtcNow()),
            [new("Categoría", 35), new("Cantidad", 20, Numerica: true), new("Importe", 24, Numerica: true)],
            reporte.Categorias.Select(x => new object[] { x.Categoria, x.Cantidad, x.Importe }).ToArray(),
            [("Órdenes confirmadas", reporte.OrdenesConfirmadas), ("Total sin impuestos", reporte.TotalSinImpuestos)],
            "No se encontraron servicios en órdenes confirmadas para el período seleccionado.", Grafico: reporte.Categorias);
        return Generar(tabla, datos.Formato);
    }

    private static byte[] Generar(DocumentoReporte tabla, FormatoReporte formato) => formato switch
    {
        FormatoReporte.Pdf => ReportePdf.Generar(tabla),
        FormatoReporte.Xlsx => XlsxBuilder.Generar(tabla),
        _ => throw new ArgumentOutOfRangeException(nameof(formato))
    };

    private static string Periodo(FiltroReporte filtro)
    {
        var desde = FechaBolivia(filtro.Desde);
        var hasta = FechaBolivia(filtro.HastaExclusiva);
        return desde.TimeOfDay == TimeSpan.Zero && hasta.TimeOfDay == TimeSpan.Zero
            ? $"Período: {desde:dd/MM/yyyy} al {hasta.AddDays(-1):dd/MM/yyyy}"
            : $"Período: {desde:dd/MM/yyyy HH:mm:ss} al {hasta:dd/MM/yyyy HH:mm:ss} (fin exclusivo)";
    }

    private static DateTimeOffset FechaBolivia(DateTimeOffset fecha) => fecha.ToOffset(TimeSpan.FromHours(-4));
}

internal sealed record ColumnaReporte(string Titulo, int Ancho, bool Numerica = false);

internal sealed record DocumentoReporte(string Titulo, string Hoja, string Filtros, string Usuario,
    DateTimeOffset GeneradoEn, IReadOnlyList<ColumnaReporte> Columnas, IReadOnlyList<object[]> Filas,
    IReadOnlyList<(string Etiqueta, object Valor)> Resumen, string MensajeVacio, bool Horizontal = false,
    IReadOnlyList<CategoriaResumen>? Grafico = null);

internal static class PresentacionExportacion
{
    internal const string Principal = "#7c3aed";
    internal const string Marca = "#241435";
    internal const string Fondo = "#f5f0ff";
    internal const string Secundario = "#6b6378";
    internal const string Borde = "#e5dfee";
    internal const string MonedaExcel = "\"Bs\" #,##0.00";
    internal static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");
    internal static readonly byte[] Logo = CargarLogo();

    internal static string Texto(object valor) => valor switch
    {
        decimal importe => $"Bs {importe.ToString("N2", Cultura)}",
        DateTime fecha => fecha.ToString("dd/MM/yyyy", Cultura),
        long cantidad => cantidad.ToString("N0", Cultura),
        int cantidad => cantidad.ToString("N0", Cultura),
        _ => valor.ToString() ?? string.Empty
    };

    private static byte[] CargarLogo()
    {
        using var recurso = typeof(PresentacionExportacion).Assembly.GetManifestResourceStream("LogoExportaciones")
            ?? throw new InvalidOperationException("Falta el logo de las exportaciones.");
        using var memoria = new MemoryStream();
        recurso.CopyTo(memoria);
        return memoria.ToArray();
    }
}
