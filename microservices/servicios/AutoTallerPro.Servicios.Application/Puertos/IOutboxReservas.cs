using AutoTallerPro.Servicios.Domain.Reservas;
namespace AutoTallerPro.Servicios.Application.Puertos;

public sealed record EntregaOutboxReserva(ResultadoMensajeReserva Mensaje, Guid Arrendamiento);
public interface IOutboxReservas
{
    Task<EntregaOutboxReserva?> TomarAsync(CancellationToken ct);
    Task<bool> ConfirmarAsync(EntregaOutboxReserva entrega, CancellationToken ct);
    Task PosponerAsync(EntregaOutboxReserva entrega, CancellationToken ct);
}
public interface IPublicadorResultadoReserva
{
    // Solo completa tras confirmar publicación y enrutamiento (sin Basic.Return). P6 implementa el transporte y las routing keys.
    Task PublicarConfirmadoAsync(ResultadoMensajeReserva mensaje, CancellationToken ct);
}
