using AutoTallerPro.AnulacionOrdenes.Application.Puertos;
using AutoTallerPro.Ordenes.Application.CasosDeUso;
using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Domain;
using AutoTallerPro.Ordenes.Infrastructure.Persistencia;
namespace AutoTallerPro.Ordenes.Infrastructure.Anulacion;

// Adapter del puerto de P3: deja el comando de liberación en el outbox y espera unos segundos a que
// el consumidor registre la confirmación del participante. Si no llega a tiempo, la orden sigue en
// Anulando y el consumidor o el reconciliador terminan el cierre cuando llegue la respuesta.
public sealed class CompensacionesSaga(OrdenesPostgres ordenes, TimeProvider reloj) : ICompensacionesSaga
{
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(6);

    public Task<ConfirmacionLiberacion> LiberarServiciosAsync(Guid ordenId, Guid? reservaId, string correlationId, CancellationToken ct)
        => LiberarAsync(ordenId, Participante.Servicios, correlationId, ct);

    public Task<ConfirmacionLiberacion> LiberarMecanicosAsync(Guid ordenId, Guid? asignacionId, string correlationId, CancellationToken ct)
        => LiberarAsync(ordenId, Participante.Mecanicos, correlationId, ct);

    private async Task<ConfirmacionLiberacion> LiberarAsync(Guid ordenId, Participante participante, string correlationId, CancellationToken ct)
    {
        var recurso = participante == Participante.Servicios ? "servicios" : "mecanicos";
        var orden = await ordenes.ObtenerAsync(ordenId, ct);
        if (orden is null) return new(recurso, ordenId, false, "orden.ausente", "No se encontró la orden.");
        if (Liberado(orden, participante)) return new(recurso, Referencia(orden, participante), true);

        var correlacion = Guid.TryParse(correlationId, out var id) ? id : orden.CorrelationId;
        var accion = participante == Participante.Servicios ? AccionSaga.LiberarServicios : AccionSaga.LiberarMecanico;
        var ahora = reloj.GetUtcNow();
        var mensaje = FabricaMensajes.Crear(accion, orden, correlacion, ahora);
        await ordenes.EncolarAsync(ordenId, [mensaje], new RegistroBitacora(FabricaMensajes.ActorDe(orden), "Saga.Compensar",
            "OrdenTrabajo", ordenId, $"Solicitado:{mensaje.RoutingKey}", null, correlacion.ToString(), ahora), ct);

        var limite = reloj.GetUtcNow() + Espera;
        while (reloj.GetUtcNow() < limite)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(300), ct);
            orden = await ordenes.ObtenerAsync(ordenId, ct);
            if (orden is not null && Liberado(orden, participante)) return new(recurso, Referencia(orden, participante), true);
        }
        return new(recurso, ordenId, false, $"{recurso}.pendiente", "La liberación sigue pendiente de confirmación.");
    }

    private static bool Liberado(OrdenTrabajo orden, Participante participante)
        => orden.Estado is EstadoOrden.Anulada or EstadoOrden.Rechazada
            || (participante == Participante.Servicios ? orden.ServiciosLiberados : orden.MecanicoLiberado);

    private static Guid Referencia(OrdenTrabajo orden, Participante participante)
        => participante == Participante.Servicios ? orden.ReservaId : orden.AsignacionId;
}
