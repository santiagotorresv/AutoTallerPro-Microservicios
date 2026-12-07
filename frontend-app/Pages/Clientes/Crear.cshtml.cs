using AutoTallerPro.Frontend.GrupoUno;
using Microsoft.AspNetCore.Mvc;
namespace AutoTallerPro.Frontend.Pages.Clientes;
public sealed class CrearModel(IConfiguration configuracion, BorradoresVehiculo borradores) : FormularioModel<ClienteInput>(configuracion, "api/clientes-vehiculos/clientes")
{
    [BindProperty(SupportsGet = true)] public Guid? BorradorVehiculoId { get; set; }
    public string? PaginaRetorno { get; private set; }
    protected override Task CargarOpcionesAsync()
    {
        if (BorradorVehiculoId is { } id)
        {
            var borrador = borradores.Obtener(User, id);
            if (borrador is null) ModelState.AddModelError("", "El borrador del vehículo venció. Regresa a Vehículos para continuar.");
            else PaginaRetorno = borrador.OrdenId is null ? "/Vehiculos/Crear" : "/Ordenes/Vehiculo";
        }
        return Task.CompletedTask;
    }
    protected override Task AntesDeGuardarAsync() => CargarOpcionesAsync();
    protected override IActionResult Guardado(ClienteInput registro)
    {
        if (BorradorVehiculoId is { } id && borradores.Obtener(User, id) is { } borrador
            && borradores.AsignarCliente(User, id, registro.Id))
            return RedirectToPage(borrador.OrdenId is null ? "/Vehiculos/Crear" : "/Ordenes/Vehiculo", "Retomar", new { borradorId = id });
        return base.Guardado(registro);
    }
}
