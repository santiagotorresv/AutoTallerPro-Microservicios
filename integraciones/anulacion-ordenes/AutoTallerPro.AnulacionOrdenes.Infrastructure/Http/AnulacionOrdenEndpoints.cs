using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AutoTallerPro.AnulacionOrdenes.Application.CasosDeUso;
using AutoTallerPro.AnulacionOrdenes.Application.Modelos;
using AutoTallerPro.AnulacionOrdenes.Application.Puertos;
using AutoTallerPro.AnulacionOrdenes.Application.Resultados;
using AutoTallerPro.AnulacionOrdenes.Infrastructure.Auditoria;
namespace AutoTallerPro.AnulacionOrdenes.Infrastructure.Http;

public static class AnulacionOrdenEndpoints
{
    public static IServiceCollection AgregarAnulacionOrdenes(this IServiceCollection servicios)
    {
        servicios.TryAddScoped<AnularOrdenServicio>();
        servicios.TryAddScoped<CompensarAltaFallidaServicio>();
        servicios.TryAddScoped<IBitacoraAnulacion, BitacoraAnulacionLogger>();
        return servicios;
    }

    public static RouteGroupBuilder MapearAnulacionOrdenes(this RouteGroupBuilder grupo, string politica)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(politica);
        grupo.RequireAuthorization(politica);
        grupo.MapPost("/{id:guid}/anular", async (Guid id, HttpContext http, AnularOrdenServicio servicio, CancellationToken ct) =>
        {
            var solicitud = Solicitud(http, id);
            if (!solicitud.EsExitoso) return ResponderError(solicitud.Error!);
            return Responder(await servicio.AnularAsync(solicitud.Valor, ct));
        });
        return grupo;
    }

    private static ResultadoAnulacion<SolicitudAnulacion> Solicitud(HttpContext http, Guid ordenId)
    {
        var emisor = http.User.FindFirst("iss")?.Value; var sujeto = http.User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(emisor) || string.IsNullOrWhiteSpace(sujeto))
            return ResultadoAnulacion<SolicitudAnulacion>.Fallo("orden.identidad", "Se requiere una identidad autenticada.", TipoErrorAnulacion.NoAutorizado);
        var correlacion = http.Request.Headers["X-Correlation-Id"].ToString();
        var id = Guid.NewGuid();
        if (correlacion.Length > 0 && (!Guid.TryParse(correlacion, out id) || id == Guid.Empty))
            return ResultadoAnulacion<SolicitudAnulacion>.Fallo("orden.correlacion", "La correlación debe ser un UUID válido.");
        http.Response.Headers["X-Correlation-Id"] = id.ToString();
        var solicitud = new SolicitudAnulacion(ordenId, new(emisor, sujeto), id.ToString("D"));
        var validacion = solicitud.Validar();
        return validacion.EsExitoso ? ResultadoAnulacion<SolicitudAnulacion>.Exito(solicitud)
            : ResultadoAnulacion<SolicitudAnulacion>.Fallo(validacion.Error!);
    }

    private static IResult Responder(ResultadoAnulacion<ResultadoAnulacionOrden> resultado)
    {
        if (!resultado.EsExitoso) return ResponderError(resultado.Error!);
        return resultado.Valor.Estado == EstadoOrden.Anulando
            ? Results.Accepted(value: resultado.Valor)
            : Results.Ok(resultado.Valor);
    }

    private static IResult ResponderError(ErrorAnulacion error)
    {
        var estado = error.Tipo switch
        {
            TipoErrorAnulacion.NoEncontrado => 404,
            TipoErrorAnulacion.Conflicto => 409,
            TipoErrorAnulacion.NoAutorizado => 401,
            TipoErrorAnulacion.NoDisponible => 503,
            _ => 400
        };
        return Results.Problem(statusCode: estado, title: error.Mensaje, extensions: new Dictionary<string, object?> { ["codigo"] = error.Codigo });
    }
}
