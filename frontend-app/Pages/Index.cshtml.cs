using AutoTallerPro.Frontend.GrupoUno;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AutoTallerPro.Frontend.Pages;

public class IndexModel(IConfiguration configuracion) : PageModel
{
    public string FechaActual { get; } = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
        DateTimeOffset.UtcNow, "America/La_Paz").ToString("dd/MM/yyyy");

    // Null indica que el microservicio no respondió; la vista muestra "—" y "Sin conexión".
    public int? MecanicosActivos { get; private set; }
    public int? VehiculosRegistrados { get; private set; }
    public int? ServiciosActivos { get; private set; }

    public async Task OnGetAsync()
    {
        var gateway = new ClienteGateway(configuracion, HttpContext);
        var mecanicos = gateway.EnviarAsync<List<MecanicoInput>>(HttpMethod.Get, "api/mecanicos/mecanicos");
        var vehiculos = gateway.EnviarAsync<List<VehiculoInput>>(HttpMethod.Get, "api/clientes-vehiculos/vehiculos");
        var servicios = gateway.EnviarAsync<List<ServicioInput>>(HttpMethod.Get, "api/servicios/servicios");
        await Task.WhenAll(mecanicos, vehiculos, servicios);

        MecanicosActivos = mecanicos.Result.Valor?.Count(x => x.Activo);
        VehiculosRegistrados = vehiculos.Result.Valor?.Count;
        ServiciosActivos = servicios.Result.Valor?.Count(x => x.Activo);
    }
}
