using AutoTallerPro.Mecanicos.Application.Puertos;
namespace AutoTallerPro.Mecanicos.Application.CasosDeUso;

public enum EstadoDespachoAsignacion { SinPendientes, Publicado, Reintentar }
public sealed class DespachadorOutboxAsignaciones(IOutboxAsignaciones outbox, IPublicadorResultadoAsignacion publicador)
{
    public async Task<EstadoDespachoAsignacion> DespacharUnoAsync(CancellationToken ct)
    {
        var entrega = await outbox.TomarAsync(ct);
        if (entrega is null) return EstadoDespachoAsignacion.SinPendientes;
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await publicador.PublicarConfirmadoAsync(entrega.Mensaje, limite.Token);
            return await outbox.ConfirmarAsync(entrega, ct) ? EstadoDespachoAsignacion.Publicado : EstadoDespachoAsignacion.Reintentar;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            using var limpieza = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await outbox.PosponerAsync(entrega, limpieza.Token);
            return EstadoDespachoAsignacion.Reintentar;
        }
    }
}
