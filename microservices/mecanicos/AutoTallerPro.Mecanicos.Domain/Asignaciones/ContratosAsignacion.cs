using AutoTallerPro.Mecanicos.Domain.Resultados;
namespace AutoTallerPro.Mecanicos.Domain.Asignaciones;

public sealed record ContextoAsignacion(Guid MessageId, Guid OrdenId, Guid AsignacionId, Guid OperacionId,
    Guid CorrelationId, IdentidadAuditoria Actor, string? MecanicoId = null, int Version = 1)
{
    public bool EsValido =>
        MessageId != Guid.Empty && OrdenId != Guid.Empty && AsignacionId != Guid.Empty &&
        OperacionId != Guid.Empty && CorrelationId != Guid.Empty && Version == 1 &&
        Actor is not null && !string.IsNullOrWhiteSpace(Actor.Sujeto) && Actor.Sujeto.Length <= 255 &&
        Uri.TryCreate(Actor.Emisor, UriKind.Absolute, out var emisor) && emisor.Scheme is "http" or "https" &&
        (MecanicoId is null || Mecanico.IdValido(MecanicoId));
}

public sealed record SolicitudAsignacion(ContextoAsignacion Contexto)
{
    public Resultado<bool> Validar()
    {
        if (Contexto is null || !Contexto.EsValido)
            return Resultado<bool>.Fallo("asignacion.contexto", "El contexto de la asignación es inválido.");
        if (!Mecanico.IdValido(Contexto.MecanicoId))
            return Resultado<bool>.Fallo("asignacion.mecanico", "El identificador del mecánico debe tener 24 caracteres hexadecimales.");
        return Resultado<bool>.Exito(true);
    }
}

public sealed record ComprobanteAsignacion(Guid OrdenId, Guid AsignacionId, string? MecanicoId, EstadoAsignacion Estado);

public sealed record RespuestaAsignacionPersistida(bool EsExitoso, ComprobanteAsignacion? Valor, Error? Error)
{
    public static RespuestaAsignacionPersistida Exito(ComprobanteAsignacion valor) => new(true, valor, null);
    public static RespuestaAsignacionPersistida Fallo(Error error) => new(false, null, error);
    public static RespuestaAsignacionPersistida De(Resultado<ComprobanteAsignacion> resultado)
        => new(resultado.EsExitoso, resultado.EsExitoso ? resultado.Valor : null, resultado.Error);
    public Resultado<ComprobanteAsignacion> ComoResultado() => EsExitoso
        ? Resultado<ComprobanteAsignacion>.Exito(Valor!) : Resultado<ComprobanteAsignacion>.Fallo(Error!);
}

public sealed record ResultadoMensajeAsignacion(Guid EventoId, string Operacion, ContextoAsignacion Contexto,
    RespuestaAsignacionPersistida Resultado, DateTimeOffset FechaUtc);
