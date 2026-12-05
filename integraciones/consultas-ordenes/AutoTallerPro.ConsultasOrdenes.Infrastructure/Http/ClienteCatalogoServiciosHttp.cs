using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.ConsultasOrdenes.Infrastructure.Http;

// Consume los endpoints existentes del catálogo a través del Gateway. El host proporciona HttpClient y el token de la sesión.
public sealed class ClienteCatalogoServiciosHttp(HttpClient http, ITokenAccesoConsulta tokens) : ICatalogoServiciosConsulta
{
    public async Task<ResultadoConsulta<CatalogoServicios>> ObtenerAsync(ContextoConsulta contexto, CancellationToken ct)
    {
        if (contexto is null || !contexto.EsValido)
            return ResultadoConsulta<CatalogoServicios>.Fallo("catalogo.identidad", "Se requiere una identidad autenticada.", TipoErrorConsulta.NoAutorizado);
        var token = await tokens.ObtenerAsync(ct);
        if (string.IsNullOrWhiteSpace(token))
            return ResultadoConsulta<CatalogoServicios>.Fallo("catalogo.token", "La sesión no tiene un access token válido.", TipoErrorConsulta.NoAutorizado);
        var servicios = await LeerAsync<ServicioCatalogo>("api/servicios/servicios", token, contexto.CorrelationId, ct);
        if (!servicios.EsExitoso) return ResultadoConsulta<CatalogoServicios>.Fallo(servicios.Error!);
        var categorias = await LeerAsync<CategoriaCatalogo>("api/servicios/categorias", token, contexto.CorrelationId, ct);
        return categorias.EsExitoso ? ResultadoConsulta<CatalogoServicios>.Exito(new(servicios.Valor, categorias.Valor))
            : ResultadoConsulta<CatalogoServicios>.Fallo(categorias.Error!);
    }

    private async Task<ResultadoConsulta<IReadOnlyList<T>>> LeerAsync<T>(string ruta, string token, Guid correlacion, CancellationToken ct)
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
                    HttpStatusCode.NotFound => TipoErrorConsulta.ContratoInvalido,
                    _ => TipoErrorConsulta.NoDisponible
                };
                return ResultadoConsulta<IReadOnlyList<T>>.Fallo("catalogo.http", "No se pudo consultar el catálogo de servicios.", tipo);
            }
            var datos = await respuesta.Content.ReadFromJsonAsync<T[]>(cancellationToken: ct);
            return datos is null || datos.Any(x => x is null) ? ResultadoConsulta<IReadOnlyList<T>>.Fallo("catalogo.contrato", "El catálogo devolvió una respuesta inválida.", TipoErrorConsulta.ContratoInvalido)
                : ResultadoConsulta<IReadOnlyList<T>>.Exito(datos);
        }
        catch (JsonException)
        {
            return ResultadoConsulta<IReadOnlyList<T>>.Fallo("catalogo.contrato", "El catálogo devolvió una respuesta inválida.", TipoErrorConsulta.ContratoInvalido);
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return ResultadoConsulta<IReadOnlyList<T>>.Fallo("catalogo.no_disponible", "El catálogo de servicios no está disponible.", TipoErrorConsulta.NoDisponible);
        }
    }
}
