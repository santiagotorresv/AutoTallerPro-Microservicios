namespace AutoTallerPro.Reportes.Domain;

public enum EstadoComprobante
{
    Pendiente,
    Generado,
    Fallido
}

public sealed record ActorReporte(string Emisor, string Sujeto, string? Nombre)
{
    public bool EsValido => !string.IsNullOrWhiteSpace(Emisor) && !string.IsNullOrWhiteSpace(Sujeto);
}

public sealed record LineaComprobante(
    Guid ServicioId,
    string Nombre,
    string? Categoria,
    int Cantidad,
    decimal PrecioUnitario,
    decimal Importe);

public sealed record DatosComprobante(
    Guid OrdenId,
    string? ClienteNombre,
    string? Placa,
    string? MecanicoNombre,
    DateTimeOffset FechaCreacion,
    decimal Subtotal,
    decimal Impuesto,
    decimal Total,
    IReadOnlyList<LineaComprobante> Lineas,
    ActorReporte ActorConfirmacion,
    Guid CorrelacionId)
{
    public bool EsValido =>
        OrdenId != Guid.Empty
        && CorrelacionId != Guid.Empty
        && ActorConfirmacion is { } actor && actor.EsValido
        && Lineas is { Count: > 0 }
        && Lineas.All(x => x is not null && x.ServicioId != Guid.Empty && !string.IsNullOrWhiteSpace(x.Nombre)
            && x.Cantidad > 0 && x.PrecioUnitario >= 0 && x.Importe >= 0)
        && Subtotal >= 0 && Impuesto >= 0 && Total >= 0
        && Total == Subtotal + Impuesto;
}

public sealed record ComprobanteOrden(
    Guid OrdenId,
    EstadoComprobante Estado,
    byte[]? Pdf,
    DateTimeOffset? GeneradoEn,
    ActorReporte? GeneradoPor,
    Guid CorrelacionId,
    int Intentos,
    string? UltimoError);
