using AutoTallerPro.Reportes.Application.Puertos;
using MySqlConnector;

namespace AutoTallerPro.Reportes.Infrastructure.Persistencia;

public sealed class InboxEventosMySql(Conexion conexiones, TimeProvider reloj) : IInboxEventos
{
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(5);
    private readonly string propietario = Guid.NewGuid().ToString();

    public async Task<ResultadoInbox> RegistrarAsync(Guid messageId, string huella, Guid ordenId, CancellationToken ct)
    {
        var ahora = reloj.GetUtcNow();
        try
        {
            await using var conexion = conexiones.Crear();
            await conexion.OpenAsync(ct);
            await using var comando = Sql.Comando(conexion,
                "INSERT INTO inbox_evento (messageid, huella, ordenid, resultado, actualizadoen, propietario) VALUES (@id, @huella, @orden, 'Procesando', @ahora, @propietario)",
                ("id", messageId.ToString()), ("huella", huella), ("orden", ordenId.ToString()), ("ahora", ahora.UtcDateTime), ("propietario", propietario));
            await comando.ExecuteNonQueryAsync(ct);
            return ResultadoInbox.Nuevo;
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            var existente = await LeerAsync(messageId, ct);
            if (existente is null) return ResultadoInbox.Nuevo;
            if (!string.Equals(existente.Value.Huella, huella, StringComparison.Ordinal))
                return ResultadoInbox.Conflicto;
            if (existente.Value.Resultado == "Procesado") return ResultadoInbox.Duplicado;

            var reintentar = existente.Value.Resultado == "Fallido"
                || (existente.Value.Resultado == "Procesando" && existente.Value.Actualizado < ahora.Subtract(EsperaMaxima));
            if (!reintentar) return ResultadoInbox.Ocupado;

            return await ReclamarAsync(messageId, existente.Value.Resultado, existente.Value.Actualizado, ahora, ct)
                ? ResultadoInbox.Nuevo : ResultadoInbox.Ocupado;
        }
    }

    public async Task MarcarProcesadoAsync(Guid messageId, CancellationToken ct)
    {
        var ahora = reloj.GetUtcNow();
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            "UPDATE inbox_evento SET resultado='Procesado', error=NULL, procesadoen=@ahora, actualizadoen=@ahora WHERE messageid=@id AND propietario=@propietario AND resultado='Procesando'",
            ("id", messageId.ToString()), ("ahora", ahora.UtcDateTime), ("propietario", propietario));
        if (await comando.ExecuteNonQueryAsync(ct) != 1)
            throw new InvalidOperationException("El procesamiento del comprobante pertenece a otro consumidor.");
    }

    public async Task MarcarFallidoAsync(Guid messageId, string error, CancellationToken ct)
    {
        var ahora = reloj.GetUtcNow();
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            "UPDATE inbox_evento SET resultado='Fallido', error=@error, actualizadoen=@ahora WHERE messageid=@id AND propietario=@propietario AND resultado='Procesando'",
            ("id", messageId.ToString()), ("error", error), ("ahora", ahora.UtcDateTime), ("propietario", propietario));
        await comando.ExecuteNonQueryAsync(ct);
    }

    private async Task<(string Huella, string Resultado, DateTimeOffset Actualizado)?> LeerAsync(Guid messageId,
        CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            "SELECT huella, resultado, actualizadoen FROM inbox_evento WHERE messageid=@id",
            ("id", messageId.ToString()));
        await using var lector = await comando.ExecuteReaderAsync(ct);
        if (!await lector.ReadAsync(ct)) return null;
        return ((string)lector["huella"], (string)lector["resultado"], Sql.Fecha(lector, "actualizadoen"));
    }

    private async Task<bool> ReclamarAsync(Guid messageId, string resultadoAnterior, DateTimeOffset actualizadoAnterior,
        DateTimeOffset ahora, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            """
            UPDATE inbox_evento
            SET resultado='Procesando', error=NULL, actualizadoen=@ahora, propietario=@propietario
            WHERE messageid=@id AND resultado=@resultado AND actualizadoen=@anterior
            """,
            ("id", messageId.ToString()), ("resultado", resultadoAnterior),
            ("anterior", actualizadoAnterior.UtcDateTime), ("ahora", ahora.UtcDateTime), ("propietario", propietario));
        return await comando.ExecuteNonQueryAsync(ct) == 1;
    }
}
