using AutoTallerPro.Frontend.GrupoUno;
using Microsoft.AspNetCore.Mvc;
namespace AutoTallerPro.Frontend.Pages.Vehiculos;
public sealed class CrearModel(IConfiguration configuracion, BorradoresVehiculo borradores) : FormularioModel<VehiculoInput>(configuracion, "api/clientes-vehiculos/vehiculos")
{
    public IReadOnlyList<ClienteInput> Opciones { get; private set; } = [];
    public IActionResult OnPostRegistrarCliente()
    {
        if (borradores.Guardar(User, Input) is not { } id) return Forbid();
        return RedirectToPage("/Clientes/Crear", new { borradorVehiculoId = id });
    }
    public async Task<IActionResult> OnGetRetomarAsync(Guid borradorId)
    {
        if (borradores.Obtener(User, borradorId) is not { OrdenId: null } borrador) return NotFound();
        Input = borrador.Datos;
        ModelState.Clear();
        await CargarOpcionesAsync();
        return Page();
    }
    protected override async Task CargarOpcionesAsync()
    {
        var respuesta = await new ClienteGateway(Configuracion, HttpContext).EnviarAsync<List<ClienteInput>>(HttpMethod.Get, "api/clientes-vehiculos/clientes");
        if (respuesta.Exito) Opciones = respuesta.Valor ?? [];
        else ModelState.AddModelError("", respuesta.Error!);
    }
}
