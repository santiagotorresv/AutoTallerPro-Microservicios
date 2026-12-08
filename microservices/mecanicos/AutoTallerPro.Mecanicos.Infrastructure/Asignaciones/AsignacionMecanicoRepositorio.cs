using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MongoDB.Bson;
using MongoDB.Driver;
using AutoTallerPro.Mecanicos.Application.Puertos;
using AutoTallerPro.Mecanicos.Domain;
using AutoTallerPro.Mecanicos.Domain.Asignaciones;
using AutoTallerPro.Mecanicos.Domain.Resultados;
using AutoTallerPro.Mecanicos.Infrastructure.Persistencia;
namespace AutoTallerPro.Mecanicos.Infrastructure.Asignaciones;

public sealed class AsignacionMecanicoRepositorio(IMongoDatabase baseDatos) : IAsignacionesMecanico
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly IMongoCollection<AsignacionMecanicoDocumento> asignaciones = baseDatos.GetCollection<AsignacionMecanicoDocumento>("asignaciones_mecanico");
    private readonly IMongoCollection<MensajeAsignacionDocumento> mensajes = baseDatos.GetCollection<MensajeAsignacionDocumento>("mensajes_mecanicos");
    private readonly IMongoCollection<OutboxAsignacionDocumento> outbox = baseDatos.GetCollection<OutboxAsignacionDocumento>("outbox_mecanicos");
    private readonly IMongoCollection<AuditoriaAsignacionDocumento> auditoria = baseDatos.GetCollection<AuditoriaAsignacionDocumento>("auditoria_mecanicos");
    private readonly IMongoCollection<MecanicoDocumento> mecanicos = baseDatos.GetCollection<MecanicoDocumento>("mecanicos");

    public async Task<Resultado<ComprobanteAsignacion>> AsignarAsync(SolicitudAsignacion solicitud, CancellationToken ct)
    {
        var validacion = solicitud.Validar();
        if (!validacion.EsExitoso) return Resultado<ComprobanteAsignacion>.Fallo(validacion.Error!);
        var contexto = solicitud.Contexto with { MecanicoId = solicitud.Contexto.MecanicoId!.Trim().ToLowerInvariant() };
        var huella = Huella("Asignar", contexto);
        var previo = await BuscarMensajeAsync(contexto, "Asignar", huella, ct);
        if (previo is not null) return previo;

        var existente = await BuscarPorOrdenAsync(contexto.OrdenId, ct);
        Resultado<ComprobanteAsignacion> resultado;
        if (existente is not null) resultado = ResolverExistente(existente, contexto);
        else
        {
            var mecanico = await mecanicos.Find(x => x.Id == contexto.MecanicoId).FirstOrDefaultAsync(ct);
            if (mecanico is null) resultado = Fallo("mecanico.ausente", "No se encontró el mecánico solicitado.", TipoError.NoEncontrado);
            else if (!mecanico.Activo) resultado = Fallo("mecanico.inactivo", "El mecánico no está activo.", TipoError.Conflicto);
            else
            {
                var nueva = AsignacionMecanico.Crear(contexto.AsignacionId, contexto.OrdenId, contexto.MecanicoId!, contexto.Actor);
                if (!nueva.EsExitoso) return Resultado<ComprobanteAsignacion>.Fallo(nueva.Error!);
                try
                {
                    await asignaciones.InsertOneAsync(AsignacionMecanicoDocumento.Desde(nueva.Valor), cancellationToken: ct);
                    resultado = Resultado<ComprobanteAsignacion>.Exito(new(contexto.OrdenId, contexto.AsignacionId, contexto.MecanicoId, EstadoAsignacion.Asignada));
                }
                catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
                {
                    existente = await BuscarPorOrdenAsync(contexto.OrdenId, ct);
                    resultado = existente is not null ? ResolverExistente(existente, contexto)
                        : Fallo("mecanico.ocupado", "El mecánico ya tiene una orden activa.", TipoError.Conflicto);
                }
            }
        }
        return await PersistirAsync(contexto, "Asignar", huella, resultado, ct);
    }

    public async Task<Resultado<ComprobanteAsignacion>> LiberarAsync(ContextoAsignacion contexto, CancellationToken ct)
    {
        if (contexto is null || !contexto.EsValido)
            return Fallo("asignacion.contexto", "El contexto de la liberación es inválido.", TipoError.Validacion);
        var normalizado = contexto with { MecanicoId = string.IsNullOrWhiteSpace(contexto.MecanicoId) ? null : contexto.MecanicoId.Trim().ToLowerInvariant() };
        var huella = Huella("Liberar", normalizado);
        var previo = await BuscarMensajeAsync(normalizado, "Liberar", huella, ct);
        if (previo is not null) return previo;

        var existente = await BuscarPorOrdenAsync(normalizado.OrdenId, ct);
        if (existente is null)
        {
            var barrera = AsignacionMecanico.LiberadaAnticipada(normalizado.AsignacionId, normalizado.OrdenId, normalizado.MecanicoId, normalizado.Actor, DateTimeOffset.UtcNow);
            try { await asignaciones.InsertOneAsync(AsignacionMecanicoDocumento.Desde(barrera), cancellationToken: ct); existente = barrera; }
            catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
            { existente = await BuscarPorOrdenAsync(normalizado.OrdenId, ct); }
        }
        if (existente is null) return await PersistirAsync(normalizado, "Liberar", huella,
            Fallo("asignacion.identidad", "La asignación pertenece a otra orden.", TipoError.Conflicto), ct);
        if (existente.AsignacionId != normalizado.AsignacionId)
            return await PersistirAsync(normalizado, "Liberar", huella,
                Fallo("asignacion.identidad", "La orden ya tiene otra identidad de asignación.", TipoError.Conflicto), ct);

        if (existente.Activa)
        {
            var liberada = existente.Liberar(normalizado.Actor);
            var cambios = Builders<AsignacionMecanicoDocumento>.Update
                .Set(x => x.Estado, "Liberada")
                .Set(x => x.FechaLiberacion, liberada.Valor.FechaLiberacion!.Value.UtcDateTime)
                .Set(x => x.FechaActualizacion, liberada.Valor.FechaActualizacion.UtcDateTime)
                .Set(x => x.ActorLiberacion, normalizado.Actor);
            var actualizacion = await asignaciones.UpdateOneAsync(x => x.Id == existente.AsignacionId.ToString("D") && x.Estado == "Asignada", cambios, cancellationToken: ct);
            existente = actualizacion.ModifiedCount == 1 ? liberada.Valor : await BuscarPorOrdenAsync(normalizado.OrdenId, ct) ?? liberada.Valor;
        }
        return await PersistirAsync(normalizado, "Liberar", huella,
            Resultado<ComprobanteAsignacion>.Exito(new(existente.OrdenId, existente.AsignacionId, existente.MecanicoId, EstadoAsignacion.Liberada)), ct);
    }

    private static Resultado<ComprobanteAsignacion> ResolverExistente(AsignacionMecanico existente, ContextoAsignacion contexto)
    {
        if (existente.AsignacionId != contexto.AsignacionId)
            return Fallo("asignacion.identidad", "La orden ya tiene otra identidad de asignación.", TipoError.Conflicto);
        if (!existente.Activa)
            return Fallo("asignacion.liberada", "La asignación fue liberada y no puede consumirse nuevamente.", TipoError.Conflicto);
        if (!string.Equals(existente.MecanicoId, contexto.MecanicoId, StringComparison.Ordinal))
            return Fallo("asignacion.reutilizada", "La orden ya tiene un mecánico asignado.", TipoError.Conflicto);
        return Resultado<ComprobanteAsignacion>.Exito(new(existente.OrdenId, existente.AsignacionId, existente.MecanicoId, existente.Estado));
    }

    private async Task<Resultado<ComprobanteAsignacion>> PersistirAsync(ContextoAsignacion contexto, string operacion, string huella,
        Resultado<ComprobanteAsignacion> resultado, CancellationToken ct)
    {
        var evento = new ResultadoMensajeAsignacion(Guid.NewGuid(), operacion, contexto, RespuestaAsignacionPersistida.De(resultado), DateTimeOffset.UtcNow);
        try
        {
            await mensajes.InsertOneAsync(new MensajeAsignacionDocumento
            {
                Id = contexto.MessageId.ToString("D"), Huella = huella, Operacion = operacion,
                OrdenId = contexto.OrdenId.ToString("D"), Evento = JsonSerializer.Serialize(evento, Json), ProcesadoUtc = DateTime.UtcNow
            }, cancellationToken: ct);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            var previo = await mensajes.Find(x => x.Id == contexto.MessageId.ToString("D")).FirstOrDefaultAsync(ct);
            if (previo is not null && previo.Huella == huella)
                evento = JsonSerializer.Deserialize<ResultadoMensajeAsignacion>(previo.Evento, Json)!;
            else
            {
                await AuditarAsync(contexto, operacion, "mensaje.reutilizado", ct);
                return Fallo("mensaje.reutilizado", "El identificador de mensaje ya fue usado con otros datos.", TipoError.Conflicto);
            }
        }
        await AsegurarOutboxAsync(evento, ct);
        await AuditarAsync(contexto, operacion, evento.Resultado.EsExitoso ? "Exitoso" : evento.Resultado.Error!.Codigo, ct);
        return evento.Resultado.ComoResultado();
    }

    private async Task<Resultado<ComprobanteAsignacion>?> BuscarMensajeAsync(ContextoAsignacion contexto, string operacion, string huella, CancellationToken ct)
    {
        var previo = await mensajes.Find(x => x.Id == contexto.MessageId.ToString("D")).FirstOrDefaultAsync(ct);
        if (previo is null) return null;
        if (previo.Huella != huella)
        {
            await AuditarAsync(contexto, operacion, "mensaje.reutilizado", ct);
            return Fallo("mensaje.reutilizado", "El identificador de mensaje ya fue usado con otros datos.", TipoError.Conflicto);
        }
        var evento = JsonSerializer.Deserialize<ResultadoMensajeAsignacion>(previo.Evento, Json)!;
        await AsegurarOutboxAsync(evento, ct);
        await AuditarAsync(contexto, operacion, "Duplicado", ct);
        return evento.Resultado.ComoResultado();
    }

    private async Task AsegurarOutboxAsync(ResultadoMensajeAsignacion evento, CancellationToken ct)
    {
        var id = ClaveOutbox(evento.EventoId);
        var alta = Builders<OutboxAsignacionDocumento>.Update
            .SetOnInsert(x => x.OrdenId, evento.Contexto.OrdenId.ToString("D"))
            .SetOnInsert(x => x.Operacion, evento.Operacion)
            .SetOnInsert(x => x.Evento, JsonSerializer.Serialize(evento, Json))
            .SetOnInsert(x => x.CreadoUtc, DateTime.UtcNow)
            .SetOnInsert(x => x.DisponibleUtc, DateTime.UtcNow)
            .SetOnInsert(x => x.Intentos, 0);
        await outbox.UpdateOneAsync(x => x.Id == id, alta, new UpdateOptions { IsUpsert = true }, ct);
    }

    private async Task AuditarAsync(ContextoAsignacion contexto, string operacion, string resultado, CancellationToken ct)
        => await auditoria.InsertOneAsync(new AuditoriaAsignacionDocumento
        {
            Id = Guid.NewGuid().ToString("D"), OrdenId = contexto.OrdenId.ToString("D"), AsignacionId = contexto.AsignacionId.ToString("D"),
            MecanicoId = contexto.MecanicoId, MessageId = contexto.MessageId.ToString("D"), OperacionId = contexto.OperacionId.ToString("D"),
            CorrelationId = contexto.CorrelationId.ToString("D"), ActorEmisor = contexto.Actor.Emisor, ActorSujeto = contexto.Actor.Sujeto,
            Operacion = operacion, Resultado = resultado, FechaUtc = DateTime.UtcNow
        }, cancellationToken: ct);

    private async Task<AsignacionMecanico?> BuscarPorOrdenAsync(Guid ordenId, CancellationToken ct)
        => (await asignaciones.Find(x => x.OrdenId == ordenId.ToString("D")).FirstOrDefaultAsync(ct))?.Entidad();

    internal static string ClaveOutbox(Guid eventoId) => eventoId.ToString("N");

    private static string Huella(string operacion, ContextoAsignacion contexto)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { operacion, contexto }, Json))));

    private static Resultado<ComprobanteAsignacion> Fallo(string codigo, string mensaje, TipoError tipo)
        => Resultado<ComprobanteAsignacion>.Fallo(codigo, mensaje, tipo);
}
