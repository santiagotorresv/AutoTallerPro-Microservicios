using MongoDB.Driver;
using AutoTallerPro.Mecanicos.Infrastructure.Asignaciones;
namespace AutoTallerPro.Mecanicos.Api.Persistencia;

public sealed class InicializadorAsignaciones(IMongoDatabase baseDatos, ILogger<InicializadorAsignaciones> registro) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        try { await IndicesAsignaciones.AsegurarAsync(baseDatos, ct); }
        catch (Exception ex) { registro.LogError(ex, "No se pudieron asegurar los índices de asignaciones de mecánicos."); }
    }
    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
