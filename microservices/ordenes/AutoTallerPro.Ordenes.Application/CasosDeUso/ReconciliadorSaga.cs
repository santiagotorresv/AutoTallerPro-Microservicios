using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Application.Puertos;
using AutoTallerPro.Ordenes.Domain;
namespace AutoTallerPro.Ordenes.Application.CasosDeUso;

// Timeout y Retry de la saga: reenvía el comando del paso que no tuvo respuesta y,
// si un alta sigue sin respuesta tras varios intentos, la compensa.
public sealed class ReconciliadorSaga(IRepositorioOrdenes ordenes, TimeProvider reloj)
{
    public static readonly TimeSpan Espera = TimeSpan.FromSeconds(60);
    public const int MaximoReintentos = 3;

    public async Task<int> RevisarAsync(CancellationToken ct)
    {
        var ahora = reloj.GetUtcNow();
        var revisadas = 0;
        foreach (var orden in await ordenes.ListarEnCursoAsync(ahora - Espera, ct))
        {
            if (orden.Estado == EstadoOrden.Pendiente && orden.Reintentos >= MaximoReintentos)
            {
                var cambio = orden.AgotarTiempo()!;
                var mensajes = cambio.Acciones.Select(x => FabricaMensajes.Crear(x, orden, orden.CorrelationId, ahora)).ToList();
                await ordenes.GuardarCambioAsync(Guid.NewGuid(), orden, cambio, mensajes, Registro(orden, cambio.Resultado, ahora), ct);
            }
            else
            {
                var mensajes = Pendientes(orden).Select(x => FabricaMensajes.Crear(x, orden, orden.CorrelationId, ahora)).ToList();
                if (orden.Estado == EstadoOrden.Pendiente && ReenviarPaso(orden) is { } pendiente)
                    mensajes.Add(pendiente);
                if (mensajes.Count == 0) continue;
                await ordenes.EncolarAsync(orden.Id, mensajes, Registro(orden, $"Reintento:{string.Join(",", mensajes.Select(x => x.RoutingKey))}", ahora), ct);
            }
            revisadas++;
        }
        return revisadas;
    }

    private static MensajeSaliente? ReenviarPaso(OrdenTrabajo orden) => orden.Paso switch
    {
        PasoSaga.ReservarServicios => FabricaMensajes.Reservar(orden, orden.CorrelationId),
        PasoSaga.ValidarReferencia => FabricaMensajes.ValidarReferencia(FabricaMensajes.ValidarClienteVehiculo, orden, orden.CorrelationId),
        PasoSaga.ValidarCliente => FabricaMensajes.ValidarReferencia(FabricaMensajes.ValidarCliente, orden, orden.CorrelationId),
        PasoSaga.ValidarVehiculo => FabricaMensajes.ValidarReferencia(FabricaMensajes.ValidarVehiculo, orden, orden.CorrelationId),
        _ => null
    };

    private static IEnumerable<AccionSaga> Pendientes(OrdenTrabajo orden)
    {
        if (orden.Estado == EstadoOrden.Pendiente && orden.Paso == PasoSaga.AsignarMecanico) yield return AccionSaga.AsignarMecanico;
        if (orden.Estado is EstadoOrden.Compensando or EstadoOrden.Anulando)
        {
            if (!orden.ServiciosLiberados) yield return AccionSaga.LiberarServicios;
            if (!orden.MecanicoLiberado) yield return AccionSaga.LiberarMecanico;
        }
    }

    private static RegistroBitacora Registro(OrdenTrabajo orden, string resultado, DateTimeOffset fecha)
        => new(FabricaMensajes.ActorDe(orden), "Saga.Reconciliar", "OrdenTrabajo", orden.Id, resultado, null, orden.CorrelationId.ToString(), fecha);
}
