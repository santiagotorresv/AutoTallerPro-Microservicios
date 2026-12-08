using Microsoft.Extensions.Logging;

namespace AutoTallerPro.Ordenes.Infrastructure.Persistencia;

public sealed class EsquemaOrdenes(Conexion conexiones, ILogger<EsquemaOrdenes> registro)
{
    private int listo;
    private int aviso;

    public async Task EsperarAsync(CancellationToken ct)
    {
        while (Volatile.Read(ref listo) == 0)
        {
            if (await DisponibleAsync(ct))
            {
                if (Interlocked.Exchange(ref listo, 1) == 0)
                    registro.LogInformation("Esquema de Órdenes disponible para la Saga.");
                return;
            }
            if (Interlocked.Exchange(ref aviso, 1) == 0)
                registro.LogInformation("La Saga de Órdenes espera a que se apliquen los esquemas.");
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }

    private async Task<bool> DisponibleAsync(CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var consulta = Sql.Comando(conexion, """
            SELECT to_regclass('detalle_orden_trabajo') IS NOT NULL
                AND to_regclass('outbox_ordenes') IS NOT NULL
                AND to_regclass('mensajes_recibidos') IS NOT NULL
                AND to_regclass('auditoria_orden') IS NOT NULL
                AND to_regclass('auditoria_operaciones') IS NOT NULL
                AND EXISTS (
                    SELECT 1 FROM pg_constraint
                    WHERE conrelid = to_regclass('ordenes_trabajo')
                        AND conname = 'ordenes_trabajo_paso_check'
                        AND pg_get_constraintdef(oid) LIKE '%ValidarVehiculo%'
                )
            """);
        return await consulta.ExecuteScalarAsync(ct) is true;
    }
}
