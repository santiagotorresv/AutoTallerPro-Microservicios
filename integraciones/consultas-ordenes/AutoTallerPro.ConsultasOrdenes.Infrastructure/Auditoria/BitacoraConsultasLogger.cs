using Microsoft.Extensions.Logging;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
namespace AutoTallerPro.ConsultasOrdenes.Infrastructure.Auditoria;

public sealed class BitacoraConsultasLogger(ILogger<BitacoraConsultasLogger> logger) : IBitacoraConsultas
{
    public Task RegistrarAsync(RegistroConsulta registro, CancellationToken ct)
    {
        logger.LogInformation("Auditoria consulta {Operacion} Orden {OrdenId} Emisor {Emisor} Actor {ActorId} CorrelationId {CorrelationId} Resultado {Resultado} FechaUtc {FechaUtc}",
            registro.Operacion, registro.OrdenId, registro.Actor.Emisor, registro.Actor.Sujeto,
            registro.CorrelationId, registro.Resultado, registro.FechaUtc);
        return Task.CompletedTask;
    }
}
