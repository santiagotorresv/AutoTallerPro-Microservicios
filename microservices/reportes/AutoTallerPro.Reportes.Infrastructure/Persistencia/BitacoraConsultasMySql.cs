using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;

namespace AutoTallerPro.Reportes.Infrastructure.Persistencia;

public sealed class BitacoraConsultasMySql(Conexion conexiones) : IBitacoraConsultas
{
    public async Task RegistrarAsync(RegistroConsulta registro, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = Sql.Comando(conexion,
            """
            INSERT INTO auditoria_reporte
                (actoremisor, actorsujeto, actornombre, operacion, entidad, entidadid, fecha, resultado, codigo, correlacionid)
            VALUES
                (@emisor, @sujeto, NULL, @operacion, 'ConsultaOrdenes', @entidadid, @fecha, @resultado, NULL, @correlacion)
            """,
            ("emisor", registro.Actor.Emisor), ("sujeto", registro.Actor.Sujeto),
            ("operacion", registro.Operacion), ("entidadid", registro.OrdenId?.ToString()),
            ("fecha", registro.FechaUtc.UtcDateTime), ("resultado", registro.Resultado),
            ("correlacion", registro.CorrelationId.ToString()));
        await comando.ExecuteNonQueryAsync(ct);
    }
}
