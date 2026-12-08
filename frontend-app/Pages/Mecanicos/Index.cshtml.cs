using AutoTallerPro.Frontend.GrupoUno;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace AutoTallerPro.Frontend.Pages.Mecanicos;

public sealed class IndexModel(IConfiguration configuracion) : PageModel
{
    private const string Ruta = "api/mecanicos/mecanicos";
    public IReadOnlyList<MecanicoInput> Mecanicos { get; private set; } = [];
    [BindProperty(SupportsGet = true)] public string? TerminoBusqueda { get; set; }
    [BindProperty(SupportsGet = true)] public string? MecanicoSeleccionadoId { get; set; }
    [BindProperty] public MecanicoInput MecanicoInput { get; set; } = new();
    [BindProperty] public string? MecanicoId { get; set; }
    public string? FormularioActivo { get; private set; }
    public bool PuedeAdministrar => User.IsInRole("Administrador");
    [TempData] public string? MensajeExito { get; set; }
    public string? MensajeError { get; private set; }
    private ClienteGateway Api => new(configuracion, HttpContext);

    public Task OnGetAsync() => CargarAsync();
    public async Task<IActionResult> OnGetSugerenciasAsync(string? termino)
    {
        Response.Headers.CacheControl = "no-store";
        if (termino?.Trim().Length is not >= 2) return new JsonResult(Array.Empty<object>());
        var resultado = await Api.EnviarAsync<List<MecanicoInput>>(HttpMethod.Get, Ruta + "?buscar=" + Uri.EscapeDataString(termino.Trim()));
        if (!resultado.Exito) return StatusCode(503, new { mensaje = resultado.Error });
        return new JsonResult((resultado.Valor ?? []).OrderBy(x => $"{x.Nombres} {x.Apellidos}", Alfabetico.Comparador).Take(10).Select(x => new { id = x.Id, textoPrincipal = $"{x.Nombres} {x.Apellidos}", textoSecundario = $"CI: {x.Documento} · {x.Especialidad} · {x.Telefono}" }));
    }
    public Task<IActionResult> OnPostCrearAsync() => GuardarAsync(false);
    public Task<IActionResult> OnPostActualizarAsync() => GuardarAsync(true);
    private async Task<IActionResult> GuardarAsync(bool editar)
    {
        if (!PuedeAdministrar) return Forbid();
        if (editar && !IdValido(MecanicoId)) ModelState.AddModelError("", "Selecciona un mecánico válido.");
        if (ModelState.IsValid)
        {
            // El formulario anterior no muestra correo/estado; se recuperan del registro real al editar.
            if (editar)
            {
                var anterior = await Api.EnviarAsync<MecanicoInput>(HttpMethod.Get, Ruta + "/" + MecanicoId);
                if (!anterior.Exito || anterior.Valor is null)
                    ModelState.AddModelError("", anterior.Error ?? "El mecánico seleccionado ya no existe.");
                else { MecanicoInput.Correo = anterior.Valor.Correo; MecanicoInput.Activo = anterior.Valor.Activo; }
            }
            if (!editar) { MecanicoInput.Activo = true; MecanicoInput.Correo = null; }
            if (ModelState.IsValid)
            {
                var resultado = await Api.EnviarAsync<MecanicoInput>(editar ? HttpMethod.Put : HttpMethod.Post,
                    Ruta + (editar ? "/" + MecanicoId : ""), MecanicoInput);
                if (resultado.Exito)
                {
                    MensajeExito = editar ? "Mecánico actualizado correctamente." : "Mecánico registrado correctamente.";
                    return RedirectToPage(new { TerminoBusqueda, MecanicoSeleccionadoId });
                }
                ModelState.AddModelError("", resultado.Error!);
            }
        }
        FormularioActivo = editar ? "editar" : "crear";
        await CargarAsync();
        return Page();
    }
    public async Task<IActionResult> OnPostEliminarAsync()
    {
        if (!PuedeAdministrar) return Forbid();
        if (!IdValido(MecanicoId)) { MensajeError = "Selecciona un mecánico válido."; await CargarAsync(); return Page(); }
        var resultado = await Api.EnviarAsync<bool>(HttpMethod.Delete, Ruta + "/" + MecanicoId);
        if (resultado.Exito) { MensajeExito = "Mecánico eliminado correctamente."; return RedirectToPage(new { TerminoBusqueda, MecanicoSeleccionadoId = (string?)null }); }
        MensajeError = resultado.Error;
        await CargarAsync();
        return Page();
    }
    private async Task CargarAsync()
    {
        if (!string.IsNullOrEmpty(MecanicoSeleccionadoId))
        {
            if (!IdValido(MecanicoSeleccionadoId)) { MensajeError = "Selecciona un mecánico válido."; return; }
            var resultado = await Api.EnviarAsync<MecanicoInput>(HttpMethod.Get, Ruta + "/" + MecanicoSeleccionadoId);
            if (resultado.Exito && resultado.Valor is not null) Mecanicos = [resultado.Valor];
            else MensajeError ??= resultado.Error;
        }
        else
        {
            var resultado = await Api.EnviarAsync<List<MecanicoInput>>(HttpMethod.Get, Ruta + "?buscar=" + Uri.EscapeDataString(TerminoBusqueda ?? Request.Query["buscar"].ToString()));
            if (resultado.Exito) Mecanicos = resultado.Valor ?? [];
            else MensajeError ??= resultado.Error;
        }
    }
    private static bool IdValido(string? id) => id is not null && System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-fA-F0-9]{24}$");
}
