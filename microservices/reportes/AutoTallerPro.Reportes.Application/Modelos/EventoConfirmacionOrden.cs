using AutoTallerPro.Reportes.Domain;

namespace AutoTallerPro.Reportes.Application.Modelos;

public sealed record DatosOrdenConfirmada(
    string? ClienteNombre,
    string? Placa,
    string? MecanicoNombre,
    DateTimeOffset FechaCreacion,
    decimal Subtotal,
    decimal Impuesto,
    decimal Total,
    IReadOnlyList<LineaComprobante> Lineas)
{
    public bool EsValido =>
        Lineas is { Count: > 0 }
        && Lineas.All(x => x is not null && x.ServicioId != Guid.Empty && !string.IsNullOrWhiteSpace(x.Nombre)
            && x.Cantidad > 0 && x.PrecioUnitario >= 0 && x.Importe >= 0)
        && Subtotal >= 0 && Impuesto >= 0 && Total >= 0
        && Total == Subtotal + Impuesto;
}

public sealed record EventoConfirmacionOrden(
    Guid MessageId,
    string Tipo,
    int Version,
    DateTimeOffset OcurridoEn,
    string Huella,
    Guid CorrelationId,
    Guid OrdenId,
    ActorReporte Actor,
    DatosOrdenConfirmada Datos)
{
    public const string TipoEsperado = "evt.ot.confirmada";
    public const int VersionEsperada = 1;

    public bool EsValido =>
        MessageId != Guid.Empty
        && string.Equals(Tipo, TipoEsperado, StringComparison.Ordinal)
        && Version == VersionEsperada
        && !string.IsNullOrWhiteSpace(Huella)
        && CorrelationId != Guid.Empty
        && OrdenId != Guid.Empty
        && Actor is { } actor && actor.EsValido
        && Datos is not null && Datos.EsValido;

    public DatosComprobante Comprobante() => new(OrdenId, Datos.ClienteNombre, Datos.Placa, Datos.MecanicoNombre,
        Datos.FechaCreacion, Datos.Subtotal, Datos.Impuesto, Datos.Total, Datos.Lineas, Actor, CorrelationId);
}
