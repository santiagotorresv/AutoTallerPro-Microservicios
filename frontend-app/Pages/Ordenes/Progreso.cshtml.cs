using System.Net;
using AutoTallerPro.Frontend.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AutoTallerPro.Frontend.Pages.Ordenes;

[Authorize(Roles = SesionKeycloak.Administrador + "," + SesionKeycloak.Recepcionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProgresoModel(ClienteOrdenes ordenes, BorradoresOrden borradores) : PageModel
{
    public Guid OrdenId { get; private set; }
    public Guid? BorradorId { get; private set; }
    public CabeceraOrdenLectura? Cabecera { get; private set; }
    public EstadoOrden? EstadoInicial { get; private set; }
    public string? Aviso { get; private set; }
    public bool PuedeEditarBorrador { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid id, Guid? borradorId, CancellationToken cancelacion)
    {
        if (!ModelState.IsValid || id == Guid.Empty) return BadRequest();

        OrdenId = id;
        var respuesta = await ordenes.DetalleAsync(id, cancelacion);
        Cabecera = respuesta.Datos?.Cabecera;
        Aviso = respuesta.Estado switch
        {
            HttpStatusCode.OK => null,
            HttpStatusCode.NotFound => "La orden todavía no aparece en la consulta. Puedes volver a consultar su estado.",
            HttpStatusCode.Unauthorized => "Tu sesión ya no permite consultar la orden. Vuelve a iniciar sesión.",
            HttpStatusCode.Forbidden => "Tu cuenta no tiene permiso para consultar la orden.",
            _ => "No se pudo consultar el estado actual de la orden. Intenta más tarde."
        };

        if (respuesta.Estado is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) &&
            borradorId is { } clave && borradores.Obtener(User, clave) is { } borrador && borrador.OrdenId == id)
        {
            BorradorId = clave;
            EstadoInicial = borrador.EstadoInicial;
            PuedeEditarBorrador = !borrador.EnvioBloqueado;
        }

        return Page();
    }
}
