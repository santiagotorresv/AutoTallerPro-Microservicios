using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AutoTallerPro.ConsultasOrdenes.Application.Consultas;
using AutoTallerPro.ConsultasOrdenes.Application.Estrategias;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Reportes;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.ConsultasOrdenes.Infrastructure.Http;

// Adaptadores integrables. P4/P6 eligen el grupo de rutas y suministran los puertos y la política JWT existente.
public static class ConsultasOrdenEndpoints
{
    public static IServiceCollection AgregarConsultasOrdenesP1P2(this IServiceCollection servicios)
    {
        servicios.TryAddSingleton<TimeProvider>(TimeProvider.System);
        servicios.TryAddEnumerable(ServiceDescriptor.Singleton<IEstrategiaOrdenR2, OrdenPorFecha>());
        servicios.TryAddEnumerable(ServiceDescriptor.Singleton<IEstrategiaOrdenR2, OrdenPorTotal>());
        servicios.TryAddSingleton<OrdenadorReporteR2>();
        servicios.TryAddScoped<ConsultaOrdenes>(); servicios.TryAddScoped<OrigenReportes>();
        servicios.TryAddScoped<ReporteR2Servicio>(); servicios.TryAddScoped<ReporteR3Servicio>();
        return servicios;
    }
    public static RouteGroupBuilder MapearLecturasOrdenes(this RouteGroupBuilder grupo, string politica)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(politica);
        grupo.RequireAuthorization(politica);
        grupo.MapGet("", async (HttpContext http, ConsultaOrdenes consultas, CancellationToken ct) =>
        {
            var contexto = Contexto(http);
            return contexto.EsExitoso ? Responder(await consultas.ListarAsync(contexto.Valor, ct)) : Responder(contexto);
        });
        grupo.MapGet("/{id:guid}", async (Guid id, HttpContext http, ConsultaOrdenes consultas, CancellationToken ct) =>
        {
            var contexto = Contexto(http);
            return contexto.EsExitoso ? Responder(await consultas.ObtenerAsync(id, contexto.Valor, ct)) : Responder(contexto);
        });
        return grupo;
    }
    public static RouteGroupBuilder MapearReportesP1P2(this RouteGroupBuilder grupo, string politica)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(politica);
        grupo.RequireAuthorization(politica);
        grupo.MapGet("/r2", async (DateTimeOffset desde, DateTimeOffset hastaExclusiva, HttpContext http,
            ReporteR2Servicio reporte, CancellationToken ct, string ordenar = "fecha", bool descendente = false) =>
        {
            var contexto = Contexto(http);
            return contexto.EsExitoso ? Responder(await reporte.GenerarAsync(contexto.Valor,
                new(desde, hastaExclusiva), ordenar, descendente, ct)) : Responder(contexto);
        });
        grupo.MapGet("/r3", async (DateTimeOffset desde, DateTimeOffset hastaExclusiva, HttpContext http, ReporteR3Servicio reporte, CancellationToken ct) =>
        {
            var contexto = Contexto(http);
            return contexto.EsExitoso ? Responder(await reporte.GenerarAsync(contexto.Valor, new(desde, hastaExclusiva), ct)) : Responder(contexto);
        });
        return grupo;
    }
    private static ResultadoConsulta<ContextoConsulta> Contexto(HttpContext http)
    {
        var emisor = http.User.FindFirst("iss")?.Value; var sujeto = http.User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(emisor) || string.IsNullOrWhiteSpace(sujeto))
            return ResultadoConsulta<ContextoConsulta>.Fallo("consulta.identidad", "Se requiere una identidad autenticada.", TipoErrorConsulta.NoAutorizado);
        var header = http.Request.Headers["X-Correlation-Id"].ToString();
        var id = Guid.NewGuid();
        if (header.Length > 0 && (!Guid.TryParse(header, out id) || id == Guid.Empty))
            return ResultadoConsulta<ContextoConsulta>.Fallo("consulta.correlacion", "La correlación debe ser un UUID válido.");
        var contexto = new ContextoConsulta(new(emisor, sujeto), id);
        if (!contexto.EsValido) return ResultadoConsulta<ContextoConsulta>.Fallo("consulta.identidad", "La identidad no es válida.", TipoErrorConsulta.NoAutorizado);
        http.Response.Headers["X-Correlation-Id"] = id.ToString();
        return ResultadoConsulta<ContextoConsulta>.Exito(contexto);
    }
    private static IResult Responder<T>(ResultadoConsulta<T> resultado)
    {
        if (resultado.EsExitoso) return Results.Ok(resultado.Valor);
        var error = resultado.Error!;
        var status = error.Tipo switch
        {
            TipoErrorConsulta.NoEncontrado => 404, TipoErrorConsulta.NoAutorizado => 401,
            TipoErrorConsulta.Prohibido => 403, TipoErrorConsulta.NoDisponible => 503,
            TipoErrorConsulta.ContratoInvalido => 502, _ => 400
        };
        return Results.Problem(statusCode: status, title: error.Mensaje, extensions: new Dictionary<string, object?> { ["codigo"] = error.Codigo });
    }
}
