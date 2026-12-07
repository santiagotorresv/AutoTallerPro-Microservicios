using Microsoft.Extensions.Options;
using AutoTallerPro.Servicios.Application.CasosDeUso;
namespace AutoTallerPro.Servicios.Api.Mensajeria;

public sealed class DespachadorOutboxReservasHosted(IOptions<OpcionesMensajeria> opciones, IServiceScopeFactory alcances,
    ILogger<DespachadorOutboxReservasHosted> registro) : BackgroundService
{
    private readonly OpcionesMensajeria configuracion = opciones.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuracion.Habilitada)
        {
            registro.LogInformation("Despacho del outbox de reservas deshabilitado por configuración.");
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var alcance = alcances.CreateScope();
                var despachador = alcance.ServiceProvider.GetRequiredService<DespachadorOutboxReservas>();
                var estado = await despachador.DespacharUnoAsync(stoppingToken);
                if (estado == EstadoDespachoReserva.SinPendientes) await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                registro.LogError(ex, "El despacho del outbox de reservas falló; reintentando.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
