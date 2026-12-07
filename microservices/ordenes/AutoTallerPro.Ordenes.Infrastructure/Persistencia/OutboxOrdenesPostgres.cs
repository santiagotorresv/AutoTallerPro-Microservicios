namespace AutoTallerPro.Ordenes.Infrastructure.Persistencia;

public sealed record MensajeOutbox(long Id, Guid MessageId, string RoutingKey, Guid CorrelationId, string Cuerpo);

// Outbox de Órdenes: los mensajes se guardaron con el cambio de la orden; aquí solo se marcan como publicados.
public sealed class OutboxOrdenesPostgres(Conexion conexiones)
{
    public async Task<IReadOnlyList<MensajeOutbox>> PendientesAsync(int maximo, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        var mensajes = new List<MensajeOutbox>();
        await using var lector = await Sql.Comando(conexion, """
            SELECT id, message_id, routing_key, correlation_id, cuerpo FROM outbox_ordenes
            WHERE fecha_publicacion IS NULL AND disponible_desde <= now()
            ORDER BY id LIMIT @maximo
            """, ("maximo", maximo)).ExecuteReaderAsync(ct);
        while (await lector.ReadAsync(ct))
            mensajes.Add(new((long)lector["id"], (Guid)lector["message_id"], (string)lector["routing_key"],
                (Guid)lector["correlation_id"], (string)lector["cuerpo"]));
        return mensajes;
    }

    public async Task MarcarPublicadoAsync(long id, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await Sql.Comando(conexion, "UPDATE outbox_ordenes SET fecha_publicacion = now(), intentos = intentos + 1 WHERE id = @id",
            ("id", id)).ExecuteNonQueryAsync(ct);
    }

    public async Task PosponerAsync(long id, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await Sql.Comando(conexion, """
            UPDATE outbox_ordenes SET intentos = intentos + 1, disponible_desde = now() + interval '5 seconds' WHERE id = @id
            """, ("id", id)).ExecuteNonQueryAsync(ct);
    }
}
