using System.Text.Json;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;
using Npgsql;

namespace AutoTallerPro.ClientesVehiculos.Infrastructure.Persistencia;

public sealed class ValidacionesReferenciaPostgres(Conexion conexiones) : IValidacionesReferencia
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ValidacionReferenciaPersistida?> ObtenerAsync(Guid messageId, CancellationToken ct)
    {
        await using var c = conexiones.Crear();
        await c.OpenAsync(ct);
        await using var cmd = Sql.Comando(c, "SELECT huella,cuerpo FROM validaciones_referencia WHERE message_id=@id", ("id", messageId));
        await using var lector = await cmd.ExecuteReaderAsync(ct);
        return await lector.ReadAsync(ct) ? new(lector.GetString(0), Evento(lector.GetString(1))) : null;
    }

    public async Task<Resultado<EventoValidacionReferencia>> GuardarAsync(SolicitudValidacionReferencia solicitud,
        string huella, EventoValidacionReferencia evento, CancellationToken ct)
    {
        await using var c = conexiones.Crear();
        await c.OpenAsync(ct);
        await using var t = await c.BeginTransactionAsync(ct);
        await using var alta = Sql.Comando(c, """
            INSERT INTO validaciones_referencia(message_id,huella,orden_id,evento_id,cuerpo,creado_en,disponible_desde)
            VALUES (@mensaje,@huella,@orden,@evento,@cuerpo,@fecha,@fecha)
            ON CONFLICT(message_id) DO NOTHING
            """, ("mensaje", solicitud.MessageId), ("huella", huella), ("orden", solicitud.OrdenId),
            ("evento", evento.EventoId), ("cuerpo", JsonSerializer.Serialize(evento, Json)), ("fecha", evento.OcurridoEn.UtcDateTime));
        alta.Transaction = t;
        if (await alta.ExecuteNonQueryAsync(ct) == 0)
        {
            await t.RollbackAsync(ct);
            var previo = await ObtenerAsync(solicitud.MessageId, ct)
                ?? throw new InvalidOperationException("No se pudo recuperar la validación concurrente.");
            return previo.Huella == huella ? Resultado<EventoValidacionReferencia>.Exito(previo.Evento)
                : Resultado<EventoValidacionReferencia>.Fallo("mensaje.reutilizado", "El mensaje ya contiene otra solicitud.");
        }

        await using var auditoria = Sql.Comando(c, """
            INSERT INTO auditoria_referencia(message_id,orden_id,cliente_id,vehiculo_id,correlation_id,actor_emisor,actor_sujeto,resultado,fecha)
            VALUES (@mensaje,@orden,@cliente,@vehiculo,@correlacion,@emisor,@sujeto,@resultado,@fecha)
            """, ("mensaje", solicitud.MessageId), ("orden", solicitud.OrdenId), ("cliente", solicitud.ClienteId),
            ("vehiculo", solicitud.VehiculoId), ("correlacion", solicitud.CorrelationId),
            ("emisor", solicitud.Actor.Emisor), ("sujeto", solicitud.Actor.Sujeto),
            ("resultado", evento.Resultado.EsExitoso ? evento.Operacion switch
            {
                nameof(OperacionValidacion.ValidarCliente) => "ClienteValidado",
                nameof(OperacionValidacion.ValidarVehiculo) => "VehiculoValidado",
                _ => "ReferenciaValidada"
            } : evento.Resultado.Error!.Codigo),
            ("fecha", evento.OcurridoEn.UtcDateTime));
        auditoria.Transaction = t;
        await auditoria.ExecuteNonQueryAsync(ct);
        await t.CommitAsync(ct);
        return Resultado<EventoValidacionReferencia>.Exito(evento);
    }

    public async Task<IReadOnlyList<PublicacionReferencia>> ReclamarAsync(DateTimeOffset ahora, CancellationToken ct)
    {
        await using var c = conexiones.Crear();
        await c.OpenAsync(ct);
        var arrendamiento = Guid.NewGuid();
        await using var cmd = Sql.Comando(c, """
            WITH candidatos AS (
                SELECT message_id FROM validaciones_referencia
                WHERE publicado_en IS NULL AND disponible_desde<=@ahora
                    AND (arrendado_hasta IS NULL OR arrendado_hasta<=@ahora)
                ORDER BY disponible_desde,message_id FOR UPDATE SKIP LOCKED LIMIT 1
            )
            UPDATE validaciones_referencia v SET arrendamiento=@arrendamiento,
                arrendado_hasta=@hasta,intentos=v.intentos+1
            FROM candidatos c WHERE v.message_id=c.message_id
            RETURNING v.message_id,v.cuerpo
            """, ("ahora", ahora.UtcDateTime), ("arrendamiento", arrendamiento), ("hasta", ahora.AddSeconds(30).UtcDateTime));
        await using var lector = await cmd.ExecuteReaderAsync(ct);
        var resultado = new List<PublicacionReferencia>();
        while (await lector.ReadAsync(ct)) resultado.Add(new(lector.GetGuid(0), arrendamiento, Evento(lector.GetString(1))));
        return resultado;
    }

    public Task ConfirmarAsync(PublicacionReferencia publicacion, DateTimeOffset ahora, CancellationToken ct)
        => TerminarAsync(publicacion, ahora, publicado: true, ct);

    public Task ReintentarAsync(PublicacionReferencia publicacion, DateTimeOffset ahora, CancellationToken ct)
        => TerminarAsync(publicacion, ahora, publicado: false, ct);

    private async Task TerminarAsync(PublicacionReferencia publicacion, DateTimeOffset ahora, bool publicado, CancellationToken ct)
    {
        await using var c = conexiones.Crear();
        await c.OpenAsync(ct);
        await using var cmd = Sql.Comando(c, publicado ? """
            UPDATE validaciones_referencia SET publicado_en=@fecha,arrendamiento=NULL,arrendado_hasta=NULL
            WHERE message_id=@id AND arrendamiento=@arrendamiento AND publicado_en IS NULL
            """ : """
            UPDATE validaciones_referencia SET disponible_desde=@fecha,arrendamiento=NULL,arrendado_hasta=NULL
            WHERE message_id=@id AND arrendamiento=@arrendamiento AND publicado_en IS NULL
            """, ("id", publicacion.MessageId), ("arrendamiento", publicacion.Arrendamiento),
            ("fecha", (publicado ? ahora : ahora.AddSeconds(5)).UtcDateTime));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static EventoValidacionReferencia Evento(string json) =>
        JsonSerializer.Deserialize<EventoValidacionReferencia>(json, Json)
        ?? throw new InvalidOperationException("La respuesta persistida de la validación no es válida.");
}
