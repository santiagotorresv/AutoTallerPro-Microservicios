using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;

namespace AutoTallerPro.Reportes.Infrastructure.Http;

public sealed class ClienteOrdenesHttp(HttpClient http, ITokenAccesoConsulta tokens) : IListadoOrdenes, IDetalleOrdenes
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<ResultadoConsulta<IReadOnlyList<CabeceraOrden>>> ListarAsync(ContextoConsulta contexto,
        CancellationToken ct)
    {
        if (contexto is null || !contexto.EsValido)
            return ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Fallo("ordenes.identidad",
                "Se requiere una identidad autenticada.", TipoErrorConsulta.NoAutorizado);

        var token = await tokens.ObtenerAsync(ct);
        if (string.IsNullOrWhiteSpace(token))
            return ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Fallo("ordenes.token",
                "La sesión no tiene un access token válido.", TipoErrorConsulta.NoAutorizado);

        var resultado = await LeerAsync<CabeceraOrden[]>("api/ordenes-trabajo", token, contexto.CorrelationId, ct);
        return resultado.EsExitoso
            ? ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Exito(resultado.Valor)
            : ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Fallo(resultado.Error!);
    }

    public async Task<ResultadoConsulta<DetalleOrden>> ObtenerAsync(Guid id, ContextoConsulta contexto,
        CancellationToken ct)
    {
        if (id == Guid.Empty)
            return ResultadoConsulta<DetalleOrden>.Fallo("ordenes.id", "El identificador de la orden es obligatorio.");
        if (contexto is null || !contexto.EsValido)
            return ResultadoConsulta<DetalleOrden>.Fallo("ordenes.identidad",
                "Se requiere una identidad autenticada.", TipoErrorConsulta.NoAutorizado);

        var token = await tokens.ObtenerAsync(ct);
        if (string.IsNullOrWhiteSpace(token))
            return ResultadoConsulta<DetalleOrden>.Fallo("ordenes.token",
                "La sesión no tiene un access token válido.", TipoErrorConsulta.NoAutorizado);

        return await LeerAsync<DetalleOrden>($"api/ordenes-trabajo/{id:D}", token, contexto.CorrelationId, ct);
    }

    private async Task<ResultadoConsulta<T>> LeerAsync<T>(string ruta, string token, Guid correlacion,
        CancellationToken ct)
    {
        try
        {
            using var solicitud = new HttpRequestMessage(HttpMethod.Get, ruta);
            solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            solicitud.Headers.Add("X-Correlation-Id", correlacion.ToString());

            using var respuesta = await http.SendAsync(solicitud, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                var tipo = respuesta.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => TipoErrorConsulta.NoAutorizado,
                    HttpStatusCode.Forbidden => TipoErrorConsulta.Prohibido,
                    HttpStatusCode.NotFound => TipoErrorConsulta.NoEncontrado,
                    HttpStatusCode.BadRequest => TipoErrorConsulta.Validacion,
                    _ => TipoErrorConsulta.NoDisponible
                };
                return ResultadoConsulta<T>.Fallo("ordenes.http",
                    "No se pudo consultar el servicio de Órdenes.", tipo);
            }

            var datos = await respuesta.Content.ReadFromJsonAsync<T>(Opciones, ct);
            return datos is null
                ? ResultadoConsulta<T>.Fallo("ordenes.contrato", "El servicio de Órdenes devolvió una respuesta inválida.",
                    TipoErrorConsulta.ContratoInvalido)
                : ResultadoConsulta<T>.Exito(datos);
        }
        catch (JsonException)
        {
            return ResultadoConsulta<T>.Fallo("ordenes.contrato", "El servicio de Órdenes devolvió una respuesta inválida.",
                TipoErrorConsulta.ContratoInvalido);
        }
        catch (Exception ex) when (ex is HttpRequestException
            || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return ResultadoConsulta<T>.Fallo("ordenes.no_disponible", "El servicio de Órdenes no está disponible.",
                TipoErrorConsulta.NoDisponible);
        }
    }
}
