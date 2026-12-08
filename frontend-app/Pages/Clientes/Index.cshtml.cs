using AutoTallerPro.Frontend.GrupoUno;
using Microsoft.AspNetCore.Mvc;
namespace AutoTallerPro.Frontend.Pages.Clientes;
public sealed class IndexModel(IConfiguration configuracion) : ListaModel<ClienteInput>(configuracion, "api/clientes-vehiculos/clientes")
{
    [BindProperty(SupportsGet = true)] public string? ClienteSeleccionadoId { get; set; }
    protected override string RutaConsulta => Guid.TryParse(ClienteSeleccionadoId, out var id)
        ? "api/clientes-vehiculos/clientes/" + id.ToString("D") : base.RutaConsulta;
    protected override bool ConsultaIndividual => Guid.TryParse(ClienteSeleccionadoId, out _);
    public async Task<IActionResult> OnGetSugerenciasAsync(string? termino)
    {
        Response.Headers.CacheControl = "no-store";
        if (termino?.Trim().Length is not >= 2) return new JsonResult(Array.Empty<object>());
        var resultado = await new ClienteGateway(Configuracion, HttpContext).EnviarAsync<List<ClienteInput>>(HttpMethod.Get,
            "api/clientes-vehiculos/clientes?buscar=" + Uri.EscapeDataString(termino.Trim()));
        if (!resultado.Exito) return StatusCode(503, new { mensaje = resultado.Error });
        return new JsonResult((resultado.Valor ?? []).OrderBy(c => c.Nombre, Alfabetico.Comparador).Take(10).Select(c => new { id = c.Id, textoPrincipal = c.Nombre, textoSecundario = $"CI/NIT: {c.Documento} · {c.Telefono}" }));
    }
}
