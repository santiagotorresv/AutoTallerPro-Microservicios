using AutoTallerPro.Frontend.GrupoUno;

namespace AutoTallerPro.Frontend.Pages.Ordenes;

internal sealed class CatalogosOrden(ClienteGateway gateway)
{
    private const string VehiculosRuta = "api/clientes-vehiculos/vehiculos";
    private const string ClientesRuta = "api/clientes-vehiculos/clientes";
    private const string ServiciosRuta = "api/servicios/servicios";
    private const string CategoriasRuta = "api/servicios/categorias";
    private const string MecanicosRuta = "api/mecanicos/mecanicos";

    public Task<RespuestaApi<List<VehiculoCatalogo>>> VehiculosAsync(string? buscar) =>
        ListaAsync<VehiculoCatalogo>(VehiculosRuta, buscar);

    public Task<RespuestaApi<VehiculoCatalogo>> VehiculoAsync(Guid id) =>
        gateway.EnviarAsync<VehiculoCatalogo>(HttpMethod.Get, $"{VehiculosRuta}/{id:D}");

    public Task<RespuestaApi<ClienteInput>> PropietarioAsync(Guid id) =>
        gateway.EnviarAsync<ClienteInput>(HttpMethod.Get, $"{ClientesRuta}/{id:D}");

    public Task<RespuestaApi<List<ClienteInput>>> ClientesAsync() =>
        ListaAsync<ClienteInput>(ClientesRuta, null);

    public Task<RespuestaApi<List<ServicioCatalogo>>> ServiciosAsync(string? buscar) =>
        ListaAsync<ServicioCatalogo>(ServiciosRuta, buscar);

    public Task<RespuestaApi<List<CategoriaCatalogo>>> CategoriasAsync() =>
        ListaAsync<CategoriaCatalogo>(CategoriasRuta, null);

    public Task<RespuestaApi<List<MecanicoCatalogo>>> MecanicosAsync(string? buscar) =>
        ListaAsync<MecanicoCatalogo>(MecanicosRuta, buscar);

    public Task<RespuestaApi<MecanicoCatalogo>> MecanicoAsync(string id) =>
        gateway.EnviarAsync<MecanicoCatalogo>(HttpMethod.Get, $"{MecanicosRuta}/{Uri.EscapeDataString(id)}");

    public Task<RespuestaApi<VehiculoCatalogo>> CrearVehiculoAsync(VehiculoInput input) =>
        gateway.EnviarAsync<VehiculoCatalogo>(HttpMethod.Post, VehiculosRuta, new
        {
            input.ClienteId, input.Placa, input.EsPlacaExtranjera, input.Marca, input.Modelo, input.Anio, input.Color, input.Activo, input.Kilometraje, input.Observaciones
        });

    private Task<RespuestaApi<List<T>>> ListaAsync<T>(string ruta, string? buscar) =>
        gateway.EnviarAsync<List<T>>(HttpMethod.Get, string.IsNullOrWhiteSpace(buscar)
            ? ruta : $"{ruta}?buscar={Uri.EscapeDataString(buscar.Trim())}");
}

public sealed record VehiculoCatalogo(Guid Id, Guid ClienteId, string Placa, string Marca, string Modelo, bool Activo)
{
    public string Descripcion => $"{Marca} {Modelo}";
}

internal sealed record ServicioCatalogo(Guid Id, Guid CategoriaServicioId, string Nombre, decimal PrecioBase, int? DuracionEstimada, bool Activo);
internal sealed record CategoriaCatalogo(Guid Id, string Nombre);
internal sealed record MecanicoCatalogo(string Id, string Nombres, string Apellidos, string Especialidad, bool Activo)
{
    public string NombreCompleto => $"{Nombres} {Apellidos}";
}
