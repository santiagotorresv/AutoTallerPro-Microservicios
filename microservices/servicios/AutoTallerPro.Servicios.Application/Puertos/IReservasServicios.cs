using AutoTallerPro.Servicios.Domain.Reservas;
using AutoTallerPro.Servicios.Domain.Resultados;
namespace AutoTallerPro.Servicios.Application.Puertos;

public interface IReservasServicios
{
    Task<Resultado<ComprobanteReserva>> ReservarAsync(SolicitudReserva solicitud, CancellationToken ct);
    Task<Resultado<ComprobanteReserva>> LiberarAsync(ContextoReserva contexto, CancellationToken ct);
}
