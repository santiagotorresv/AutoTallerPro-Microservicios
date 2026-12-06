using System.Net;
using Microsoft.AspNetCore.Mvc;

namespace AutoTallerPro.Frontend.Pages.Reportes.Ordenes;

public sealed class IndexModel(ClienteReportes cliente) : ReportePageModel
{
    [BindProperty(SupportsGet = true)] public string? Ordenar { get; set; } = "fecha";
    [BindProperty(SupportsGet = true)] public bool Descendente { get; set; } = true;

    public IReadOnlyList<FilaReporteR2> Filas { get; private set; } = [];

    protected override async Task<HttpStatusCode> ConsultarAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        CancellationToken cancelacion)
    {
        var criterio = Ordenar ?? "fecha";
        if (criterio is not ("fecha" or "total")) return HttpStatusCode.BadRequest;

        var respuesta = await cliente.ConsultarOrdenesAsync(desde, hastaExclusiva, criterio, Descendente, cancelacion);
        if (respuesta.Datos is { } filas && filas.Any(fila =>
                fila is null || fila.Servicios is null || fila.Servicios.Any(servicio => servicio is null)))
            return HttpStatusCode.BadGateway;

        Filas = respuesta.Datos ?? [];
        return respuesta.Estado;
    }
}
