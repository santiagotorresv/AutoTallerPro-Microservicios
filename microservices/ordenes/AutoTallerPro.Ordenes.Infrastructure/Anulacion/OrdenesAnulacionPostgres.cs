using Microsoft.AspNetCore.Http;
using AutoTallerPro.AnulacionOrdenes.Application.Modelos;
using AutoTallerPro.AnulacionOrdenes.Application.Puertos;
using AutoTallerPro.Ordenes.Infrastructure.Persistencia;
namespace AutoTallerPro.Ordenes.Infrastructure.Anulacion;

// Adapter del puerto de P3: cada cambio de estado es un UPDATE condicionado al estado anterior (compare-and-set).
public sealed class OrdenesAnulacionPostgres(Conexion conexiones, IHttpContextAccessor http) : IOrdenesAnulacion
{
    public async Task<OrdenAnulacion?> ObtenerAsync(Guid ordenId, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var lector = await Sql.Comando(conexion,
            "SELECT estado, correlation_id, reserva_id, asignacion_id FROM ordenes_trabajo WHERE id = @id", ("id", ordenId))
            .ExecuteReaderAsync(ct);
        if (!await lector.ReadAsync(ct)) return null;
        var estado = (EstadoOrden)(int)Enum.Parse<Domain.EstadoOrden>((string)lector["estado"]);
        return new(ordenId, estado, lector["correlation_id"].ToString(), (Guid)lector["reserva_id"], (Guid)lector["asignacion_id"]);
    }

    public async Task<bool> MarcarAnulandoAsync(Guid ordenId, string correlationId, CancellationToken ct)
    {
        var usuario = http.HttpContext?.User;
        return await CambiarAsync(ordenId, "Confirmada", "Anulando", "LiberarRecursos", """
            , servicios_liberados = false, mecanico_liberado = false, reintentos = 0, fecha_anulacion = now(),
            emisor_anulador = COALESCE(@emisor, emisor_anulador), sujeto_anulador = COALESCE(@sujeto, sujeto_anulador),
            nombre_anulador = COALESCE(@nombre, nombre_anulador)
            """, ct, ("emisor", usuario?.FindFirst("iss")?.Value), ("sujeto", usuario?.FindFirst("sub")?.Value),
            ("nombre", usuario?.FindFirst("preferred_username")?.Value));
    }

    public Task MarcarAnuladaAsync(Guid ordenId, string correlationId, CancellationToken ct)
        => CambiarAsync(ordenId, "Anulando", "Anulada", "Finalizada", "", ct);

    public Task<bool> MarcarCompensandoAsync(Guid ordenId, string correlationId, CancellationToken ct)
        => CambiarAsync(ordenId, "Pendiente", "Compensando", "LiberarRecursos", ", reintentos = 0", ct);

    public Task MarcarRechazadaAsync(Guid ordenId, string correlationId, CancellationToken ct)
        => CambiarAsync(ordenId, "Compensando", "Rechazada", "Finalizada", "", ct);

    private async Task<bool> CambiarAsync(Guid ordenId, string desde, string hacia, string paso, string extra, CancellationToken ct,
        params (string, object?)[] parametros)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        var todos = new List<(string, object?)> { ("id", ordenId), ("desde", desde), ("hacia", hacia), ("paso", paso) };
        todos.AddRange(parametros);
        return await Sql.Comando(conexion, $"""
            UPDATE ordenes_trabajo SET estado = @hacia, paso = @paso, fecha_actualizacion = now() {extra}
            WHERE id = @id AND estado = @desde
            """, [.. todos]).ExecuteNonQueryAsync(ct) > 0;
    }
}
