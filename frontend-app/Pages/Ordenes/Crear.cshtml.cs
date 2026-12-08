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
public sealed class CrearModel(IConfiguration configuracion, BorradoresOrden borradores, ClienteOrdenes ordenes) : PageModel
{
    [BindProperty]
    public OrdenFormViewModel Formulario { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public Guid? BorradorId { get; set; }

    [BindProperty]
    public int ScrollY { get; set; }

    [BindProperty]
    public bool Confirmado { get; set; }

    [BindProperty]
    public Guid? IntentoId { get; set; }

    public string? Placa { get; private set; }
    public string? DetalleVehiculo { get; private set; }
    public string? NombreMecanico { get; private set; }
    public string? Especialidad { get; private set; }
    public LineaServicioMostrada? ServicioPendiente { get; private set; }
    public IReadOnlyList<LineaServicioMostrada> ServiciosSeleccionados { get; private set; } = [];
    public decimal? TotalEstimado => ServiciosSeleccionados.Any(linea => linea.Importe is null)
        ? null : ServiciosSeleccionados.Sum(linea => linea.Importe ?? 0);
    public DateOnly FechaOrden => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-4)).DateTime);
    public string? Aviso { get; private set; }
    public bool CreacionHabilitada => ordenes.CreacionHabilitada;
    public bool EnvioBloqueado { get; private set; }
    private Guid? ClienteId { get; set; }
    public static CultureInfo Cultura { get; } = CultureInfo.GetCultureInfo("es-BO");

    private CatalogosOrden Catalogos => new(new ClienteGateway(configuracion, HttpContext));

    public async Task<IActionResult> OnGetAsync()
    {
        if (!ModelState.IsValid) return BadRequest();
        IntentoId = Guid.NewGuid();
        if (BorradorId is not { } id) return Page();
        if (borradores.Obtener(User, id) is not { } borrador) return NotFound();
        if (borrador.EnvioBloqueado && borrador.OrdenId is { } ordenId)
            return RedirectToPage("./Progreso", new { id = ordenId, borradorId = id });

        Formulario = borrador.Recuperar();
        ScrollY = borrador.ScrollY;
        Aviso = borrador.Aviso;
        EnvioBloqueado = borrador.EnvioBloqueado;
        await CargarAsync();
        return Page();
    }

    public async Task<IActionResult> OnGetSugerenciasVehiculosAsync(string? termino)
    {
        if (termino?.Trim().Length is not >= 2) return new JsonResult(Array.Empty<object>());

        var resultado = await Catalogos.VehiculosAsync(termino);
        if (!resultado.Exito) return StatusCode(StatusCodes.Status503ServiceUnavailable);

        return new JsonResult((resultado.Valor ?? []).Where(x => x.Activo).OrderBy(x => x.Placa, Alfabetico.Comparador).Take(10)
            .Select(x => new { id = x.Id, textoPrincipal = x.Placa, textoSecundario = x.Descripcion }));
    }

    public async Task<IActionResult> OnGetVehiculoSeleccionadoAsync(Guid id)
    {
        if (id == Guid.Empty) return BadRequest();
        var vehiculo = await Catalogos.VehiculoAsync(id);
        if (!vehiculo.Exito || vehiculo.Valor is not { Activo: true } datos) return NotFound();

        var propietario = await Catalogos.PropietarioAsync(datos.ClienteId);
        if (propietario.Valor is not { Activo: true } cliente) return NotFound();

        return new JsonResult(new { id = datos.Id, clienteId = datos.ClienteId, placa = datos.Placa, detalle = $"{datos.Descripcion} · {cliente.Nombre}" });
    }

    public async Task<IActionResult> OnGetSugerenciasServiciosAsync(string? termino)
    {
        var servicios = Catalogos.ServiciosAsync(termino);
        var categorias = Catalogos.CategoriasAsync();
        await Task.WhenAll(servicios, categorias);
        if (!servicios.Result.Exito || !categorias.Result.Exito) return StatusCode(StatusCodes.Status503ServiceUnavailable);

        var nombres = (categorias.Result.Valor ?? []).ToDictionary(x => x.Id, x => x.Nombre);
        return new JsonResult((servicios.Result.Valor ?? []).Where(x => x.Activo).OrderBy(x => x.Nombre, Alfabetico.Comparador).Take(30).Select(x => new
        {
            id = x.Id,
            textoPrincipal = x.Nombre,
            textoSecundario = $"{nombres.GetValueOrDefault(x.CategoriaServicioId, "Sin categoría")} · Bs. {x.PrecioBase.ToString("N2", Cultura)}"
                + (x.DuracionEstimada is { } minutos ? $" · {minutos} min" : ""),
            precioUnitario = x.PrecioBase,
            categoria = nombres.GetValueOrDefault(x.CategoriaServicioId, "Sin categoría")
        }));
    }

    public async Task<IActionResult> OnGetSugerenciasMecanicosAsync(string? termino)
    {
        var resultado = await Catalogos.MecanicosAsync(termino);
        if (!resultado.Exito) return StatusCode(StatusCodes.Status503ServiceUnavailable);

        return new JsonResult((resultado.Valor ?? []).Where(x => x.Activo).OrderBy(x => x.NombreCompleto, Alfabetico.Comparador).Take(30).Select(x => new
        {
            id = x.Id, textoPrincipal = x.NombreCompleto, textoSecundario = x.Especialidad
        }));
    }

    public async Task<IActionResult> OnPostNuevoVehiculoAsync()
    {
        if (!PuedeLeerBorrador()) return NotFound();
        if (BorradorId is { } idActual && borradores.Obtener(User, idActual)?.EnvioBloqueado == true)
            return StatusCode(StatusCodes.Status409Conflict);
        ValidarLineas(obligatorias: false);
        if (!ModelState.IsValid)
        {
            await CargarAsync();
            return Page();
        }

        return borradores.Guardar(User, Formulario, ScrollY) is { } id
            ? RedirectToPage("./Vehiculo", new { borradorId = id })
            : Forbid();
    }

    public async Task<IActionResult> OnPostGuardarAsync()
    {
        if (!PuedeLeerBorrador()) return NotFound();
        if (BorradorId is { } existente && borradores.Obtener(User, existente)?.EnvioBloqueado == true)
            return RedirectToPage("./Crear", new { borradorId = existente });

        var creacionHabilitada = CreacionHabilitada;
        if (!Confirmado) ModelState.AddModelError("", "Revisa y confirma el borrador antes de continuar.");
        if (creacionHabilitada && (IntentoId is null || IntentoId == Guid.Empty))
        {
            ModelState.Remove(nameof(IntentoId));
            IntentoId = Guid.NewGuid();
            ModelState.AddModelError("", "Vuelve a confirmar el borrador para iniciar el envío.");
        }
        ValidarLineas(obligatorias: true);
        await CargarAsync();

        if (Placa is null || ClienteId is null)
            ModelState.AddModelError("Formulario.VehiculoId", "Selecciona un vehículo activo con propietario activo.");
        if (NombreMecanico is null)
            ModelState.AddModelError("Formulario.MecanicoId", "Selecciona un mecánico activo.");
        if (ServiciosSeleccionados.Any(x => x.PrecioUnitario is null))
            ModelState.AddModelError("Formulario.Lineas", "Revisa los servicios que ya no están activos o no se pudieron consultar.");
        if (!ModelState.IsValid) return Page();

        if (creacionHabilitada)
        {
            var solicitud = new SolicitudAltaOrdenProvisional(ClienteId!.Value, Formulario.VehiculoId!.Value, Formulario.MecanicoId!,
                Formulario.Lineas.Select(linea => new LineaAltaOrdenProvisional(linea.ServicioId, linea.Cantidad!.Value)).ToArray());
            return await EnviarAsync(solicitud, IntentoId!.Value);
        }

        const string aviso = "El borrador se conservó. El envío de órdenes todavía no está disponible.";
        if (borradores.Guardar(User, Formulario, ScrollY, aviso) is not { } id) return Forbid();
        return RedirectToPage("./Crear", new { borradorId = id });
    }

    private async Task<IActionResult> EnviarAsync(SolicitudAltaOrdenProvisional solicitud, Guid intento)
    {
        if (borradores.IniciarEnvio(User, intento, BorradorId, Formulario, ScrollY) is not { } envio) return Forbid();
        var borradorId = envio.BorradorId;
        if (!envio.Iniciado) return RedirectToPage("./Crear", new { borradorId });

        var respuesta = await ordenes.CrearAsync(solicitud, intento, HttpContext.RequestAborted);
        if (respuesta.Datos is { } orden)
        {
            var rechazada = orden.EstadoOrden == EstadoOrden.Rechazada;
            borradores.RegistrarResultado(User, borradorId, rechazada ? "La orden fue rechazada. Se conservó el borrador." : null,
                bloqueado: !rechazada, orden);
            return RedirectToPage("./Progreso", new { id = orden.OrdenId, borradorId });
        }

        var motivo = respuesta.Estado switch
        {
            HttpStatusCode.BadRequest => "El servicio indicó que los datos de la orden no son válidos.",
            HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity => "El servicio rechazó la solicitud de creación.",
            HttpStatusCode.Unauthorized => "Tu sesión ya no permite enviar la orden. Vuelve a iniciar sesión.",
            HttpStatusCode.Forbidden => "Tu cuenta no puede enviar esta orden.",
            _ => null
        };
        var aviso = motivo is null
            ? $"El servicio no está disponible o no confirmó el resultado del envío. Se conservó el borrador y se bloqueó su reenvío. Revisa el listado de órdenes y guarda la referencia de envío {intento:D}."
            : $"{motivo} Se conservó el borrador.";
        borradores.RegistrarResultado(User, borradorId, aviso, bloqueado: motivo is null);
        return RedirectToPage("./Crear", new { borradorId });
    }

    private bool PuedeLeerBorrador() => BorradorId is not { } id || borradores.Obtener(User, id) is not null;

    private void ValidarLineas(bool obligatorias)
    {
        if ((obligatorias && Formulario.Lineas.Count == 0) ||
            Formulario.Lineas.Any(x => x.ServicioId == Guid.Empty || x.Cantidad is null or < 1) ||
            Formulario.Lineas.Select(x => x.ServicioId).Distinct().Count() != Formulario.Lineas.Count)
        {
            ModelState.AddModelError("Formulario.Lineas", obligatorias
                ? "Agrega al menos un servicio y usa cantidades enteras positivas, sin repetir servicios."
                : "Corrige las cantidades de los servicios antes de continuar.");
        }
    }

    private async Task CargarAsync()
    {
        await Task.WhenAll(CargarVehiculoAsync(), CargarMecanicoAsync(), CargarServiciosAsync());
    }

    private async Task CargarVehiculoAsync()
    {
        if (Formulario.VehiculoId is not { } id || id == Guid.Empty) return;
        var resultado = await Catalogos.VehiculoAsync(id);
        if (resultado.Valor is not { Activo: true } vehiculo) return;
        Placa = vehiculo.Placa;
        var propietario = await Catalogos.PropietarioAsync(vehiculo.ClienteId);
        if (propietario.Valor is { Activo: true } cliente)
        {
            ClienteId = vehiculo.ClienteId;
            DetalleVehiculo = $"{vehiculo.Descripcion} · {cliente.Nombre}";
        }
    }

    private async Task CargarMecanicoAsync()
    {
        if (Formulario.MecanicoId is not { Length: 24 } id || !id.All(Uri.IsHexDigit)) return;
        var resultado = await Catalogos.MecanicoAsync(id);
        if (resultado.Valor is not { Activo: true } mecanico) return;
        NombreMecanico = mecanico.NombreCompleto;
        Especialidad = mecanico.Especialidad;
    }

    private async Task CargarServiciosAsync()
    {
        if (Formulario.Lineas.Count == 0 && Formulario.ServicioPendienteId is null) return;

        var servicios = Catalogos.ServiciosAsync(null);
        var categorias = Catalogos.CategoriasAsync();
        await Task.WhenAll(servicios, categorias);
        var disponibles = (servicios.Result.Valor ?? []).Where(x => x.Activo).ToDictionary(x => x.Id);
        var nombres = (categorias.Result.Valor ?? []).ToDictionary(x => x.Id, x => x.Nombre);
        if (Formulario.ServicioPendienteId is { } id && disponibles.TryGetValue(id, out var pendiente))
            ServicioPendiente = Mostrar(pendiente, 1);
        ServiciosSeleccionados = Formulario.Lineas.Where(x => x.ServicioId != Guid.Empty).DistinctBy(x => x.ServicioId)
            .Select(x => disponibles.TryGetValue(x.ServicioId, out var servicio)
                ? Mostrar(servicio, x.Cantidad ?? 0)
                : new LineaServicioMostrada(x.ServicioId, x.Cantidad ?? 0, "Servicio no disponible", null, "")).ToArray();

        LineaServicioMostrada Mostrar(ServicioCatalogo servicio, int cantidad) =>
            new(servicio.Id, cantidad, servicio.Nombre, servicio.PrecioBase, nombres.GetValueOrDefault(servicio.CategoriaServicioId, "Sin categoría"));
    }
}
