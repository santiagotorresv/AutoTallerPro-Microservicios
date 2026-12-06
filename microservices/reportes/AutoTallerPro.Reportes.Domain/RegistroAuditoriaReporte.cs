namespace AutoTallerPro.Reportes.Domain;

public sealed record RegistroAuditoriaReporte(
    ActorReporte Actor,
    string Operacion,
    string Entidad,
    Guid? EntidadId,
    DateTimeOffset FechaUtc,
    string Resultado,
    string? Codigo,
    Guid CorrelacionId);
