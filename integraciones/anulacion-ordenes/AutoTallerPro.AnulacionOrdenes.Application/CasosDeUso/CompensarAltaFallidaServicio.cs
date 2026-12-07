using AutoTallerPro.AnulacionOrdenes.Application.Modelos;
using AutoTallerPro.AnulacionOrdenes.Application.Puertos;
using AutoTallerPro.AnulacionOrdenes.Application.Resultados;
namespace AutoTallerPro.AnulacionOrdenes.Application.CasosDeUso;

public sealed class CompensarAltaFallidaServicio(IOrdenesAnulacion ordenes, ICompensacionesSaga compensaciones, IBitacoraAnulacion bitacora)
{
    public async Task<ResultadoAnulacion<ResultadoAnulacionOrden>> CompensarAsync(SolicitudCompensacionAlta solicitud, CancellationToken ct)
    {
        var validacion = solicitud.Validar();
        if (!validacion.EsExitoso) return ResultadoAnulacion<ResultadoAnulacionOrden>.Fallo(validacion.Error!);
        var orden = await ordenes.ObtenerAsync(solicitud.OrdenId, ct);
        if (orden is null) return Fallo("orden.ausente", "No se encontró la orden.", TipoErrorAnulacion.NoEncontrado);
        if (orden.Estado == EstadoOrden.Rechazada) return Exito(orden.OrdenId, EstadoOrden.Rechazada, solicitud);
        if (orden.Estado is not (EstadoOrden.Pendiente or EstadoOrden.Compensando))
            return Fallo("orden.estado", "Solo una orden pendiente puede compensarse.", TipoErrorAnulacion.Conflicto);

        if (orden.Estado == EstadoOrden.Pendiente)
        {
            if (!await ordenes.MarcarCompensandoAsync(orden.OrdenId, solicitud.CorrelationId, ct))
            {
                var actual = await ordenes.ObtenerAsync(orden.OrdenId, ct);
                if (actual is null) return Fallo("orden.ausente", "No se encontró la orden.", TipoErrorAnulacion.NoEncontrado);
                if (actual.Estado == EstadoOrden.Rechazada) return Exito(actual.OrdenId, EstadoOrden.Rechazada, solicitud);
                if (actual.Estado != EstadoOrden.Compensando) return Fallo("orden.conflicto", "La orden cambió de estado durante la compensación.", TipoErrorAnulacion.Conflicto);
            }
            await AuditarAsync(orden.OrdenId, solicitud, "CompensarAlta", "Compensando", ct);
        }

        var servicios = await IntentarAsync(() => compensaciones.LiberarServiciosAsync(orden.OrdenId, solicitud.ReservaId, solicitud.CorrelationId, ct), "servicios", orden.OrdenId);
        var mecanicos = await IntentarAsync(() => compensaciones.LiberarMecanicosAsync(orden.OrdenId, solicitud.AsignacionId, solicitud.CorrelationId, ct), "mecanicos", orden.OrdenId);
        if (servicios.Exitoso && mecanicos.Exitoso)
        {
            await ordenes.MarcarRechazadaAsync(orden.OrdenId, solicitud.CorrelationId, ct);
            await AuditarAsync(orden.OrdenId, solicitud, "CompensarAlta", "Rechazada", ct);
            return Exito(orden.OrdenId, EstadoOrden.Rechazada, solicitud);
        }
        await AuditarAsync(orden.OrdenId, solicitud, "CompensarAlta", $"Compensando:{servicios.Codigo ?? mecanicos.Codigo}", ct);
        return Exito(orden.OrdenId, EstadoOrden.Compensando, solicitud);
    }

    private static async Task<ConfirmacionLiberacion> IntentarAsync(Func<Task<ConfirmacionLiberacion>> accion, string recurso, Guid ordenId)
    {
        try { return await accion(); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return new(recurso, ordenId, false, $"{recurso}.no_disponible", "No se pudo confirmar la liberación."); }
    }

    private static ResultadoAnulacion<ResultadoAnulacionOrden> Exito(Guid ordenId, EstadoOrden estado, SolicitudCompensacionAlta solicitud)
        => ResultadoAnulacion<ResultadoAnulacionOrden>.Exito(new(ordenId, estado, solicitud.CorrelationId, DateTimeOffset.UtcNow));

    private static ResultadoAnulacion<ResultadoAnulacionOrden> Fallo(string codigo, string mensaje, TipoErrorAnulacion tipo)
        => ResultadoAnulacion<ResultadoAnulacionOrden>.Fallo(codigo, mensaje, tipo);

    private Task AuditarAsync(Guid ordenId, SolicitudCompensacionAlta solicitud, string operacion, string resultado, CancellationToken ct)
        => bitacora.RegistrarAsync(new(ordenId, solicitud.CorrelationId, operacion, resultado, solicitud.Actor, DateTimeOffset.UtcNow), ct);
}
