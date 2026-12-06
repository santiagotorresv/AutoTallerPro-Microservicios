using AutoTallerPro.Mecanicos.Domain.Asignaciones;
namespace AutoTallerPro.Mecanicos.Application.Puertos;

public sealed record EntregaOutboxAsignacion(ResultadoMensajeAsignacion Mensaje, Guid Arrendamiento);
public interface IOutboxAsignaciones
{
    Task<EntregaOutboxAsignacion?> TomarAsync(CancellationToken ct);
    Task<bool> ConfirmarAsync(EntregaOutboxAsignacion entrega, CancellationToken ct);
    Task PosponerAsync(EntregaOutboxAsignacion entrega, CancellationToken ct);
}
public interface IPublicadorResultadoAsignacion
{
    Task PublicarConfirmadoAsync(ResultadoMensajeAsignacion mensaje, CancellationToken ct);
}
