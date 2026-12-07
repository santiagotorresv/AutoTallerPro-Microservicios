using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Application.Puertos;
using AutoTallerPro.Ordenes.Domain;
namespace AutoTallerPro.Ordenes.Application.CasosDeUso;

// Orquestador: recibe la respuesta de un participante, decide el siguiente paso con la máquina de estados
// de OrdenTrabajo y deja en el outbox los comandos que siguen, todo en la misma transacción.
public sealed class OrquestadorSaga(IRepositorioOrdenes ordenes, IBitacoraOrdenes bitacora, TimeProvider reloj)
{
    private const int Intentos = 3;

    public async Task<string> ProcesarAsync(Guid eventoId, Guid ordenId, Guid correlacion, ResultadoPaso paso, CancellationToken ct)
    {
        for (var intento = 0; intento < Intentos; intento++)
        {
            if (await ordenes.MensajeProcesadoAsync(eventoId, ct)) return "Duplicado";
            var orden = await ordenes.ObtenerAsync(ordenId, ct);
            if (orden is null) return "OrdenAusente";

            var operacion = $"Saga.{paso.Participante}.{paso.Operacion}";
            var cambio = correlacion == orden.CorrelationId ? orden.Aplicar(paso) : null;
            if (cambio is null)
            {
                await bitacora.RegistrarAsync(new(FabricaMensajes.ActorDe(orden), operacion, "OrdenTrabajo", orden.Id,
                    "Ignorado", paso.Codigo, correlacion.ToString(), reloj.GetUtcNow()), ct);
                return "Ignorado";
            }

            var ahora = reloj.GetUtcNow();
            var mensajes = cambio.Acciones.Select(x => FabricaMensajes.Crear(x, orden, correlacion, ahora)).ToList();
            var registro = new RegistroBitacora(FabricaMensajes.ActorDe(orden), operacion, "OrdenTrabajo", orden.Id,
                cambio.Resultado, paso.Codigo, correlacion.ToString(), ahora);
            if (await ordenes.GuardarCambioAsync(eventoId, orden, cambio, mensajes, registro, ct)) return cambio.Resultado;
        }
        throw new InvalidOperationException("La orden cambió mientras se procesaba la respuesta; se reintentará.");
    }
}
