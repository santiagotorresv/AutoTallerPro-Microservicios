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
    internal Task<RespuestaReporte<FilaReporteR2[]>> ConsultarOrdenesAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        string ordenar, bool descendente, CancellationToken cancelacion) =>
        ConsultarAsync<FilaReporteR2[]>("RutaR2", "api/reportes/ordenes", desde, hastaExclusiva,
            new Dictionary<string, string?> { ["ordenar"] = ordenar, ["descendente"] = descendente ? "true" : "false" }, cancelacion);

    internal Task<RespuestaReporte<ReporteR3>> ConsultarServiciosAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        CancellationToken cancelacion) =>
        ConsultarAsync<ReporteR3>("RutaR3", "api/reportes/resumen-servicios", desde, hastaExclusiva, new(), cancelacion);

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

        parametros["desde"] = desde.ToString("O", CultureInfo.InvariantCulture);
        parametros["hastaExclusiva"] = hastaExclusiva.ToString("O", CultureInfo.InvariantCulture);
        using var respuesta = await EnviarAsync(QueryHelpers.AddQueryString(ruta, parametros), "application/json", cancelacion);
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
