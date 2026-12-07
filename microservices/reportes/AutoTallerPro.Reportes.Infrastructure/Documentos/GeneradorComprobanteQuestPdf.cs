using System.Globalization;
using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Domain;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AutoTallerPro.Reportes.Infrastructure.Documentos;

public sealed class GeneradorComprobanteQuestPdf(TimeProvider reloj) : IGeneradorComprobante
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");
    private static readonly TimeSpan Bolivia = TimeSpan.FromHours(-4);

    static GeneradorComprobanteQuestPdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] Generar(DatosComprobante datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (!datos.EsValido)
            throw new ArgumentException("Los datos del comprobante no son válidos.", nameof(datos));

        var generadoEn = reloj.GetUtcNow();

        return Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(1.8f, Unit.Centimetre);
                pagina.DefaultTextStyle(x => x.FontSize(9).FontColor(Colors.Grey.Darken4));

                pagina.Header().Column(columna =>
                {
                    columna.Item().Row(fila =>
                    {
                        fila.ConstantItem(36).Height(36).Svg("""
                            <svg xmlns="http://www.w3.org/2000/svg" width="48" height="48" viewBox="0 0 48 48">
                              <rect width="48" height="48" rx="10" fill="#7c3aed"/>
                              <g transform="translate(9 9) scale(1.25)" fill="none" stroke="white" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                                <path d="M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.8-3.8a6 6 0 0 1-7.9 7.9l-7.1 7.1a2.1 2.1 0 0 1-3-3l7.1-7.1a6 6 0 0 1 7.9-7.9z"/>
                              </g>
                            </svg>
                            """);
                        fila.ConstantItem(10);
                        fila.RelativeItem().Column(marca =>
                        {
                            marca.Item().Text("AUTOTALLER").FontSize(22).Bold().FontColor(Colors.Purple.Medium);
                            marca.Item().Text("PRO").FontSize(11).Bold().FontColor(Colors.Purple.Lighten1);
                            marca.Item().PaddingTop(2).Text("Comprobante de Orden de Trabajo").FontSize(11).SemiBold();
                        });
                        fila.ConstantItem(190).AlignRight().Column(meta =>
                        {
                            meta.Item().Text($"Orden: {datos.OrdenId:D}").FontSize(8).FontColor(Colors.Grey.Darken2);
                            meta.Item().Text($"Generado: {Fecha(generadoEn)}").FontSize(8).FontColor(Colors.Grey.Darken2);
                            meta.Item().Text($"Por: {Actor(datos.ActorConfirmacion)}").FontSize(8).FontColor(Colors.Grey.Darken2);
                        });
                    });
                    columna.Item().PaddingTop(10).LineHorizontal(1).LineColor(Colors.Purple.Medium);
                });

                pagina.Content().PaddingVertical(12).Column(columna =>
                {
                    columna.Item().Text("Datos generales").FontSize(12).Bold().FontColor(Colors.Purple.Medium);
                    columna.Item().PaddingTop(4).Table(tabla =>
                    {
                        tabla.ColumnsDefinition(columnas =>
                        {
                            columnas.RelativeColumn();
                            columnas.RelativeColumn();
                        });
                        tabla.Cell().Padding(3).Text("Cliente").FontSize(8).FontColor(Colors.Grey.Darken2);
                        tabla.Cell().Padding(3).Text("Vehículo / placa").FontSize(8).FontColor(Colors.Grey.Darken2);
                        tabla.Cell().Padding(3).Text(datos.ClienteNombre ?? "No informado").SemiBold();
                        tabla.Cell().Padding(3).Text(datos.Placa ?? "No informado").SemiBold();
                        tabla.Cell().Padding(3).Text("Mecánico").FontSize(8).FontColor(Colors.Grey.Darken2);
                        tabla.Cell().Padding(3).Text("Fecha de la orden").FontSize(8).FontColor(Colors.Grey.Darken2);
                        tabla.Cell().Padding(3).Text(datos.MecanicoNombre ?? "No asignado").SemiBold();
                        tabla.Cell().Padding(3).Text(Fecha(datos.FechaCreacion)).SemiBold();
                    });

                    columna.Item().PaddingTop(14).Text("Detalle de servicios").FontSize(12).Bold()
                        .FontColor(Colors.Purple.Medium);
                    columna.Item().PaddingTop(4).Table(tabla =>
                    {
                        tabla.ColumnsDefinition(columnas =>
                        {
                            columnas.RelativeColumn(4);
                            columnas.RelativeColumn(2);
                            columnas.ConstantColumn(34);
                            columnas.ConstantColumn(64);
                            columnas.ConstantColumn(70);
                        });
                        tabla.Header(encabezado =>
                        {
                            encabezado.Cell().Background(Colors.Purple.Lighten4).Padding(4).Text("Servicio").Bold();
                            encabezado.Cell().Background(Colors.Purple.Lighten4).Padding(4).Text("Categoría").Bold();
                            encabezado.Cell().Background(Colors.Purple.Lighten4).Padding(4).AlignRight().Text("Cant.").Bold();
                            encabezado.Cell().Background(Colors.Purple.Lighten4).Padding(4).AlignRight().Text("P. unit.").Bold();
                            encabezado.Cell().Background(Colors.Purple.Lighten4).Padding(4).AlignRight().Text("Importe").Bold();
                        });
                        foreach (var linea in datos.Lineas)
                        {
                            tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4)
                                .Text(linea.Nombre);
                            tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4)
                                .Text(linea.Categoria ?? "Sin categoría");
                            tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight()
                                .Text(linea.Cantidad.ToString(CultureInfo.InvariantCulture));
                            tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight()
                                .Text(Moneda(linea.PrecioUnitario));
                            tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight()
                                .Text(Moneda(linea.Importe));
                        }
                    });

                    columna.Item().PaddingTop(12).AlignRight().Width(230).Column(sumario =>
                    {
                        sumario.Item().Row(fila =>
                        {
                            fila.RelativeItem().Text("Subtotal").FontColor(Colors.Grey.Darken2);
                            fila.ConstantItem(100).AlignRight().Text(Moneda(datos.Subtotal));
                        });
                        sumario.Item().Row(fila =>
                        {
                            fila.RelativeItem().Text("Impuesto").FontColor(Colors.Grey.Darken2);
                            fila.ConstantItem(100).AlignRight().Text(Moneda(datos.Impuesto));
                        });
                        sumario.Item().PaddingVertical(4).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                        sumario.Item().Row(fila =>
                        {
                            fila.RelativeItem().Text("Total").Bold().FontSize(11);
                            fila.ConstantItem(100).AlignRight().Text(Moneda(datos.Total)).Bold().FontSize(11);
                        });
                    });
                });

                pagina.Footer().Row(fila =>
                {
                    fila.RelativeItem().Text($"Correlación: {datos.CorrelacionId:D}").FontSize(7)
                        .FontColor(Colors.Grey.Darken1);
                    fila.ConstantItem(100).AlignRight()
                        .DefaultTextStyle(y => y.FontSize(7).FontColor(Colors.Grey.Darken1))
                        .Text(x =>
                        {
                            x.Span("Página ");
                            x.CurrentPageNumber();
                            x.Span(" de ");
                            x.TotalPages();
                        });
                });
            });
        }).GeneratePdf();
    }

    private static string Fecha(DateTimeOffset fecha) =>
        fecha.ToOffset(Bolivia).ToString("dd/MM/yyyy HH:mm", Cultura);

    private static string Moneda(decimal valor) => $"Bs {valor.ToString("N2", Cultura)}";

    private static string Actor(ActorReporte actor) =>
        string.IsNullOrWhiteSpace(actor.Nombre) ? actor.Sujeto : actor.Nombre!;
}
