using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Domain;

namespace AutoTallerPro.Reportes.Infrastructure.Persistencia;

public sealed class AuditoriaReportesMySql(Conexion conexiones) : IBitacoraReportes
{
    public async Task RegistrarAsync(RegistroAuditoriaReporte registro, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            """
            INSERT INTO auditoria_reporte
                (actoremisor, actorsujeto, actornombre, operacion, entidad, entidadid, fecha, resultado, codigo, correlacionid)
            VALUES
                (@emisor, @sujeto, @nombre, @operacion, @entidad, @entidadid, @fecha, @resultado, @codigo, @correlacion)
            """,
            ("emisor", registro.Actor.Emisor), ("sujeto", registro.Actor.Sujeto), ("nombre", registro.Actor.Nombre),
            ("operacion", registro.Operacion), ("entidad", registro.Entidad),
            ("entidadid", registro.EntidadId?.ToString()), ("fecha", registro.FechaUtc.UtcDateTime),
            ("resultado", registro.Resultado), ("codigo", registro.Codigo),
            ("correlacion", registro.CorrelacionId.ToString()));
        await comando.ExecuteNonQueryAsync(ct);
    }
}
