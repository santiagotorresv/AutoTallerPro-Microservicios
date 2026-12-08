using System.Globalization;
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

    public async Task<IActionResult> OnGetExportarAsync(string? formato, bool descargar, CancellationToken ct)
    {
        if (formato is not ("pdf" or "xlsx"))
            return BadRequest("El formato debe ser pdf o xlsx.");
        if (Periodo() is not { } periodo)
            return BadRequest("Selecciona un período válido. La fecha inicial debe ser anterior o igual a la final.");

        var respuesta = await ExportarAsync(periodo.Desde, periodo.HastaExclusiva, formato, ct);
        if (respuesta.Datos is null)
            return StatusCode((int)respuesta.Estado,
                MensajeError(respuesta.Estado) ?? "El servicio de Reportes devolvió un archivo inválido.");

        return formato == "pdf" && !descargar
            ? File(respuesta.Datos, ClienteReportes.TipoPdf)
            : File(respuesta.Datos, formato == "pdf" ? ClienteReportes.TipoPdf : ClienteReportes.TipoExcel,
                $"{NombreExportacion}.{formato}");
    }

    protected abstract Task<HttpStatusCode> ConsultarAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva, CancellationToken cancelacion);
    private protected abstract Task<RespuestaReporte<byte[]>> ExportarAsync(DateTimeOffset desde, DateTimeOffset hastaExclusiva,
        string formato, CancellationToken ct);
    protected abstract string NombreExportacion { get; }

    internal Dictionary<string, string> RutaExportacion(string formato, bool descargar = false)
    {
        var ruta = new Dictionary<string, string>
        {
            ["Desde"] = Desde?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            ["Hasta"] = Hasta?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            ["formato"] = formato
        };
        if (descargar) ruta["descargar"] = "true";
        AgregarFiltrosExportacion(ruta);
        return ruta;
    }

    protected virtual void AgregarFiltrosExportacion(Dictionary<string, string> ruta) { }

    private (DateTimeOffset Desde, DateTimeOffset HastaExclusiva)? Periodo()
    {
        if (!ModelState.IsValid || Desde is not { } desde || Hasta is not { } hasta || desde > hasta || hasta == DateOnly.MaxValue)
            return null;
        var zonaBolivia = TimeSpan.FromHours(-4);
        return (new(desde.ToDateTime(TimeOnly.MinValue), zonaBolivia),
            new(hasta.AddDays(1).ToDateTime(TimeOnly.MinValue), zonaBolivia));
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        Error = Periodo() is { } periodo
            ? MensajeError(await ConsultarAsync(periodo.Desde, periodo.HastaExclusiva, cancelacion))
            : "Selecciona un período válido. La fecha inicial debe ser anterior o igual a la final.";
    }

    private static string? MensajeError(HttpStatusCode estado) => estado switch
    {
        HttpStatusCode.OK => null,
        HttpStatusCode.BadRequest => "El servicio de Reportes rechazó los filtros de la consulta.",
        HttpStatusCode.Unauthorized => "Tu sesión ya no permite consultar el reporte. Vuelve a iniciar sesión.",
        HttpStatusCode.Forbidden => "No tienes permisos para consultar este reporte.",
        _ => "El servicio de Reportes no está disponible en este momento."
    };
}
