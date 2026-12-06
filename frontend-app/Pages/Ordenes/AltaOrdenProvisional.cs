using System.Text.Json.Serialization;

namespace AutoTallerPro.Frontend.Pages.Ordenes;

internal sealed record SolicitudAltaOrdenProvisional(Guid ClienteId, Guid VehiculoId, string MecanicoId,
    IReadOnlyList<LineaAltaOrdenProvisional> Lineas);

internal sealed record LineaAltaOrdenProvisional(Guid ServicioId, int Cantidad);

internal sealed record RespuestaAltaOrdenProvisional([property: JsonRequired] Guid OrdenId,
    [property: JsonRequired] string Estado)
{
    internal EstadoOrden EstadoOrden => Enum.GetNames<EstadoOrden>().Contains(Estado, StringComparer.OrdinalIgnoreCase)
        ? Enum.Parse<EstadoOrden>(Estado, ignoreCase: true)
        : EstadoOrden.Desconocido;
}
