using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using static AutoTallerPro.Reportes.Infrastructure.Documentos.PresentacionExportacion;

namespace AutoTallerPro.Reportes.Infrastructure.Documentos;

internal static class ReportePdf
{
    internal static byte[] Generar(DocumentoReporte reporte) => Document.Create(documento =>
    {
        documento.Page(pagina =>
        {
            pagina.Size(reporte.Horizontal ? PageSizes.A4.Landscape() : PageSizes.A4);
            pagina.Margin(32);
            pagina.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(9).FontColor(Marca));
            pagina.Header().Column(columna =>
            {
                columna.Item().BorderBottom(2).BorderColor(Principal).PaddingBottom(10).Row(fila =>
                {
                    fila.ConstantItem(34).Height(34).Image(Logo);
                    fila.RelativeItem().PaddingLeft(10).Column(marca =>
                    {
                        marca.Item().Text("AutoTaller Pro").Bold().FontSize(19);
                        marca.Item().Text(reporte.Titulo).SemiBold().FontColor(Principal);
                    });
                    fila.AutoItem().AlignBottom().Text(reporte.GeneradoEn.ToString("dd/MM/yyyy HH:mm", Cultura))
                        .FontColor(Secundario);
                });
                columna.Item().PaddingTop(8).Text(reporte.Filtros);
            });
            pagina.Content().PaddingVertical(12).Column(columna =>
            {
                columna.Spacing(12);
                columna.Item().Background(Fondo).Padding(9).Row(fila =>
                {
                    foreach (var (etiqueta, valor) in reporte.Resumen)
                        fila.RelativeItem().Text($"{etiqueta}: {Texto(valor)}").SemiBold();
                });
                if (reporte.Grafico is { Count: > 0 } categorias)
                    columna.Item().Element(c => GraficoCategorias.Componer(c, categorias));
                columna.Item().Element(c => Tabla(c, reporte));
            });
            pagina.Footer().BorderTop(1).BorderColor(Borde).PaddingTop(5).Row(fila =>
            {
                fila.RelativeItem().Text($"Generado por: {reporte.Usuario} · Hora de Bolivia").FontSize(8).FontColor(Secundario);
                fila.AutoItem().Text(texto =>
                {
                    texto.Span("Página ");
                    texto.CurrentPageNumber();
                    texto.Span(" de ");
                    texto.TotalPages();
                });
            });
        });
    }).WithMetadata(new DocumentMetadata { Title = reporte.Titulo, Author = reporte.Usuario, Creator = "AutoTaller Pro" }).GeneratePdf();

    private static void Tabla(IContainer contenedor, DocumentoReporte reporte)
    {
        contenedor.Table(tabla =>
        {
            tabla.ColumnsDefinition(columnas =>
            {
                foreach (var columna in reporte.Columnas) columnas.RelativeColumn(columna.Ancho);
            });
            tabla.Header(cabecera =>
            {
                foreach (var columna in reporte.Columnas)
                {
                    var celda = cabecera.Cell().Background(Principal).Padding(7);
                    if (columna.Numerica) celda = celda.AlignRight();
                    celda.Text(columna.Titulo).SemiBold().FontColor(Colors.White);
                }
            });
            if (reporte.Filas.Count == 0)
            {
                tabla.Cell().ColumnSpan((uint)reporte.Columnas.Count).Padding(13).AlignCenter()
                    .Text(reporte.MensajeVacio).Italic().FontColor(Secundario);
                return;
            }

            foreach (var fila in reporte.Filas)
            foreach (var valor in fila)
            {
                var celda = tabla.Cell().BorderBottom(1).BorderColor(Borde).Padding(7);
                if (valor is decimal or long or int) celda = celda.AlignRight();
                celda.Text(Texto(valor)).FontSize(valor is DateTime ? 8 : 9);
            }
        });
    }
}
