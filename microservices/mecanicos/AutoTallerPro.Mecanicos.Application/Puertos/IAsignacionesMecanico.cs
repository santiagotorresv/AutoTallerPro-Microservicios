using AutoTallerPro.Mecanicos.Domain.Asignaciones;
using AutoTallerPro.Mecanicos.Domain.Resultados;
namespace AutoTallerPro.Mecanicos.Application.Puertos;

public interface IAsignacionesMecanico
{
    Task<Resultado<ComprobanteAsignacion>> AsignarAsync(SolicitudAsignacion solicitud, CancellationToken ct);
    Task<Resultado<ComprobanteAsignacion>> LiberarAsync(ContextoAsignacion contexto, CancellationToken ct);
}
