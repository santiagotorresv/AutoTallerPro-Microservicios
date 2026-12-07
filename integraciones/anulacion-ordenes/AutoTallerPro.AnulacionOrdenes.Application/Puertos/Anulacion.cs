using AutoTallerPro.AnulacionOrdenes.Application.Modelos;
namespace AutoTallerPro.AnulacionOrdenes.Application.Puertos;

public interface IOrdenesAnulacion
{
    Task<OrdenAnulacion?> ObtenerAsync(Guid ordenId, CancellationToken ct);
    Task<bool> MarcarAnulandoAsync(Guid ordenId, string correlationId, CancellationToken ct);
    Task MarcarAnuladaAsync(Guid ordenId, string correlationId, CancellationToken ct);
    Task<bool> MarcarCompensandoAsync(Guid ordenId, string correlationId, CancellationToken ct);
    Task MarcarRechazadaAsync(Guid ordenId, string correlationId, CancellationToken ct);
}

public sealed record ConfirmacionLiberacion(string Recurso, Guid Referencia, bool Exitoso, string? Codigo = null, string? Mensaje = null);

public interface ICompensacionesSaga
{
    Task<ConfirmacionLiberacion> LiberarServiciosAsync(Guid ordenId, Guid? reservaId, string correlationId, CancellationToken ct);
    Task<ConfirmacionLiberacion> LiberarMecanicosAsync(Guid ordenId, Guid? asignacionId, string correlationId, CancellationToken ct);
}

public sealed record RegistroAnulacion(Guid OrdenId, string CorrelationId, string Operacion, string Resultado, ActorAnulacion Actor, DateTimeOffset FechaUtc);

public interface IBitacoraAnulacion
{
    Task RegistrarAsync(RegistroAnulacion registro, CancellationToken ct);
}
