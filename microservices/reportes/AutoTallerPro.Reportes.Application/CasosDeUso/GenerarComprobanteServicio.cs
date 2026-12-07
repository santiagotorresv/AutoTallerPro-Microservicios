using AutoTallerPro.Reportes.Application.Modelos;
using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Domain;

namespace AutoTallerPro.Reportes.Application.CasosDeUso;

public sealed class GenerarComprobanteServicio(
    IComprobantes comprobantes,
    IGeneradorComprobante generador,
    IInboxEventos inboxEventos,
    IBitacoraReportes bitacora,
    TimeProvider reloj) : IProcesadorConfirmacion
{
    private static readonly ActorReporte ActorSistema = new("sistema", "reportes", null);

    public async Task ProcesarAsync(EventoConfirmacionOrden evento, CancellationToken ct)
    {
        if (evento is null || !evento.EsValido)
        {
            await AuditarAsync(evento, "contrato_invalido", "evento.invalido", ct);
            return;
        }

        var inbox = await inboxEventos.RegistrarAsync(evento.MessageId, evento.Huella, evento.OrdenId, ct);
        if (inbox == ResultadoInbox.Conflicto)
        {
            await AuditarAsync(evento, "mensaje.reutilizado", "inbox.conflicto", ct);
            return;
        }

        if (inbox == ResultadoInbox.Duplicado)
        {
            await AuditarAsync(evento, "duplicado", "inbox.duplicado", ct);
            return;
        }

        var existente = await comprobantes.ObtenerAsync(evento.OrdenId, ct);
        if (existente is { Estado: EstadoComprobante.Generado, Pdf: { Length: > 0 } })
        {
            await inboxEventos.MarcarProcesadoAsync(evento.MessageId, ct);
            await AuditarAsync(evento, "reutilizado", "r1.inmutable", ct);
            return;
        }

        await comprobantes.GuardarPendienteAsync(evento.OrdenId, evento.Actor, evento.CorrelationId, ct);

        try
        {
            var pdf = generador.Generar(evento.Comprobante());
            var comprobante = new ComprobanteOrden(
                evento.OrdenId,
                EstadoComprobante.Generado,
                pdf,
                reloj.GetUtcNow(),
                evento.Actor,
                evento.CorrelationId,
                (existente?.Intentos ?? 0) + 1,
                null);

            await comprobantes.GuardarGeneradoAsync(comprobante, ct);
            await inboxEventos.MarcarProcesadoAsync(evento.MessageId, ct);
            await AuditarAsync(evento, "Exitoso", null, ct);
        }
        catch (Exception ex)
        {
            await comprobantes.MarcarFallidoAsync(evento.OrdenId, ex.Message, ct);
            await inboxEventos.MarcarFallidoAsync(evento.MessageId, ex.Message, ct);
            await AuditarAsync(evento, "fallido", "r1.generacion", ct);
            throw;
        }
    }

    private Task AuditarAsync(EventoConfirmacionOrden? evento, string resultado, string? codigo, CancellationToken ct)
    {
        var actor = evento?.Actor ?? ActorSistema;
        var entidadId = evento is { OrdenId: var ordenId } && ordenId != Guid.Empty ? ordenId : (Guid?)null;
        var correlacion = evento is { CorrelationId: var id } && id != Guid.Empty ? id : Guid.NewGuid();
        return bitacora.RegistrarAsync(new RegistroAuditoriaReporte(actor, "GenerarR1", "ComprobanteOrden",
            entidadId, reloj.GetUtcNow(), resultado, codigo, correlacion), ct);
    }
}
