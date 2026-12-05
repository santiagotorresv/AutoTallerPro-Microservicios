using AutoTallerPro.Servicios.Application.Puertos;
using AutoTallerPro.Servicios.Domain.Reservas;
using AutoTallerPro.Servicios.Domain.Resultados;
namespace AutoTallerPro.Servicios.Application.CasosDeUso;

public sealed class ReservaServiciosServicio(IReservasServicios reservas)
{
    public Task<Resultado<ComprobanteReserva>> ReservarAsync(SolicitudReserva solicitud, CancellationToken ct)
    {
        if (solicitud is null)
            return Task.FromResult(Resultado<ComprobanteReserva>.Fallo("reserva.solicitud", "La solicitud es obligatoria."));
        var validacion = solicitud.Validar();
        return validacion.EsExitoso ? reservas.ReservarAsync(solicitud, ct)
            : Task.FromResult(Resultado<ComprobanteReserva>.Fallo(validacion.Error!));
    }
    public Task<Resultado<ComprobanteReserva>> LiberarAsync(ContextoReserva contexto, CancellationToken ct)
        => contexto is not null && contexto.EsValido ? reservas.LiberarAsync(contexto, ct)
            : Task.FromResult(Resultado<ComprobanteReserva>.Fallo("reserva.contexto", "La operación requiere identidad, versión e identificadores válidos."));
}
