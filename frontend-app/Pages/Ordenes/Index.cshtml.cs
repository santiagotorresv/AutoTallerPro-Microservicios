using System.Globalization;
using System.Net;
using AutoTallerPro.Frontend.GrupoUno;
using AutoTallerPro.Frontend.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AutoTallerPro.Frontend.Pages.Ordenes;

[Authorize(Roles = SesionKeycloak.Administrador + "," + SesionKeycloak.Recepcionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(ClienteOrdenes ordenes, IConfiguration configuracion) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public EstadoOrden? Estado { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateOnly? Fecha { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? TerminoBusqueda { get; set; }

    [BindProperty(SupportsGet = true)]
    public Guid? OrdenSeleccionadaId { get; set; }

    public IReadOnlyList<OrdenMostrada> Ordenes { get; private set; } = [];
    public string? Aviso { get; private set; }
    public string? AvisoCatalogos { get; private set; }
    public string? ErrorConsulta { get; private set; }
    public bool TieneFiltros => Estado.HasValue || Fecha.HasValue || OrdenSeleccionadaId.HasValue || !string.IsNullOrWhiteSpace(TerminoBusqueda);
    public bool AnulacionDisponible => ordenes.AnulacionHabilitada;
    public string? FechaFiltro => Fecha?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private CatalogosOrden Catalogos => new(new ClienteGateway(configuracion, HttpContext));

    public async Task<IActionResult> OnGetAsync()
    {
        Aviso = TempData["OrdenesAviso"] as string;
        if (ModelState.IsValid) await CargarOrdenesAsync();
        return Page();
    }

    public async Task<IActionResult> OnGetSugerenciasAsync(string? termino)
    {
        if (!ModelState.IsValid) return BadRequest();
        if (termino?.Trim().Length is not >= 2) return new JsonResult(Array.Empty<object>());

        TerminoBusqueda = termino;
        OrdenSeleccionadaId = null;
        var estado = await CargarOrdenesAsync();
        if (ErrorConsulta is not null) return StatusCode(CodigoConsulta(estado, esDetalle: false));

        return new JsonResult(Ordenes.Take(10).Select(orden => new
        {
            id = orden.Cabecera.Id,
            textoPrincipal = orden.Vehiculo?.Placa ?? orden.Cabecera.Id.ToString("D"),
            textoSecundario = $"{PresentacionOrden.FechaBolivia(orden.Cabecera.FechaCreacion):dd/MM/yyyy} · {PresentacionOrden.Estado(orden.Cabecera.Estado).Texto}"
        }));
    }

    public async Task<IActionResult> OnGetDetalleAsync(Guid id)
    {
        if (!ModelState.IsValid || id == Guid.Empty) return BadRequest();

        var respuesta = await ordenes.DetalleAsync(id, HttpContext.RequestAborted);
        if (respuesta.Datos is not { } detalle) return StatusCode(CodigoConsulta(respuesta.Estado, esDetalle: true));
        var cabecera = detalle.Cabecera;
        var vehiculo = Catalogos.VehiculoAsync(cabecera.VehiculoId);
        var cliente = Catalogos.PropietarioAsync(cabecera.ClienteId);
        var mecanico = ConsultarMecanicoAsync(cabecera.MecanicoId);
        var servicios = ConsultarNombresServiciosAsync(detalle.Lineas);
        await Task.WhenAll(vehiculo, cliente, mecanico, servicios);

        return Partial("_DetalleOrden", new DetalleOrdenMostrado(
            new(cabecera, vehiculo.Result.Valor, cliente.Result.Valor, mecanico.Result), detalle.Lineas, servicios.Result));
    }

    public async Task<IActionResult> OnPostAnularAsync(Guid id, bool confirmado)
    {
        if (!User.IsInRole(SesionKeycloak.Administrador)) return StatusCode(StatusCodes.Status403Forbidden);
        if (!ModelState.IsValid || id == Guid.Empty || !confirmado) return BadRequest();

        if (!AnulacionDisponible)
        {
            TempData["OrdenesAviso"] = "La anulación de órdenes todavía no está disponible.";
            return RedirigirListado();
        }

        var estado = await ordenes.AnularAsync(id, HttpContext.RequestAborted);
        TempData["OrdenesAviso"] = estado switch
        {
            HttpStatusCode.Accepted => "La solicitud de anulación se aceptó. Refresca el listado para consultar su avance.",
            HttpStatusCode.OK or HttpStatusCode.NoContent => "El servicio recibió la solicitud. Consulta el estado actualizado de la orden.",
            HttpStatusCode.Conflict => "La orden cambió de estado o ya tiene una anulación en curso.",
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => "El servicio rechazó la solicitud de anulación.",
            HttpStatusCode.NotFound => "No se encontró la orden o la anulación todavía no está disponible.",
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Tu sesión venció o tu cuenta no puede anular órdenes.",
            _ => "No se pudo confirmar si se recibió la solicitud. Refresca el listado antes de volver a intentarlo."
        };
        return RedirigirListado();
    }

    private IActionResult RedirigirListado() =>
        RedirectToPage("./Index", new { Estado, Fecha = FechaFiltro, TerminoBusqueda, OrdenSeleccionadaId });

    private async Task<HttpStatusCode> CargarOrdenesAsync()
    {
        var respuesta = await ordenes.ListarAsync(HttpContext.RequestAborted);
        if (respuesta.Datos is not { } cabeceras)
        {
            ErrorConsulta = respuesta.Estado is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? "Tu sesión venció o tu cuenta no tiene permiso para consultar órdenes."
                : "La consulta de órdenes no está disponible. Intenta refrescar más tarde.";
            return respuesta.Estado;
        }

        if (cabeceras.Any(orden => orden is null || orden.Id == Guid.Empty))
        {
            ErrorConsulta = "El servicio devolvió órdenes sin una referencia válida.";
            return HttpStatusCode.BadGateway;
        }

        var candidatas = cabeceras.Where(orden => !Estado.HasValue || orden.Estado == Estado)
            .Where(orden => !Fecha.HasValue || DateOnly.FromDateTime(PresentacionOrden.FechaBolivia(orden.FechaCreacion).DateTime) == Fecha)
            .Where(orden => !OrdenSeleccionadaId.HasValue || orden.Id == OrdenSeleccionadaId)
            .OrderByDescending(orden => orden.FechaCreacion).ThenBy(orden => orden.Id).DistinctBy(orden => orden.Id).ToArray();
        if (candidatas.Length == 0) return HttpStatusCode.OK;

        var vehiculos = Catalogos.VehiculosAsync(null);
        var clientes = Catalogos.ClientesAsync();
        var mecanicos = Catalogos.MecanicosAsync(null);
        await Task.WhenAll(vehiculos, clientes, mecanicos);
        if (!vehiculos.Result.Exito)
            AvisoCatalogos = "El catálogo de vehículos no está disponible. La búsqueda por placa puede estar incompleta.";
        else if (!clientes.Result.Exito || !mecanicos.Result.Exito)
            AvisoCatalogos = "Algunos nombres de los catálogos no están disponibles.";
        var porVehiculo = (vehiculos.Result.Valor ?? []).ToDictionary(item => item.Id);
        var porCliente = (clientes.Result.Valor ?? []).ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
        var porMecanico = (mecanicos.Result.Valor ?? []).ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
        var termino = TerminoBusqueda?.Trim();

        Ordenes = candidatas.Select(orden => new OrdenMostrada(orden, porVehiculo.GetValueOrDefault(orden.VehiculoId),
                porCliente.GetValueOrDefault(orden.ClienteId.ToString("D")),
                orden.MecanicoId is { } id ? porMecanico.GetValueOrDefault(id)?.NombreCompleto : null))
            .Where(orden => OrdenSeleccionadaId.HasValue || string.IsNullOrEmpty(termino) ||
                orden.Cabecera.Id.ToString("D").Contains(termino, StringComparison.OrdinalIgnoreCase) ||
                orden.Vehiculo?.Placa.Contains(termino, StringComparison.OrdinalIgnoreCase) == true).ToArray();

        return HttpStatusCode.OK;
    }

    private async Task<string?> ConsultarMecanicoAsync(string? id) =>
        id is { Length: 24 } && id.All(Uri.IsHexDigit) ? (await Catalogos.MecanicoAsync(id)).Valor?.NombreCompleto : null;

    private async Task<IReadOnlyDictionary<Guid, string>> ConsultarNombresServiciosAsync(IReadOnlyList<LineaOrdenLectura> lineas) =>
        lineas.Count > 0 ? ((await Catalogos.ServiciosAsync(null)).Valor ?? []).ToDictionary(x => x.Id, x => x.Nombre)
            : new Dictionary<Guid, string>();

    private static int CodigoConsulta(HttpStatusCode estado, bool esDetalle) => estado switch
    {
        HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => (int)estado,
        HttpStatusCode.NotFound when esDetalle => StatusCodes.Status404NotFound,
        HttpStatusCode.BadGateway => StatusCodes.Status502BadGateway,
        _ => StatusCodes.Status503ServiceUnavailable
    };
}
