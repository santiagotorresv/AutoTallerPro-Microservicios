using Microsoft.Extensions.Options;
using AutoTallerPro.Mecanicos.Application.CasosDeUso;
namespace AutoTallerPro.Mecanicos.Api.Mensajeria;

public sealed class DespachadorOutboxAsignacionesHosted(IOptions<OpcionesMensajeria> opciones, IServiceScopeFactory alcances,
    ILogger<DespachadorOutboxAsignacionesHosted> registro) : BackgroundService
{
    private readonly OpcionesMensajeria configuracion = opciones.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuracion.Habilitada)
        {
            registro.LogInformation("Despacho del outbox de asignaciones deshabilitado por configuración.");
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var alcance = alcances.CreateScope();
                var despachador = alcance.ServiceProvider.GetRequiredService<DespachadorOutboxAsignaciones>();
                var estado = await despachador.DespacharUnoAsync(stoppingToken);
                if (estado == EstadoDespachoAsignacion.SinPendientes) await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                registro.LogError(ex, "El despacho del outbox de asignaciones falló; reintentando.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
