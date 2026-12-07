using AutoTallerPro.AnulacionOrdenes.Application.Modelos;
using AutoTallerPro.AnulacionOrdenes.Application.Puertos;
using AutoTallerPro.AnulacionOrdenes.Application.Resultados;
namespace AutoTallerPro.AnulacionOrdenes.Application.CasosDeUso;

public sealed class AnularOrdenServicio(IOrdenesAnulacion ordenes, ICompensacionesSaga compensaciones, IBitacoraAnulacion bitacora)
{
    public async Task<ResultadoAnulacion<ResultadoAnulacionOrden>> AnularAsync(SolicitudAnulacion solicitud, CancellationToken ct)
    {
        var validacion = solicitud.Validar();
        if (!validacion.EsExitoso) return ResultadoAnulacion<ResultadoAnulacionOrden>.Fallo(validacion.Error!);
        var orden = await ordenes.ObtenerAsync(solicitud.OrdenId, ct);
        if (orden is null) return Fallo("orden.ausente", "No se encontró la orden.", TipoErrorAnulacion.NoEncontrado);
        if (orden.Estado == EstadoOrden.Anulada) return Exito(orden.OrdenId, EstadoOrden.Anulada, solicitud);
        if (orden.Estado is not (EstadoOrden.Confirmada or EstadoOrden.Anulando))
            return Fallo("orden.estado", "Solo una orden confirmada puede anularse.", TipoErrorAnulacion.Conflicto);

        if (orden.Estado == EstadoOrden.Confirmada)
        {
            if (!await ordenes.MarcarAnulandoAsync(orden.OrdenId, solicitud.CorrelationId, ct))
            {
                var actual = await ordenes.ObtenerAsync(orden.OrdenId, ct);
                if (actual is null) return Fallo("orden.ausente", "No se encontró la orden.", TipoErrorAnulacion.NoEncontrado);
                if (actual.Estado == EstadoOrden.Anulada) return Exito(actual.OrdenId, EstadoOrden.Anulada, solicitud);
                if (actual.Estado != EstadoOrden.Anulando) return Fallo("orden.conflicto", "La orden cambió de estado durante la anulación.", TipoErrorAnulacion.Conflicto);
            }
            await AuditarAsync(orden.OrdenId, solicitud, "Anular", "Anulando", ct);
        }

        var servicios = await IntentarAsync(() => compensaciones.LiberarServiciosAsync(orden.OrdenId, orden.ReservaId, solicitud.CorrelationId, ct), "servicios", orden.OrdenId);
        var mecanicos = await IntentarAsync(() => compensaciones.LiberarMecanicosAsync(orden.OrdenId, orden.AsignacionId, solicitud.CorrelationId, ct), "mecanicos", orden.OrdenId);
        if (servicios.Exitoso && mecanicos.Exitoso)
        {
            await ordenes.MarcarAnuladaAsync(orden.OrdenId, solicitud.CorrelationId, ct);
            await AuditarAsync(orden.OrdenId, solicitud, "Anular", "Anulada", ct);
            return Exito(orden.OrdenId, EstadoOrden.Anulada, solicitud);
        }
        await AuditarAsync(orden.OrdenId, solicitud, "Anular", $"Anulando:{servicios.Codigo ?? mecanicos.Codigo}", ct);
        return Exito(orden.OrdenId, EstadoOrden.Anulando, solicitud);
    }

    private static async Task<ConfirmacionLiberacion> IntentarAsync(Func<Task<ConfirmacionLiberacion>> accion, string recurso, Guid ordenId)
    {
        try { return await accion(); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return new(recurso, ordenId, false, $"{recurso}.no_disponible", "No se pudo confirmar la liberación."); }
    }

    private static ResultadoAnulacion<ResultadoAnulacionOrden> Exito(Guid ordenId, EstadoOrden estado, SolicitudAnulacion solicitud)
        => ResultadoAnulacion<ResultadoAnulacionOrden>.Exito(new(ordenId, estado, solicitud.CorrelationId, DateTimeOffset.UtcNow));

    private static ResultadoAnulacion<ResultadoAnulacionOrden> Fallo(string codigo, string mensaje, TipoErrorAnulacion tipo)
        => ResultadoAnulacion<ResultadoAnulacionOrden>.Fallo(codigo, mensaje, tipo);

    private Task AuditarAsync(Guid ordenId, SolicitudAnulacion solicitud, string operacion, string resultado, CancellationToken ct)
        => bitacora.RegistrarAsync(new(ordenId, solicitud.CorrelationId, operacion, resultado, solicitud.Actor, DateTimeOffset.UtcNow), ct);
}
