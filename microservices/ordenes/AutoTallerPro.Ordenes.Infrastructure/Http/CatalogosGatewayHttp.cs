using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Application.Puertos;
using AutoTallerPro.Ordenes.Domain.Resultados;
namespace AutoTallerPro.Ordenes.Infrastructure.Http;

// Adapter HTTP: consulta Clientes/Vehículos, Servicios y Mecánicos por el Gateway con el token del usuario.
// Órdenes no accede a las bases de los otros microservicios.
public sealed class CatalogosGatewayHttp(HttpClient http, IHttpContextAccessor contexto) : ICatalogosOrden
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Resultado<ReferenciaCliente>> ValidarReferenciaAsync(Guid clienteId, Guid vehiculoId, Guid correlacion, CancellationToken ct)
    {
        var respuesta = await LeerAsync<ReferenciaDto>($"api/clientes-vehiculos/referencias/validar?clienteId={clienteId:D}&vehiculoId={vehiculoId:D}",
            "cliente", "El cliente o el vehículo", correlacion, ct);
        return respuesta.EsExitoso
            ? Resultado<ReferenciaCliente>.Exito(new(respuesta.Valor.NombreCliente, respuesta.Valor.Placa))
            : Resultado<ReferenciaCliente>.Fallo(respuesta.Error!);
    }

    public async Task<Resultado<ServicioCatalogo>> ObtenerServicioAsync(Guid servicioId, Guid correlacion, CancellationToken ct)
    {
        var servicio = await LeerAsync<ServicioDto>($"api/servicios/servicios/{servicioId:D}", "servicio", "El servicio", correlacion, ct);
        if (!servicio.EsExitoso) return Resultado<ServicioCatalogo>.Fallo(servicio.Error!);
        var categoria = await LeerAsync<CategoriaDto>($"api/servicios/categorias/{servicio.Valor.CategoriaServicioId:D}", "categoria",
            "La categoría del servicio", correlacion, ct);
        return Resultado<ServicioCatalogo>.Exito(new(servicio.Valor.Id, servicio.Valor.Nombre,
            categoria.EsExitoso ? categoria.Valor.Nombre : null, servicio.Valor.PrecioBase, servicio.Valor.Activo));
    }

    public async Task<Resultado<MecanicoCatalogo>> ObtenerMecanicoAsync(string mecanicoId, Guid correlacion, CancellationToken ct)
    {
        var mecanico = await LeerAsync<MecanicoDto>($"api/mecanicos/mecanicos/{Uri.EscapeDataString(mecanicoId)}", "mecanico", "El mecánico", correlacion, ct);
        return mecanico.EsExitoso
            ? Resultado<MecanicoCatalogo>.Exito(new(mecanico.Valor.Id, $"{mecanico.Valor.Nombres} {mecanico.Valor.Apellidos}".Trim(), mecanico.Valor.Activo))
            : Resultado<MecanicoCatalogo>.Fallo(mecanico.Error!);
    }

    private async Task<Resultado<T>> LeerAsync<T>(string ruta, string recurso, string descripcion, Guid correlacion, CancellationToken ct)
    {
        try
        {
            using var solicitud = new HttpRequestMessage(HttpMethod.Get, ruta);
            var autorizacion = contexto.HttpContext?.Request.Headers.Authorization.ToString();
            if (!string.IsNullOrWhiteSpace(autorizacion)) solicitud.Headers.TryAddWithoutValidation("Authorization", autorizacion);
            solicitud.Headers.Add("X-Correlation-Id", correlacion.ToString());
            using var respuesta = await http.SendAsync(solicitud, ct);
            if (respuesta.IsSuccessStatusCode)
            {
                var datos = await respuesta.Content.ReadFromJsonAsync<T>(Json, ct);
                return datos is null ? NoDisponible<T>(recurso) : Resultado<T>.Exito(datos);
            }
            return respuesta.StatusCode switch
            {
                HttpStatusCode.NotFound => Resultado<T>.Fallo($"{recurso}.ausente", $"{descripcion} no existe.", TipoError.NoEncontrado),
                HttpStatusCode.Conflict => Resultado<T>.Fallo($"{recurso}.conflicto", $"{descripcion} no está disponible para la orden.", TipoError.Conflicto),
                HttpStatusCode.BadRequest => Resultado<T>.Fallo($"{recurso}.invalido", $"{descripcion} no es válido.", TipoError.Validacion),
                _ => NoDisponible<T>(recurso)
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return NoDisponible<T>(recurso);
        }
    }

    private static Resultado<T> NoDisponible<T>(string recurso)
        => Resultado<T>.Fallo($"{recurso}.no_disponible", "No se pudo consultar un catálogo necesario para la orden. Intente nuevamente.", TipoError.NoDisponible);

    private sealed record ReferenciaDto(Guid ClienteId, string NombreCliente, Guid VehiculoId, string Placa);
    private sealed record ServicioDto(Guid Id, Guid CategoriaServicioId, string Nombre, decimal PrecioBase, bool Activo);
    private sealed record CategoriaDto(Guid Id, string Nombre);
    private sealed record MecanicoDto(string Id, string Nombres, string Apellidos, bool Activo);
}
