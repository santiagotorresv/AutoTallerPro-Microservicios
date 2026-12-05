using System.Data;
using System.Text.Json;
using MySqlConnector;
using AutoTallerPro.Servicios.Application.Puertos;
using AutoTallerPro.Servicios.Domain.Reservas;
using AutoTallerPro.Servicios.Infrastructure.Persistencia;
namespace AutoTallerPro.Servicios.Infrastructure.Reservas;

public sealed class OutboxReservasMySql(Conexion conexiones) : IOutboxReservas
{
    public async Task<EntregaOutboxReserva?> TomarAsync(CancellationToken ct)
    {
        await using var c = conexiones.Crear(); await c.OpenAsync(ct);
        await using var t = await c.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        ResultadoMensajeReserva? mensaje = null;
        await using (var cmd = ReservasServiciosMySql.Comando(c, t, @"SELECT payload FROM outbox_reserva
            WHERE publicado_utc IS NULL AND disponible_utc<=UTC_TIMESTAMP(6) ORDER BY creado_utc,id LIMIT 1 FOR UPDATE SKIP LOCKED"))
        await using (var lector = await cmd.ExecuteReaderAsync(ct))
            if (await lector.ReadAsync(ct)) mensaje = JsonSerializer.Deserialize<ResultadoMensajeReserva>(lector.GetString(0));
        if (mensaje is null) { await t.CommitAsync(ct); return null; }
        var arrendamiento = Guid.NewGuid();
        await using var actualizar = ReservasServiciosMySql.Comando(c, t, "UPDATE outbox_reserva SET arrendamiento=@lease,intentos=intentos+1,disponible_utc=DATE_ADD(UTC_TIMESTAMP(6),INTERVAL 30 SECOND) WHERE id=@id", ("lease", arrendamiento), ("id", mensaje.EventoId));
        await actualizar.ExecuteNonQueryAsync(ct); await t.CommitAsync(ct);
        return new(mensaje, arrendamiento);
    }
    public async Task<bool> ConfirmarAsync(EntregaOutboxReserva entrega, CancellationToken ct)
        => await CambiarAsync(entrega, "UPDATE outbox_reserva SET publicado_utc=UTC_TIMESTAMP(6),arrendamiento=NULL WHERE id=@id AND arrendamiento=@lease AND publicado_utc IS NULL", ct) == 1;
    public async Task PosponerAsync(EntregaOutboxReserva entrega, CancellationToken ct)
        => _ = await CambiarAsync(entrega, "UPDATE outbox_reserva SET arrendamiento=NULL,disponible_utc=DATE_ADD(UTC_TIMESTAMP(6),INTERVAL 5 SECOND) WHERE id=@id AND arrendamiento=@lease AND publicado_utc IS NULL", ct);
    private async Task<int> CambiarAsync(EntregaOutboxReserva entrega, string sql, CancellationToken ct)
    {
        await using var c = conexiones.Crear(); await c.OpenAsync(ct);
        await using var t = await c.BeginTransactionAsync(ct);
        await using var cmd = ReservasServiciosMySql.Comando(c, t, sql, ("id", entrega.Mensaje.EventoId), ("lease", entrega.Arrendamiento));
        var filas = await cmd.ExecuteNonQueryAsync(ct); await t.CommitAsync(ct); return filas;
    }
}
