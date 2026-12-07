using AutoTallerPro.Frontend.GrupoUno;
using AutoTallerPro.Frontend.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AutoTallerPro.Frontend.Pages.Ordenes;

[Authorize(Roles = SesionKeycloak.Administrador + "," + SesionKeycloak.Recepcionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class VehiculoModel(IConfiguration configuracion, BorradoresOrden borradores, BorradoresVehiculo borradoresVehiculo) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public Guid BorradorId { get; set; }

    [BindProperty]
    public VehiculoInput Input { get; set; } = new();

    public IReadOnlyList<ClienteInput> Opciones { get; private set; } = [];

    private CatalogosOrden Catalogos => new(new ClienteGateway(configuracion, HttpContext));

    public async Task<IActionResult> OnGetAsync()
    {
        if (borradores.Obtener(User, BorradorId) is not { } borrador) return NotFound();
        if (borrador.EnvioBloqueado) return StatusCode(StatusCodes.Status409Conflict);

        if (borrador.VehiculoId is { } vehiculoId && (await Catalogos.VehiculoAsync(vehiculoId)).Valor is { } vehiculo)
            Input.ClienteId = vehiculo.ClienteId.ToString("D");

        await CargarClientesAsync();
        return Page();
    }

    public IActionResult OnPostRegistrarCliente()
    {
        if (borradores.Obtener(User, BorradorId) is not { } orden) return NotFound();
        if (orden.EnvioBloqueado) return StatusCode(StatusCodes.Status409Conflict);
        if (borradoresVehiculo.Guardar(User, Input, BorradorId) is not { } id) return Forbid();
        return RedirectToPage("/Clientes/Crear", new { borradorVehiculoId = id });
    }
    public async Task<IActionResult> OnGetRetomarAsync(Guid borradorId)
    {
        if (borradoresVehiculo.Obtener(User, borradorId) is not { OrdenId: not null } vehiculo) return NotFound();
        if (borradores.Obtener(User, vehiculo.OrdenId.Value) is not { } orden) return NotFound();
        if (orden.EnvioBloqueado) return StatusCode(StatusCodes.Status409Conflict);
        BorradorId = vehiculo.OrdenId.Value;
        Input = vehiculo.Datos;
        ModelState.Clear();
        await CargarClientesAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (borradores.Obtener(User, BorradorId) is not { } borrador) return NotFound();
        if (borrador.EnvioBloqueado) return StatusCode(StatusCodes.Status409Conflict);

        if (ModelState.IsValid)
        {
            var respuesta = await Catalogos.CrearVehiculoAsync(Input);
            if (respuesta.Exito && respuesta.Valor is { Id: var id } creado && id != Guid.Empty)
            {
                var formulario = borrador.Recuperar();
                if (creado.Activo) formulario.VehiculoId = id;

                var aviso = creado.Activo
                    ? "Se registró y seleccionó el vehículo."
                    : "Se registró el vehículo como inactivo. Selecciona un vehículo activo para la orden.";
                if (borradores.Guardar(User, formulario, borrador.ScrollY, aviso) is not { } nuevo) return Forbid();
                return RedirectToPage("./Crear", new { borradorId = nuevo });
            }

            ModelState.AddModelError("", respuesta.Error ?? "No se pudo confirmar el identificador del vehículo creado.");
        }

        await CargarClientesAsync();
        return Page();
    }

    private async Task CargarClientesAsync()
    {
        var respuesta = await Catalogos.ClientesAsync();
        Opciones = respuesta.Valor ?? [];
        if (!respuesta.Exito) ModelState.AddModelError("", respuesta.Error!);
    }
}
