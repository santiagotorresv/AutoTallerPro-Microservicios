namespace AutoTallerPro.Auditoria;

public sealed record RegistroOperacionHttp(Guid Id, string Emisor, string Sujeto, string? Usuario,
    string Metodo, string Ruta, string? RecursoId, Guid CorrelacionId, DateTimeOffset Inicio);

public interface IAuditoriaOperaciones
{
    Task IniciarAsync(RegistroOperacionHttp registro, CancellationToken ct);
    Task CompletarAsync(Guid id, int estadoHttp, DateTimeOffset fin, CancellationToken ct);
}
