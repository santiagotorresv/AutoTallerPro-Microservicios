using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AutoTallerPro.Ordenes.Application.CasosDeUso;
using AutoTallerPro.Ordenes.Infrastructure.Persistencia;
namespace AutoTallerPro.Ordenes.Infrastructure.Mensajeria;

// Publica en RabbitMQ lo que quedó en el outbox (entrega al menos una vez).
public sealed class DespachadorOutboxHosted(IOptions<OpcionesMensajeria> opciones, OutboxOrdenesPostgres outbox, PublicadorRabbitMq publicador,
    EsquemaOrdenes esquema, ILogger<DespachadorOutboxHosted> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opciones.Value.Habilitada)
        {
            registro.LogInformation("Despacho del outbox de Órdenes deshabilitado por configuración.");
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            var publicados = 0;
            try
            {
                await esquema.EsperarAsync(stoppingToken);
                foreach (var mensaje in await outbox.PendientesAsync(20, stoppingToken))
                {
                    try
                    {
                        using var limite = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                        limite.CancelAfter(TimeSpan.FromSeconds(15));
                        await publicador.PublicarAsync(mensaje, limite.Token);
                        await outbox.MarcarPublicadoAsync(mensaje.Id, stoppingToken);
                        publicados++;
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        registro.LogWarning(ex, "No se pudo publicar {Ruta} {MessageId}; se reintentará.", mensaje.RoutingKey, mensaje.MessageId);
                        await outbox.PosponerAsync(mensaje.Id, stoppingToken);
                    }
                }
                if (publicados == 0) await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                registro.LogError(ex, "El despacho del outbox de Órdenes falló; reintentando.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}

// Revisa cada 30 segundos las órdenes sin respuesta (Timeout y Retry de la saga).
public sealed class ReconciliadorHosted(IOptions<OpcionesMensajeria> opciones, IServiceScopeFactory alcances,
    EsquemaOrdenes esquema, ILogger<ReconciliadorHosted> registro)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opciones.Value.Habilitada) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                await esquema.EsperarAsync(stoppingToken);
                using var alcance = alcances.CreateScope();
                var revisadas = await alcance.ServiceProvider.GetRequiredService<ReconciliadorSaga>().RevisarAsync(stoppingToken);
                if (revisadas > 0) registro.LogInformation("Reconciliador de la saga: {Cantidad} órdenes reintentadas.", revisadas);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { registro.LogError(ex, "El reconciliador de la saga falló; se reintentará."); }
        }
    }
}
