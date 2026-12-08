using ClosedXML.Excel;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using static AutoTallerPro.Reportes.Infrastructure.Documentos.PresentacionExportacion;

namespace AutoTallerPro.Reportes.Infrastructure.Documentos;

internal static class XlsxBuilder
{
    internal static byte[] Generar(DocumentoReporte reporte)
    {
        using var libro = new XLWorkbook();
        var hoja = libro.Worksheets.Add(reporte.Hoja);
        var ultimaColumna = reporte.Columnas.Count;
        hoja.ShowGridLines = false;
        using var logo = new MemoryStream(Logo, writable: false);
        hoja.AddPicture(logo, "AutoTaller Pro").MoveTo(hoja.Cell(1, ultimaColumna), 4, 5).WithSize(28, 28);

        var titulo = Linea(hoja, 1, ultimaColumna, "AutoTaller Pro");
        titulo.Style.Fill.BackgroundColor = XLColor.FromHtml(Marca);
        titulo.Style.Font.FontColor = XLColor.White;
        titulo.Style.Font.FontSize = 18;
        titulo.Style.Font.Bold = true;
        hoja.Row(1).Height = 31;

        var subtitulo = Linea(hoja, 2, ultimaColumna, reporte.Titulo);
        subtitulo.Style.Font.Bold = true;
        subtitulo.Style.Font.FontColor = XLColor.FromHtml(Principal);
        Linea(hoja, 3, ultimaColumna, reporte.Filtros);
        Linea(hoja, 4, ultimaColumna, $"Generado por: {reporte.Usuario} · {reporte.GeneradoEn:dd/MM/yyyy HH:mm} (Bolivia)");

        var pos = 5;
        foreach (var (etiqueta, valor) in reporte.Resumen)
        {
            hoja.Range(pos, 1, pos, ultimaColumna - 1).Merge().FirstCell().Value = etiqueta;
            Valor(hoja.Cell(pos, ultimaColumna), valor);
            hoja.Range(pos, 1, pos, ultimaColumna).Style.Fill.BackgroundColor = XLColor.FromHtml(Fondo);
            pos++;
        }
        var filaEncabezado = pos++;
        for (var i = 0; i < ultimaColumna; i++)
        {
            var columna = reporte.Columnas[i];
            var celda = hoja.Cell(filaEncabezado, i + 1);
            celda.Value = columna.Titulo;
            if (columna.Numerica) celda.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            hoja.Column(i + 1).Width = columna.Ancho;
        }
        var encabezado = hoja.Range(filaEncabezado, 1, filaEncabezado, ultimaColumna);
        encabezado.Style.Fill.BackgroundColor = XLColor.FromHtml(Principal);
        encabezado.Style.Font.Bold = true;
        encabezado.Style.Font.FontColor = XLColor.White;
        hoja.SheetView.FreezeRows(filaEncabezado);

        foreach (var fila in reporte.Filas)
        {
            for (var i = 0; i < ultimaColumna; i++) Valor(hoja.Cell(pos, i + 1), fila[i]);
            var rango = hoja.Range(pos, 1, pos, ultimaColumna);
            rango.Style.Alignment.WrapText = true;
            rango.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            if (pos % 2 == 0) rango.Style.Fill.BackgroundColor = XLColor.FromHtml(Fondo);
            pos++;
        }
        if (reporte.Filas.Count == 0)
            Linea(hoja, pos++, ultimaColumna, reporte.MensajeVacio);

        if (reporte.Grafico is { Count: > 0 } categorias)
            InsertarGraficos(hoja, pos + 2, categorias);

        using var memoria = new MemoryStream();
        libro.SaveAs(memoria);
        return memoria.ToArray();
    }

    private static IXLRange Linea(IXLWorksheet hoja, int fila, int columnas, string texto)
    {
        var rango = hoja.Range(fila, 1, fila, columnas).Merge();
        rango.FirstCell().Value = texto;
        return rango;
    }

    private static void Valor(IXLCell celda, object valor)
    {
        switch (valor)
        {
            case DateTime fecha:
                celda.Value = fecha;
                celda.Style.DateFormat.Format = "dd/mm/yyyy";
                break;
            case decimal importe:
                celda.Value = (double)importe;
                celda.Style.NumberFormat.Format = MonedaExcel;
                break;
            case int cantidad:
                celda.Value = cantidad;
                break;
            case long cantidad:
                celda.Value = cantidad;
                break;
            default:
                celda.Value = Texto(valor);
                break;
        }
    }

    private static void InsertarGraficos(IXLWorksheet hoja, int fila, IReadOnlyList<CategoriaResumen> categorias)
    {
        var escala = Math.Max(0, categorias.Max(x => x.Importe));
        var numero = 1;
        foreach (var grupo in categorias.Chunk(30))
        {
            using var imagen = new MemoryStream(GraficoCategorias.Imagen(grupo, escala), writable: false);
            var alto = (int)Math.Ceiling((65 + grupo.Length * 21) * 1.25);
            hoja.AddPicture(imagen, $"Gráfico de categorías {numero++}")
                .MoveTo(hoja.Cell(fila, 1)).WithSize(650, alto);
            fila += (int)Math.Ceiling(alto / 20d) + 2;
        }
    }
}
