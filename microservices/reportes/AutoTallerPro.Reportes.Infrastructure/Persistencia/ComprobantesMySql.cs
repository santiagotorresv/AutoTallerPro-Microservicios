using System.Data.Common;
using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Domain;
using MySqlConnector;

namespace AutoTallerPro.Reportes.Infrastructure.Persistencia;

public sealed class ComprobantesMySql(Conexion conexiones) : IComprobantes
{
    public async Task<ComprobanteOrden?> ObtenerAsync(Guid ordenId, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            "SELECT ordenid, estado, pdf, generadoen, actoremisor, actorsujeto, actornombre, correlacionid, intentos, ultimoerror FROM comprobante_orden WHERE ordenid=@id",
            ("id", ordenId.ToString()));
        await using var lector = await comando.ExecuteReaderAsync(ct);
        return await lector.ReadAsync(ct) ? Leer(lector) : null;
    }

    public async Task GuardarPendienteAsync(Guid ordenId, ActorReporte actor, Guid correlacion, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            """
            INSERT INTO comprobante_orden (ordenid, estado, correlacionid, actoremisor, actorsujeto, actornombre, intentos, actualizadoen)
            VALUES (@id, 'Pendiente', @correlacion, @emisor, @sujeto, @nombre, 0, @ahora) AS nuevo
            ON DUPLICATE KEY UPDATE
                estado = IF(comprobante_orden.estado = 'Generado', comprobante_orden.estado, 'Pendiente'),
                correlacionid = IF(comprobante_orden.estado = 'Generado', comprobante_orden.correlacionid, nuevo.correlacionid),
                actoremisor = IF(comprobante_orden.estado = 'Generado', comprobante_orden.actoremisor, nuevo.actoremisor),
                actorsujeto = IF(comprobante_orden.estado = 'Generado', comprobante_orden.actorsujeto, nuevo.actorsujeto),
                actornombre = IF(comprobante_orden.estado = 'Generado', comprobante_orden.actornombre, nuevo.actornombre),
                actualizadoen = IF(comprobante_orden.estado = 'Generado', comprobante_orden.actualizadoen, nuevo.actualizadoen)
            """,
            ("id", ordenId.ToString()), ("correlacion", correlacion.ToString()),
            ("emisor", actor.Emisor), ("sujeto", actor.Sujeto), ("nombre", actor.Nombre),
            ("ahora", DateTime.UtcNow));
        await comando.ExecuteNonQueryAsync(ct);
    }

    public async Task GuardarGeneradoAsync(ComprobanteOrden comprobante, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            """
            INSERT INTO comprobante_orden (ordenid, estado, pdf, generadoen, actoremisor, actorsujeto, actornombre, correlacionid, intentos, ultimoerror, actualizadoen)
            VALUES (@id, 'Generado', @pdf, @generadoen, @emisor, @sujeto, @nombre, @correlacion, @intentos, NULL, @ahora) AS nuevo
            ON DUPLICATE KEY UPDATE
                pdf = IF(comprobante_orden.estado = 'Generado', comprobante_orden.pdf, nuevo.pdf),
                generadoen = IF(comprobante_orden.estado = 'Generado', comprobante_orden.generadoen, nuevo.generadoen),
                actoremisor = IF(comprobante_orden.estado = 'Generado', comprobante_orden.actoremisor, nuevo.actoremisor),
                actorsujeto = IF(comprobante_orden.estado = 'Generado', comprobante_orden.actorsujeto, nuevo.actorsujeto),
                actornombre = IF(comprobante_orden.estado = 'Generado', comprobante_orden.actornombre, nuevo.actornombre),
                correlacionid = IF(comprobante_orden.estado = 'Generado', comprobante_orden.correlacionid, nuevo.correlacionid),
                intentos = IF(comprobante_orden.estado = 'Generado', comprobante_orden.intentos, nuevo.intentos),
                ultimoerror = IF(comprobante_orden.estado = 'Generado', comprobante_orden.ultimoerror, NULL),
                actualizadoen = IF(comprobante_orden.estado = 'Generado', comprobante_orden.actualizadoen, nuevo.actualizadoen),
                estado = 'Generado'
            """,
            ("id", comprobante.OrdenId.ToString()), ("pdf", comprobante.Pdf),
            ("generadoen", comprobante.GeneradoEn?.UtcDateTime),
            ("emisor", comprobante.GeneradoPor?.Emisor), ("sujeto", comprobante.GeneradoPor?.Sujeto),
            ("nombre", comprobante.GeneradoPor?.Nombre), ("correlacion", comprobante.CorrelacionId.ToString()),
            ("intentos", comprobante.Intentos), ("ahora", DateTime.UtcNow));
        await comando.ExecuteNonQueryAsync(ct);
    }

    public async Task MarcarFallidoAsync(Guid ordenId, string error, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            "UPDATE comprobante_orden SET estado='Fallido', ultimoerror=@error, intentos=intentos+1, actualizadoen=@ahora WHERE ordenid=@id AND estado <> 'Generado'",
            ("id", ordenId.ToString()), ("error", error), ("ahora", DateTime.UtcNow));
        await comando.ExecuteNonQueryAsync(ct);
    }

    private static ComprobanteOrden Leer(DbDataReader lector)
    {
        var estado = Enum.TryParse<EstadoComprobante>(Convert.ToString(lector["estado"]), true, out var valor)
            ? valor : EstadoComprobante.Fallido;
        var pdf = lector["pdf"] is DBNull ? null : (byte[])lector["pdf"];
        var generado = lector["generadoen"] is DBNull ? (DateTimeOffset?)null : Sql.Fecha(lector, "generadoen");
        var actor = Sql.Texto(lector, "actoremisor") is { } emisor && Sql.Texto(lector, "actorsujeto") is { } sujeto
            ? new ActorReporte(emisor, sujeto, Sql.Texto(lector, "actornombre")) : null;
        return new ComprobanteOrden(
            Guid.Parse(Convert.ToString(lector["ordenid"])!),
            estado,
            pdf,
            generado,
            actor,
            Guid.Parse(Convert.ToString(lector["correlacionid"])!),
            Convert.ToInt32(lector["intentos"]),
            Sql.Texto(lector, "ultimoerror"));
    }
}
