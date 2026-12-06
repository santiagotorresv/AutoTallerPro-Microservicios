using System.Security.Claims;
using Microsoft.Extensions.Caching.Memory;

namespace AutoTallerPro.Frontend.Pages.Ordenes;

public sealed class BorradoresOrden(IMemoryCache memoria)
{
    private static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(45);
    private readonly object sincronizacion = new();
    private sealed record Actor(string Emisor, string Sujeto);
    private sealed record Entrada(Actor Actor, BorradorOrden Borrador);

    public Guid? Guardar(ClaimsPrincipal principal, OrdenFormViewModel formulario, int scrollY, string? aviso = null)
    {
        if (Identificar(principal) is not { } actor) return null;

        var id = Guid.NewGuid();
        memoria.Set(id, new Entrada(actor, Capturar(formulario, scrollY, aviso)), Vigencia);
        return id;
    }

    internal (Guid BorradorId, bool Iniciado)? IniciarEnvio(ClaimsPrincipal principal, Guid intento, Guid? existente,
        OrdenFormViewModel formulario, int scrollY)
    {
        if (Identificar(principal) is not { } actor) return null;

        lock (sincronizacion)
        {
            var clave = (actor, intento);
            if (memoria.TryGetValue<Guid>(clave, out var previo)) return (previo, false);
            if (existente is { } borradorId)
            {
                if (Obtener(principal, borradorId) is not { } borrador) return null;
                if (borrador.EnvioBloqueado) return (borradorId, false);
            }

            var id = existente ?? Guid.NewGuid();
            var captura = Capturar(formulario, scrollY, "El borrador se conservó. Consulta Órdenes antes de volver a enviar si todavía no hay un resultado.") with
            {
                EnvioBloqueado = true
            };
            memoria.Set(id, new Entrada(actor, captura), Vigencia);
            memoria.Set(clave, id, Vigencia);
            return (id, true);
        }
    }

    internal void RegistrarResultado(ClaimsPrincipal principal, Guid id, string? aviso, bool bloqueado,
        RespuestaAltaOrdenProvisional? orden = null)
    {
        if (Identificar(principal) is not { } actor || Obtener(principal, id) is not { } borrador) return;

        memoria.Set(id, new Entrada(actor, borrador with
        {
            Aviso = aviso, EnvioBloqueado = bloqueado, OrdenId = orden?.OrdenId, EstadoInicial = orden?.EstadoOrden
        }), Vigencia);
    }

    public BorradorOrden? Obtener(ClaimsPrincipal principal, Guid id) =>
        Identificar(principal) is { } actor && memoria.TryGetValue<Entrada>(id, out var entrada) && entrada?.Actor == actor
            ? entrada.Borrador : null;

    private static BorradorOrden Capturar(OrdenFormViewModel formulario, int scrollY, string? aviso) =>
        new(formulario.VehiculoId, formulario.MecanicoId, formulario.ServicioPendienteId, formulario.Lineas.ToArray(), scrollY, aviso);

    private static Actor? Identificar(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;

        var emisor = principal.FindFirstValue("iss");
        var sujeto = principal.FindFirstValue("sub");
        return string.IsNullOrWhiteSpace(emisor) || string.IsNullOrWhiteSpace(sujeto) ? null : new(emisor, sujeto);
    }
}

public sealed record BorradorOrden(Guid? VehiculoId, string? MecanicoId, Guid? ServicioPendienteId, IReadOnlyList<LineaOrdenFormViewModel> Lineas,
    int ScrollY, string? Aviso)
{
    internal bool EnvioBloqueado { get; init; }
    internal Guid? OrdenId { get; init; }
    internal EstadoOrden? EstadoInicial { get; init; }

    public OrdenFormViewModel Recuperar() =>
        new()
        {
            VehiculoId = VehiculoId, MecanicoId = MecanicoId,
            ServicioPendienteId = ServicioPendienteId, Lineas = Lineas.ToList()
        };
}
