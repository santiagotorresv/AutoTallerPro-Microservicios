using System.Net;

namespace AutoTallerPro.Frontend.Pages.Reportes.Servicios;

public sealed class IndexModel(ClienteReportes cliente) : ReportePageModel
{
    public ReporteR3? Reporte { get; private set; }
    protected override string NombreExportacion => "resumen-servicios";

    private protected override Task<RespuestaReporte<byte[]>> ExportarAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        string formato, CancellationToken ct)
        => cliente.ExportarServiciosAsync(desde, hastaExclusiva, formato, ct);

    protected override async Task<HttpStatusCode> ConsultarAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        CancellationToken cancelacion)
    {
        var respuesta = await cliente.ConsultarServiciosAsync(desde, hastaExclusiva, cancelacion);
        if (respuesta.Datos is { } reporte && (reporte.Categorias is null || reporte.Categorias.Any(categoria => categoria is null)))
            return HttpStatusCode.BadGateway;

        Reporte = respuesta.Datos;
        return respuesta.Estado;
    }
}
