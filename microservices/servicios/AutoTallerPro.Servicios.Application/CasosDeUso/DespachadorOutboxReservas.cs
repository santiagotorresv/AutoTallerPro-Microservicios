using AutoTallerPro.Servicios.Application.Puertos;
namespace AutoTallerPro.Servicios.Application.CasosDeUso;

public enum EstadoDespachoReserva { SinPendientes, Publicado, Reintentar }
public sealed class DespachadorOutboxReservas(IOutboxReservas outbox, IPublicadorResultadoReserva publicador)
{
    public async Task<EstadoDespachoReserva> DespacharUnoAsync(CancellationToken ct)
    {
        var entrega = await outbox.TomarAsync(ct);
        if (entrega is null) return EstadoDespachoReserva.SinPendientes;
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await publicador.PublicarConfirmadoAsync(entrega.Mensaje, limite.Token);
            return await outbox.ConfirmarAsync(entrega, ct) ? EstadoDespachoReserva.Publicado : EstadoDespachoReserva.Reintentar;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            using var limpieza = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await outbox.PosponerAsync(entrega, limpieza.Token);
            return EstadoDespachoReserva.Reintentar;
        }
    }
}
