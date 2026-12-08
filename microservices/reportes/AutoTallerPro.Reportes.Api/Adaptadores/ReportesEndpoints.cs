using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Reportes;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
using AutoTallerPro.Reportes.Api.Seguridad;
using AutoTallerPro.Reportes.Application.CasosDeUso;
using AutoTallerPro.Reportes.Application.Puertos;

namespace AutoTallerPro.Reportes.Api.Adaptadores;

internal static class ReportesEndpoints
{
    internal static void MapearReportes(this WebApplication app)
    {
        var consultas = app.MapGroup("/api/reportes").RequireAuthorization(AutenticacionReportes.SoloAdministrador);
        consultas.MapGet("/ordenes", OrdenesAsync);
        consultas.MapGet("/r2", OrdenesAsync);
        consultas.MapGet("/resumen-servicios", ServiciosAsync);
        consultas.MapGet("/r3", ServiciosAsync);
        consultas.MapGet("/ordenes/exportar/{formato}", ExportarOrdenesAsync);
        consultas.MapGet("/r2/exportar/{formato}", ExportarOrdenesAsync);
        consultas.MapGet("/resumen-servicios/exportar/{formato}", ExportarServiciosAsync);
        consultas.MapGet("/r3/exportar/{formato}", ExportarServiciosAsync);

        app.MapGroup("/api/reportes/comprobantes")
            .RequireAuthorization(AutenticacionReportes.PersonalAutorizado)
            .MapGet("/{ordenId:guid}", ComprobanteAsync);
    }

    private static async Task<IResult> OrdenesAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        string? ordenar, bool? descendente, HttpContext http, ReporteR2Servicio servicio, CancellationToken ct)
    {
        var contexto = Contexto(http);
        return contexto.EsExitoso
            ? Responder(await servicio.GenerarAsync(contexto.Valor, new(desde, hastaExclusiva), ordenar ?? "fecha",
                descendente ?? false, ct))
            : Responder(contexto);
    }

    private static async Task<IResult> ServiciosAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        HttpContext http, ReporteR3Servicio servicio, CancellationToken ct)
    {
        var contexto = Contexto(http);
        return contexto.EsExitoso
            ? Responder(await servicio.GenerarAsync(contexto.Valor, new(desde, hastaExclusiva), ct))
            : Responder(contexto);
    }

    private static Task<IResult> ExportarOrdenesAsync(string formato, DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        string? ordenar, bool? descendente, HttpContext http, ReporteR2Servicio servicio, IExportadorReportes exportador,
        CancellationToken ct)
    {
        var criterio = ordenar ?? "fecha";
        var inverso = descendente ?? false;
        return ExportarAsync(formato, http, new(desde, hastaExclusiva), "reporte-ordenes",
            (contexto, filtro) => servicio.GenerarAsync(contexto, filtro, criterio, inverso, ct),
            (filas, datos) => exportador.Ordenes(filas, criterio, inverso, datos));
    }

    private static Task<IResult> ExportarServiciosAsync(string formato, DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        HttpContext http, ReporteR3Servicio servicio, IExportadorReportes exportador, CancellationToken ct)
        => ExportarAsync(formato, http, new(desde, hastaExclusiva), "resumen-servicios",
            (contexto, filtro) => servicio.GenerarAsync(contexto, filtro, ct), exportador.Servicios);

    private static async Task<IResult> ExportarAsync<T>(string formato, HttpContext http, FiltroReporte filtro, string nombre,
        Func<ContextoConsulta, FiltroReporte, Task<ResultadoConsulta<T>>> consultar, Func<T, DatosExportacion, byte[]> generar)
    {
        if (formato is not ("pdf" or "xlsx"))
            return Results.Problem(statusCode: 400, title: "El formato debe ser pdf o xlsx.");

        var contexto = Contexto(http);
        if (!contexto.EsExitoso) return Responder(contexto);
        http.Response.Headers.CacheControl = "no-store";
        var reporte = await consultar(contexto.Valor, filtro);
        if (!reporte.EsExitoso) return Responder(reporte);

        var pdf = formato == "pdf";
        var usuario = http.User.FindFirst("preferred_username")?.Value ?? contexto.Valor.Actor.Sujeto;
        var datos = new DatosExportacion(filtro, usuario, pdf ? FormatoReporte.Pdf : FormatoReporte.Xlsx);
        var tipo = pdf ? "application/pdf" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        return Results.File(generar(reporte.Valor, datos), tipo, $"{nombre}.{formato}");
    }

    private static async Task<IResult> ComprobanteAsync(Guid ordenId, HttpContext http,
        ConsultarComprobanteServicio servicio, CancellationToken ct)
    {
        var actor = Actor.De(http.User);
        if (actor is null) return Results.Unauthorized();

        var correlacion = Correlacion(http);
        if (correlacion is null)
            return Results.Problem(statusCode: 400, title: "La correlación debe ser un UUID válido.",
                extensions: new Dictionary<string, object?> { ["codigo"] = "reporte.correlacion" });

        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Correlation-Id"] = correlacion.Value.ToString();
        var resultado = await servicio.ObtenerAsync(ordenId, actor, correlacion.Value, ct);
        return resultado.Estado switch
        {
            EstadoConsultaComprobante.Generado => Results.File(resultado.Pdf!, "application/pdf"),
            EstadoConsultaComprobante.Pendiente => Results.Accepted(),
            _ => Results.NotFound()
        };
    }

    private static ResultadoConsulta<ContextoConsulta> Contexto(HttpContext http)
    {
        var emisor = http.User.FindFirst("iss")?.Value;
        var sujeto = http.User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(emisor) || string.IsNullOrWhiteSpace(sujeto))
            return ResultadoConsulta<ContextoConsulta>.Fallo("consulta.identidad",
                "Se requiere una identidad autenticada.", TipoErrorConsulta.NoAutorizado);

        var correlacion = Correlacion(http);
        if (correlacion is null)
            return ResultadoConsulta<ContextoConsulta>.Fallo("consulta.correlacion",
                "La correlación debe ser un UUID válido.");

        var contexto = new ContextoConsulta(new(emisor, sujeto), correlacion.Value);
        if (!contexto.EsValido)
            return ResultadoConsulta<ContextoConsulta>.Fallo("consulta.identidad", "La identidad no es válida.",
                TipoErrorConsulta.NoAutorizado);

        http.Response.Headers["X-Correlation-Id"] = correlacion.Value.ToString();
        return ResultadoConsulta<ContextoConsulta>.Exito(contexto);
    }

    private static Guid? Correlacion(HttpContext http)
    {
        var cabecera = http.Request.Headers["X-Correlation-Id"].ToString();
        if (cabecera.Length == 0) return Guid.NewGuid();
        return Guid.TryParse(cabecera, out var id) && id != Guid.Empty ? id : null;
    }

    private static IResult Responder<T>(ResultadoConsulta<T> resultado)
    {
        if (resultado.EsExitoso) return Results.Ok(resultado.Valor);
        var error = resultado.Error!;
        var estado = error.Tipo switch
        {
            TipoErrorConsulta.NoEncontrado => 404,
            TipoErrorConsulta.NoAutorizado => 401,
            TipoErrorConsulta.Prohibido => 403,
            TipoErrorConsulta.NoDisponible => 503,
            TipoErrorConsulta.ContratoInvalido => 502,
            _ => 400
        };
        return Results.Problem(statusCode: estado, title: error.Mensaje,
            extensions: new Dictionary<string, object?> { ["codigo"] = error.Codigo });
    }
}
