using AutoTallerPro.Auditoria;
namespace AutoTallerPro.GrupoUno.Tests;
internal sealed class AuditoriaHttpMemoria : IAuditoriaOperaciones
{
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, RegistroOperacionHttp> Inicios { get; } = new();
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, int> Cierres { get; } = new();
    public Task IniciarAsync(RegistroOperacionHttp registro, CancellationToken ct)
    { Inicios[registro.Id] = registro; return Task.CompletedTask; }
    public Task CompletarAsync(Guid id, int estadoHttp, DateTimeOffset fin, CancellationToken ct)
    { Cierres[id] = estadoHttp; return Task.CompletedTask; }
}
