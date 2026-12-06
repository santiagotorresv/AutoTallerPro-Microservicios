using System.Net;
using AutoTallerPro.Frontend.Pages.Reportes;
using AutoTallerPro.Frontend.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AutoTallerPro.Frontend.Pages.Ordenes;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Authorize(Roles = SesionKeycloak.Administrador + "," + SesionKeycloak.Recepcionista)]
public sealed class ComprobanteModel(ClienteReportes reportes) : PageModel
{
    public Guid OrdenId { get; private set; }

    public IActionResult OnGet(Guid id)
    {
        if (id == Guid.Empty) return NotFound();

        OrdenId = id;
        return Page();
    }

    public async Task<IActionResult> OnGetArchivoAsync(Guid id, bool descargar, CancellationToken cancelacion)
    {
        if (id == Guid.Empty) return NotFound();

        var respuesta = await reportes.ObtenerComprobanteAsync(id, cancelacion);
        if (respuesta is { Estado: HttpStatusCode.OK, Datos: { } pdf })
        {
            var nombre = $"comprobante-{id:D}.pdf";
            Response.Headers.XContentTypeOptions = "nosniff";
            if (descargar) return File(pdf, "application/pdf", nombre);

            Response.Headers.ContentDisposition = $"inline; filename=\"{nombre}\"";
            return File(pdf, "application/pdf");
        }

        return respuesta.Estado switch
        {
            HttpStatusCode.Accepted or HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                => StatusCode((int)respuesta.Estado),
            _ => StatusCode(StatusCodes.Status503ServiceUnavailable)
        };
    }
}
