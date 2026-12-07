using AutoTallerPro.Mecanicos.Domain.Resultados;
namespace AutoTallerPro.Mecanicos.Domain.Asignaciones;

public enum EstadoAsignacion { Asignada, Liberada }

public sealed class AsignacionMecanico
{
    private AsignacionMecanico(Guid asignacionId, Guid ordenId, string? mecanicoId, EstadoAsignacion estado,
        DateTimeOffset fechaAsignacion, DateTimeOffset fechaActualizacion, DateTimeOffset? fechaLiberacion,
        IdentidadAuditoria? actorAsignacion, IdentidadAuditoria? actorLiberacion)
    {
        AsignacionId = asignacionId; OrdenId = ordenId; MecanicoId = mecanicoId; Estado = estado;
        FechaAsignacion = fechaAsignacion; FechaActualizacion = fechaActualizacion; FechaLiberacion = fechaLiberacion;
        ActorAsignacion = actorAsignacion; ActorLiberacion = actorLiberacion;
    }

    public Guid AsignacionId { get; }
    public Guid OrdenId { get; }
    public string? MecanicoId { get; }
    public EstadoAsignacion Estado { get; }
    public DateTimeOffset FechaAsignacion { get; }
    public DateTimeOffset FechaActualizacion { get; }
    public DateTimeOffset? FechaLiberacion { get; }
    public IdentidadAuditoria? ActorAsignacion { get; }
    public IdentidadAuditoria? ActorLiberacion { get; }
    public bool Activa => Estado == EstadoAsignacion.Asignada;

    public static Resultado<AsignacionMecanico> Crear(Guid asignacionId, Guid ordenId, string mecanicoId,
        IdentidadAuditoria? actor = null, DateTimeOffset? fecha = null)
    {
        if (asignacionId == Guid.Empty) return Resultado<AsignacionMecanico>.Fallo("asignacion.id", "El identificador de la asignación es obligatorio.");
        if (ordenId == Guid.Empty) return Resultado<AsignacionMecanico>.Fallo("asignacion.orden", "El identificador de la orden es obligatorio.");
        if (!Mecanico.IdValido(mecanicoId)) return Resultado<AsignacionMecanico>.Fallo("asignacion.mecanico", "El identificador del mecánico debe tener 24 caracteres hexadecimales.");
        var ahora = Normalizar(fecha);
        return Resultado<AsignacionMecanico>.Exito(new(asignacionId, ordenId, mecanicoId.ToLowerInvariant(), EstadoAsignacion.Asignada,
            ahora, ahora, null, actor, null));
    }

    public static AsignacionMecanico LiberadaAnticipada(Guid asignacionId, Guid ordenId, string? mecanicoId,
        IdentidadAuditoria? actor, DateTimeOffset fecha)
    {
        var normalizado = string.IsNullOrWhiteSpace(mecanicoId) ? null : mecanicoId.ToLowerInvariant();
        return new(asignacionId, ordenId, normalizado, EstadoAsignacion.Liberada, fecha, fecha, fecha, null, actor);
    }

    public Resultado<AsignacionMecanico> Liberar(IdentidadAuditoria? actor, DateTimeOffset? fecha = null)
    {
        if (!Activa) return Resultado<AsignacionMecanico>.Exito(this);
        var ahora = Normalizar(fecha);
        return Resultado<AsignacionMecanico>.Exito(new(AsignacionId, OrdenId, MecanicoId, EstadoAsignacion.Liberada,
            FechaAsignacion, ahora, ahora, ActorAsignacion, actor ?? ActorLiberacion));
    }

    public static AsignacionMecanico Restaurar(Guid asignacionId, Guid ordenId, string? mecanicoId, EstadoAsignacion estado,
        DateTimeOffset fechaAsignacion, DateTimeOffset fechaActualizacion, DateTimeOffset? fechaLiberacion,
        IdentidadAuditoria? actorAsignacion, IdentidadAuditoria? actorLiberacion)
        => new(asignacionId, ordenId, mecanicoId, estado, fechaAsignacion, fechaActualizacion, fechaLiberacion, actorAsignacion, actorLiberacion);

    private static DateTimeOffset Normalizar(DateTimeOffset? fecha) =>
        DateTimeOffset.FromUnixTimeMilliseconds((fecha ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds());
}
