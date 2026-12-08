using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using static AutoTallerPro.Reportes.Infrastructure.Documentos.PresentacionExportacion;

namespace AutoTallerPro.Reportes.Infrastructure.Documentos;

internal static class GraficoCategorias
{
    internal const string Titulo = "Importe por categoría de servicio";

    internal static void Componer(IContainer contenedor, IReadOnlyList<CategoriaResumen> filas, decimal? maximo = null)
    {
        var escala = maximo ?? Math.Max(0, filas.Max(x => x.Importe));
        contenedor.Border(1).BorderColor(Borde).Padding(9).Column(columna =>
        {
            columna.Spacing(6);
            columna.Item().Text(Titulo).Bold().FontColor(Principal).FontSize(11);
            foreach (var fila in filas)
            {
                var proporcion = escala > 0 ? (float)Math.Clamp(fila.Importe / escala, 0, 1) : 0;
                columna.Item().ShowEntire().Row(barra =>
                {
                    barra.ConstantItem(150).AlignMiddle().Text(fila.Categoria).FontSize(8).ClampLines(1);
                    barra.RelativeItem().AlignMiddle().Row(tramos =>
                    {
                        if (proporcion > 0) tramos.RelativeItem(proporcion).Height(12).Background(Principal);
                        if (proporcion < 1) tramos.RelativeItem(1 - proporcion).Height(12).Background(Fondo);
                    });
                    barra.ConstantItem(88).AlignRight().AlignMiddle().Text(Texto(fila.Importe)).FontSize(8);
                });
            }
        });
    }

    internal static byte[] Imagen(IReadOnlyList<CategoriaResumen> filas, decimal maximo)
        => Document.Create(documento => documento.Page(pagina =>
        {
            pagina.Size(520, 65 + filas.Count * 21);
            pagina.Margin(8);
            pagina.DefaultTextStyle(x => x.FontFamily("Lato").FontColor(Marca));
            pagina.Content().Element(c => Componer(c, filas, maximo));
        })).GenerateImages(new ImageGenerationSettings { RasterDpi = 144 }).Single();
}
