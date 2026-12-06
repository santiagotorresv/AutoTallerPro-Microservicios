using System.Net;
using AutoTallerPro.Frontend.Pages.Ordenes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AutoTallerPro.Frontend.Pages.Reportes;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class ReportePageModel : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly? Desde { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? Hasta { get; set; }

    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        if (!Request.Query.ContainsKey(nameof(Desde)) && !Request.Query.ContainsKey(nameof(Hasta)))
        {
            var hoy = DateOnly.FromDateTime(PresentacionOrden.FechaBolivia(DateTimeOffset.UtcNow).DateTime);
            Desde = new(hoy.Year, hoy.Month, 1);
            Hasta = hoy;
        }

        await CargarAsync(cancelacion);
    }

    public async Task<IActionResult> OnGetResultadosAsync(CancellationToken cancelacion)
    {
        await CargarAsync(cancelacion);
        return Partial("_Resultados", this);
    }

    protected abstract Task<HttpStatusCode> ConsultarAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva, CancellationToken cancelacion);

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        if (!ModelState.IsValid || Desde is not { } desde || Hasta is not { } hasta ||
            desde > hasta || hasta == DateOnly.MaxValue)
        {
            Error = "Selecciona un período válido. La fecha inicial debe ser anterior o igual a la final.";
            return;
        }

        var zonaBolivia = TimeSpan.FromHours(-4);
        var estado = await ConsultarAsync(new(desde.ToDateTime(TimeOnly.MinValue), zonaBolivia),
            new(hasta.AddDays(1).ToDateTime(TimeOnly.MinValue), zonaBolivia), cancelacion);
        Error = estado switch
        {
            HttpStatusCode.OK => null,
            HttpStatusCode.BadRequest => "El servicio de Reportes rechazó los filtros de la consulta.",
            HttpStatusCode.Unauthorized => "Tu sesión ya no permite consultar el reporte. Vuelve a iniciar sesión.",
            HttpStatusCode.Forbidden => "No tienes permisos para consultar este reporte.",
            _ => "El servicio de Reportes no está disponible en este momento."
        };
    }
}
