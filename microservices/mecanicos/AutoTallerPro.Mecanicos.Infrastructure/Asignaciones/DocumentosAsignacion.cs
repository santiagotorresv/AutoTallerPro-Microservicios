using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using AutoTallerPro.Mecanicos.Domain;
using AutoTallerPro.Mecanicos.Domain.Asignaciones;
namespace AutoTallerPro.Mecanicos.Infrastructure.Asignaciones;

[BsonIgnoreExtraElements]
internal sealed class AsignacionMecanicoDocumento
{
    [BsonId] public string Id { get; set; } = "";
    [BsonElement("ordenId")] public string OrdenId { get; set; } = "";
    [BsonElement("mecanicoId")] public string? MecanicoId { get; set; }
    [BsonElement("estado")] public string Estado { get; set; } = "Asignada";
    [BsonElement("fechaAsignacion")] public DateTime FechaAsignacion { get; set; }
    [BsonElement("fechaActualizacion")] public DateTime FechaActualizacion { get; set; }
    [BsonElement("fechaLiberacion")] public DateTime? FechaLiberacion { get; set; }
    [BsonElement("actorAsignacion")] public IdentidadAuditoria? ActorAsignacion { get; set; }
    [BsonElement("actorLiberacion")] public IdentidadAuditoria? ActorLiberacion { get; set; }
    [BsonElement("versionEsquema")] public int VersionEsquema { get; set; } = 1;

    internal AsignacionMecanico Entidad() => AsignacionMecanico.Restaurar(Guid.Parse(Id), Guid.Parse(OrdenId), MecanicoId,
        Estado == "Asignada" ? EstadoAsignacion.Asignada : EstadoAsignacion.Liberada,
        Utc(FechaAsignacion), Utc(FechaActualizacion), FechaLiberacion is null ? null : Utc(FechaLiberacion.Value),
        ActorAsignacion, ActorLiberacion);

    internal static AsignacionMecanicoDocumento Desde(AsignacionMecanico entidad) => new()
    {
        Id = entidad.AsignacionId.ToString("D"), OrdenId = entidad.OrdenId.ToString("D"), MecanicoId = entidad.MecanicoId,
        Estado = entidad.Estado == EstadoAsignacion.Asignada ? "Asignada" : "Liberada",
        FechaAsignacion = entidad.FechaAsignacion.UtcDateTime, FechaActualizacion = entidad.FechaActualizacion.UtcDateTime,
        FechaLiberacion = entidad.FechaLiberacion?.UtcDateTime, ActorAsignacion = entidad.ActorAsignacion, ActorLiberacion = entidad.ActorLiberacion
    };

    private static DateTimeOffset Utc(DateTime fecha) => new(DateTime.SpecifyKind(fecha, DateTimeKind.Utc));
}

[BsonIgnoreExtraElements]
internal sealed class MensajeAsignacionDocumento
{
    [BsonId] public string Id { get; set; } = "";
    [BsonElement("huella")] public string Huella { get; set; } = "";
    [BsonElement("operacion")] public string Operacion { get; set; } = "";
    [BsonElement("ordenId")] public string OrdenId { get; set; } = "";
    [BsonElement("evento")] public string Evento { get; set; } = "";
    [BsonElement("procesadoUtc")] public DateTime ProcesadoUtc { get; set; }
}

[BsonIgnoreExtraElements]
internal sealed class OutboxAsignacionDocumento
{
    [BsonId] public string Id { get; set; } = "";
    [BsonElement("ordenId")] public string OrdenId { get; set; } = "";
    [BsonElement("operacion")] public string Operacion { get; set; } = "";
    [BsonElement("evento")] public string Evento { get; set; } = "";
    [BsonElement("creadoUtc")] public DateTime CreadoUtc { get; set; }
    [BsonElement("disponibleUtc")] public DateTime DisponibleUtc { get; set; }
    [BsonElement("intentos")] public int Intentos { get; set; }
    [BsonElement("arrendamiento"), BsonRepresentation(BsonType.String)] public Guid? Arrendamiento { get; set; }
    [BsonElement("publicadoUtc")] public DateTime? PublicadoUtc { get; set; }
}

[BsonIgnoreExtraElements]
internal sealed class AuditoriaAsignacionDocumento
{
    [BsonId] public string Id { get; set; } = "";
    [BsonElement("ordenId")] public string OrdenId { get; set; } = "";
    [BsonElement("asignacionId")] public string AsignacionId { get; set; } = "";
    [BsonElement("mecanicoId")] public string? MecanicoId { get; set; }
    [BsonElement("messageId")] public string MessageId { get; set; } = "";
    [BsonElement("operacionId")] public string OperacionId { get; set; } = "";
    [BsonElement("correlationId")] public string CorrelationId { get; set; } = "";
    [BsonElement("actorEmisor")] public string ActorEmisor { get; set; } = "";
    [BsonElement("actorSujeto")] public string ActorSujeto { get; set; } = "";
    [BsonElement("operacion")] public string Operacion { get; set; } = "";
    [BsonElement("resultado")] public string Resultado { get; set; } = "";
    [BsonElement("fechaUtc")] public DateTime FechaUtc { get; set; }
}
