using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AutoTallerPro.Frontend.GrupoUno;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;

namespace AutoTallerPro.Frontend.Pages.Reportes;

public sealed class ClienteReportes(HttpClient http, IHttpContextAccessor acceso, IConfiguration configuracion)
{
    internal const string TipoPdf = "application/pdf";
    internal const string TipoExcel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    internal Task<RespuestaReporte<FilaReporteR2[]>> ConsultarOrdenesAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        string ordenar, bool descendente, CancellationToken cancelacion) =>
        ConsultarAsync<FilaReporteR2[]>("RutaR2", "api/reportes/ordenes", desde, hastaExclusiva,
            new Dictionary<string, string?> { ["ordenar"] = ordenar, ["descendente"] = descendente ? "true" : "false" }, cancelacion);

    internal Task<RespuestaReporte<ReporteR3>> ConsultarServiciosAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        CancellationToken cancelacion) =>
        ConsultarAsync<ReporteR3>("RutaR3", "api/reportes/resumen-servicios", desde, hastaExclusiva, new(), cancelacion);

    internal Task<RespuestaReporte<byte[]>> ExportarOrdenesAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        string ordenar, bool descendente, string formato, CancellationToken ct)
        => ExportarAsync("RutaR2", "api/reportes/ordenes", desde, hastaExclusiva,
            new() { ["ordenar"] = ordenar, ["descendente"] = descendente ? "true" : "false" }, formato, ct);

    internal Task<RespuestaReporte<byte[]>> ExportarServiciosAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        string formato, CancellationToken ct)
        => ExportarAsync("RutaR3", "api/reportes/resumen-servicios", desde, hastaExclusiva, new(), formato, ct);

    internal async Task<RespuestaReporte<byte[]>> ObtenerComprobanteAsync(Guid id, CancellationToken cancelacion)
    {
        var ruta = configuracion["Reportes:RutaComprobantes"] ?? "api/reportes/comprobantes";
        if (!configuracion.GetValue<bool>("Reportes:ComprobantesHabilitados") || !EsRutaReporte(ruta))
            return new(HttpStatusCode.ServiceUnavailable, null);

        using var respuesta = await EnviarAsync($"{ruta}/{id:D}", "application/pdf", cancelacion);
        if (respuesta.StatusCode != HttpStatusCode.OK) return new(respuesta.StatusCode, null);
        if (!string.Equals(respuesta.Content.Headers.ContentType?.MediaType, "application/pdf", StringComparison.OrdinalIgnoreCase))
            return new(HttpStatusCode.BadGateway, null);

        var pdf = await respuesta.Content.ReadAsByteArrayAsync(cancelacion);
        return pdf.AsSpan().StartsWith("%PDF-"u8) ? new(HttpStatusCode.OK, pdf) : new(HttpStatusCode.BadGateway, null);
    }

    private async Task<RespuestaReporte<T>> ConsultarAsync<T>(string clave, string rutaPredeterminada, DateTimeOffset desde,
        DateTimeOffset hastaExclusiva, Dictionary<string, string?> parametros, CancellationToken cancelacion) where T : class
    {
        var ruta = configuracion[$"Reportes:{clave}"] ?? rutaPredeterminada;
        if (!EsRutaReporte(ruta))
            return new(HttpStatusCode.ServiceUnavailable, null);

        using var respuesta = await EnviarAsync(ConPeriodo(ruta, desde, hastaExclusiva, parametros), "application/json", cancelacion);
        if (respuesta.StatusCode != HttpStatusCode.OK) return new(respuesta.StatusCode, null);

        try
        {
            var datos = await respuesta.Content.ReadFromJsonAsync<T>(cancelacion);
            return datos is null ? new(HttpStatusCode.BadGateway, null) : new(HttpStatusCode.OK, datos);
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            return new(HttpStatusCode.BadGateway, null);
        }
    }

    private async Task<RespuestaReporte<byte[]>> ExportarAsync(string clave, string rutaPredeterminada,
        DateTimeOffset desde, DateTimeOffset hastaExclusiva, Dictionary<string, string?> parametros,
        string formato, CancellationToken ct)
    {
        var ruta = configuracion[$"Reportes:{clave}"] ?? rutaPredeterminada;
        if (!EsRutaReporte(ruta)) return new(HttpStatusCode.ServiceUnavailable, null);

        var pdf = formato == "pdf";
        var tipo = pdf ? TipoPdf : TipoExcel;
        using var respuesta = await EnviarAsync(
            ConPeriodo($"{ruta.TrimEnd('/')}/exportar/{formato}", desde, hastaExclusiva, parametros), tipo, ct);
        if (respuesta.StatusCode != HttpStatusCode.OK) return new(respuesta.StatusCode, null);
        if (!string.Equals(respuesta.Content.Headers.ContentType?.MediaType, tipo, StringComparison.OrdinalIgnoreCase))
            return new(HttpStatusCode.BadGateway, null);

        var bytes = await respuesta.Content.ReadAsByteArrayAsync(ct);
        var firma = pdf ? "%PDF-"u8 : "PK\x03\x04"u8;
        return bytes.AsSpan().StartsWith(firma) ? new(HttpStatusCode.OK, bytes) : new(HttpStatusCode.BadGateway, null);
    }

    private static string ConPeriodo(string ruta, DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        Dictionary<string, string?> parametros)
    {
        parametros["desde"] = desde.ToString("O", CultureInfo.InvariantCulture);
        parametros["hastaExclusiva"] = hastaExclusiva.ToString("O", CultureInfo.InvariantCulture);
        return QueryHelpers.AddQueryString(ruta, parametros);
    }

    private static bool EsRutaReporte(string ruta) =>
        ruta.StartsWith("api/reportes/", StringComparison.Ordinal) && RutaGateway.EsValida(ruta);

    private async Task<HttpResponseMessage> EnviarAsync(string ruta, string tipo, CancellationToken cancelacion)
    {
        var token = acceso.HttpContext is { } contexto ? await contexto.GetTokenAsync("access_token") : null;
        if (string.IsNullOrWhiteSpace(token)) return new(HttpStatusCode.Unauthorized);

        using var solicitud = new HttpRequestMessage(HttpMethod.Get, ruta);
        solicitud.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(tipo));
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        solicitud.Headers.Add("X-Correlation-Id", Guid.NewGuid().ToString("D"));

        try
        {
            return await http.SendAsync(solicitud, cancelacion);
        }
        catch (HttpRequestException)
        {
            return new(HttpStatusCode.ServiceUnavailable);
        }
        catch (OperationCanceledException) when (!cancelacion.IsCancellationRequested)
        {
            return new(HttpStatusCode.ServiceUnavailable);
        }
    }
}

internal sealed record RespuestaReporte<T>(HttpStatusCode Estado, T? Datos) where T : class;
