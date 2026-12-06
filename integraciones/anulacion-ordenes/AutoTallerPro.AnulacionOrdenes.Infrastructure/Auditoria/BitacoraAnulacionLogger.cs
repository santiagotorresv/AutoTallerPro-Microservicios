using Microsoft.Extensions.Logging;
using AutoTallerPro.AnulacionOrdenes.Application.Puertos;
namespace AutoTallerPro.AnulacionOrdenes.Infrastructure.Auditoria;

public sealed class BitacoraAnulacionLogger(ILogger<BitacoraAnulacionLogger> logger) : IBitacoraAnulacion
{
    public Task RegistrarAsync(RegistroAnulacion registro, CancellationToken ct)
    {
        logger.LogInformation("Auditoria anulación {Operacion} Orden {OrdenId} Emisor {Emisor} Actor {ActorId} CorrelationId {CorrelationId} Resultado {Resultado} FechaUtc {FechaUtc}",
            registro.Operacion, registro.OrdenId, registro.Actor.Emisor, registro.Actor.Sujeto,
            registro.CorrelationId, registro.Resultado, registro.FechaUtc);
        return Task.CompletedTask;
    }
}
