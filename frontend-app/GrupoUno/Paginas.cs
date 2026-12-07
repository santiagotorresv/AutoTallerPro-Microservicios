using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace AutoTallerPro.Frontend.GrupoUno;

public abstract class ListaModel<T>(IConfiguration configuracion, string ruta) : PageModel
{
    protected IConfiguration Configuracion => configuracion;
    public IReadOnlyList<T> Registros { get; private set; } = [];
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }
    [BindProperty(SupportsGet = true)] public string? Ordenar { get; set; }
    [BindProperty(SupportsGet = true)] public bool Descendente { get; set; }
    public string? Error { get; private set; }
    protected virtual Task CargarRelacionesAsync() => Task.CompletedTask;
    protected virtual string RutaConsulta => ruta + "?buscar=" + Uri.EscapeDataString(Buscar ?? "") + "&ordenar=" + Uri.EscapeDataString(Ordenar ?? "") + "&descendente=" + Descendente.ToString().ToLowerInvariant();
    protected virtual bool ConsultaIndividual => false;
    public async Task OnGetAsync()
    {
        if (ConsultaIndividual)
        {
            var unico = await new ClienteGateway(configuracion, HttpContext).EnviarAsync<T>(HttpMethod.Get, RutaConsulta);
            if (unico.Exito && unico.Valor is not null) Registros = [unico.Valor];
            else Error = unico.Error;
            return;
        }
        var url = RutaConsulta;
        var resultado = await new ClienteGateway(configuracion, HttpContext).EnviarAsync<List<T>>(HttpMethod.Get, url);
        if (resultado.Exito)
        {
            Registros = resultado.Valor ?? [];
            if (Registros.Count > 0) await CargarRelacionesAsync();
        }
        else Error = resultado.Error;
    }
}
public abstract class FormularioModel<T>(IConfiguration configuracion, string ruta) : PageModel where T : new()
{
    protected IConfiguration Configuracion => configuracion;
    [BindProperty] public T Input { get; set; } = new();
    public string? Error { get; private set; }
    protected virtual Task CargarOpcionesAsync() => Task.CompletedTask;
    public virtual async Task<IActionResult> OnGetAsync(string? id)
    {
        if (id is not null)
        {
            var resultado = await new ClienteGateway(configuracion, HttpContext).EnviarAsync<T>(HttpMethod.Get, ruta + "/" + Uri.EscapeDataString(id));
            if (resultado.Exito && resultado.Valor is not null) Input = resultado.Valor;
            else Error = resultado.Error;
        }
        await CargarOpcionesAsync();
        return Page();
    }
    protected virtual Task AntesDeGuardarAsync() => Task.CompletedTask;
    protected virtual IActionResult Guardado(T registro) => RedirectToPage("./Index");
    public async Task<IActionResult> OnPostAsync(string? id)
    {
        await AntesDeGuardarAsync();
        if (ModelState.IsValid)
        {
            var resultado = await new ClienteGateway(configuracion, HttpContext).EnviarAsync<T>(id is null ? HttpMethod.Post : HttpMethod.Put,
                ruta + (id is null ? "" : "/" + Uri.EscapeDataString(id)), Input);
            if (resultado.Exito) { TempData["GrupoUnoMensaje"] = "Los datos se guardaron correctamente."; return Guardado(resultado.Valor!); }
            Error = resultado.Error;
        }
        await CargarOpcionesAsync(); return Page();
    }
}
public abstract class EliminarModel<T>(IConfiguration configuracion, string ruta) : PageModel
{
    public T? Registro { get; private set; }
    public string? Error { get; private set; }
    public async Task OnGetAsync(string id)
    {
        var resultado = await new ClienteGateway(configuracion, HttpContext).EnviarAsync<T>(HttpMethod.Get, ruta + "/" + Uri.EscapeDataString(id));
        Registro = resultado.Valor; Error = resultado.Error;
    }
    public async Task<IActionResult> OnPostAsync(string id)
    {
        var resultado = await new ClienteGateway(configuracion, HttpContext).EnviarAsync<bool>(HttpMethod.Delete, ruta + "/" + Uri.EscapeDataString(id));
        if (resultado.Exito) { TempData["GrupoUnoMensaje"] = "El registro se eliminó correctamente."; return RedirectToPage("./Index"); }
        var consulta = await new ClienteGateway(configuracion, HttpContext).EnviarAsync<T>(HttpMethod.Get, ruta + "/" + Uri.EscapeDataString(id));
        Registro = consulta.Valor;
        Error = resultado.Error;
        return Page();
    }
}
