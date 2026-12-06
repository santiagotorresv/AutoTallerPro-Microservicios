using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AutoTallerPro.Frontend.GrupoUno;
using Microsoft.AspNetCore.Authentication;

namespace AutoTallerPro.Frontend.Pages.Ordenes;

public sealed class ClienteOrdenes(HttpClient http, IHttpContextAccessor acceso, IConfiguration configuracion)
{
    private string Ruta => configuracion["Ordenes:Ruta"] ?? "api/ordenes-trabajo";
    internal bool CreacionHabilitada => configuracion.GetValue<bool>("Ordenes:CreacionHabilitada") && RutaGateway.EsValida(Ruta);
    internal bool AnulacionHabilitada => configuracion.GetValue<bool>("Ordenes:AnulacionHabilitada") && RutaGateway.EsValida(Ruta);

    internal Task<RespuestaOrdenes<CabeceraOrdenLectura[]>> ListarAsync(CancellationToken cancelacion) =>
        ConsultarAsync<CabeceraOrdenLectura[]>(Ruta, cancelacion);

    internal async Task<RespuestaOrdenes<DetalleOrdenLectura>> DetalleAsync(Guid id, CancellationToken cancelacion)
    {
        var ruta = Ruta;
        if (!RutaGateway.EsValida(ruta)) return new(HttpStatusCode.ServiceUnavailable, null);

        var respuesta = await ConsultarAsync<DetalleOrdenLectura>($"{ruta}/{id:D}", cancelacion);
        return respuesta.Datos is { } detalle && (detalle.Cabecera?.Id != id || detalle.Lineas is null)
            ? new(HttpStatusCode.BadGateway, null) : respuesta;
    }

    internal async Task<RespuestaOrdenes<RespuestaAltaOrdenProvisional>> CrearAsync(SolicitudAltaOrdenProvisional datos,
        Guid correlacion, CancellationToken cancelacion)
    {
        if (!CreacionHabilitada) return new(HttpStatusCode.ServiceUnavailable, null);

        using var respuesta = await EnviarAsync(HttpMethod.Post, Ruta, cancelacion, datos, correlacion);
        if (respuesta.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.Accepted))
            return new(respuesta.StatusCode, null);

        var alta = await LeerAsync<RespuestaAltaOrdenProvisional>(respuesta, cancelacion);
        if (alta.Datos is not { } orden || orden.OrdenId == Guid.Empty || orden.EstadoOrden == EstadoOrden.Desconocido ||
            (respuesta.StatusCode == HttpStatusCode.Accepted && orden.EstadoOrden is not (EstadoOrden.Pendiente or EstadoOrden.Compensando)))
            return new(HttpStatusCode.BadGateway, null);

        return alta;
    }

    internal async Task<HttpStatusCode> AnularAsync(Guid id, CancellationToken cancelacion)
    {
        if (!AnulacionHabilitada) return HttpStatusCode.ServiceUnavailable;

        using var respuesta = await EnviarAsync(HttpMethod.Post, $"{Ruta}/{id:D}/anular", cancelacion);
        return respuesta.StatusCode;
    }

    private async Task<RespuestaOrdenes<T>> ConsultarAsync<T>(string ruta, CancellationToken cancelacion) where T : class
    {
        using var respuesta = await EnviarAsync(HttpMethod.Get, ruta, cancelacion);
        if (respuesta.StatusCode != HttpStatusCode.OK) return new(respuesta.StatusCode, null);

        return await LeerAsync<T>(respuesta, cancelacion);
    }

    private static async Task<RespuestaOrdenes<T>> LeerAsync<T>(HttpResponseMessage respuesta, CancellationToken cancelacion) where T : class
    {
        try
        {
            var resultado = await respuesta.Content.ReadFromJsonAsync<T>(cancelacion);
            return resultado is null ? new(HttpStatusCode.BadGateway, null) : new(respuesta.StatusCode, resultado);
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            return new(HttpStatusCode.BadGateway, null);
        }
    }

    private async Task<HttpResponseMessage> EnviarAsync(HttpMethod metodo, string ruta, CancellationToken cancelacion,
        SolicitudAltaOrdenProvisional? alta = null, Guid? correlacion = null)
    {
        if (!RutaGateway.EsValida(ruta)) return new(HttpStatusCode.ServiceUnavailable);

        var token = acceso.HttpContext is { } contexto ? await contexto.GetTokenAsync("access_token") : null;
        if (string.IsNullOrWhiteSpace(token)) return new(HttpStatusCode.Unauthorized);

        using var solicitud = new HttpRequestMessage(metodo, ruta);
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        solicitud.Headers.Add("X-Correlation-Id", (correlacion ?? Guid.NewGuid()).ToString("D"));
        if (alta is not null) solicitud.Content = JsonContent.Create(alta);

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

internal sealed record RespuestaOrdenes<T>(HttpStatusCode Estado, T? Datos) where T : class;
