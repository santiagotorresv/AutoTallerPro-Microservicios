using System.Data.Common;
using AutoTallerPro.AnulacionOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Application.Puertos;
using AutoTallerPro.Ordenes.Domain;
namespace AutoTallerPro.Ordenes.Infrastructure.Persistencia;

// Bitácora durable de Órdenes: altas, pasos de la saga, anulaciones (P3) y consultas (P1) en auditoria_orden.
public sealed class BitacoraOrdenesPostgres(Conexion conexiones) : IBitacoraOrdenes, IBitacoraConsultas, IBitacoraAnulacion
{
    public async Task RegistrarAsync(RegistroBitacora registro, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var transaccion = await conexion.BeginTransactionAsync(ct);
        await InsertarAsync(conexion, transaccion, registro, ct);
        await transaccion.CommitAsync(ct);
    }

    public Task RegistrarAsync(RegistroConsulta registro, CancellationToken ct)
        => RegistrarAsync(new RegistroBitacora(new(registro.Actor.Emisor, registro.Actor.Sujeto), registro.Operacion, "OrdenTrabajo",
            registro.OrdenId, registro.Resultado, null, registro.CorrelationId.ToString(), registro.FechaUtc), ct);

    public Task RegistrarAsync(RegistroAnulacion registro, CancellationToken ct)
        => RegistrarAsync(new RegistroBitacora(new(registro.Actor.Emisor, registro.Actor.Sujeto), registro.Operacion, "OrdenTrabajo",
            registro.OrdenId, registro.Resultado, null, registro.CorrelationId, registro.FechaUtc), ct);

    internal static async Task InsertarAsync(DbConnection conexion, DbTransaction transaccion, RegistroBitacora registro, CancellationToken ct)
        => await Sql.Comando(conexion, transaccion, """
            INSERT INTO auditoria_orden (actor_emisor, actor_sujeto, actor_nombre, operacion, entidad, entidad_id, resultado, codigo, correlation_id, fecha)
            VALUES (@emisor, @sujeto, @nombre, @operacion, @entidad, @entidadId, @resultado, @codigo, @correlacion, @fecha)
            """, ("emisor", registro.Actor.Emisor), ("sujeto", registro.Actor.Sujeto), ("nombre", registro.Actor.Nombre),
            ("operacion", Recortar(registro.Operacion, 60)), ("entidad", registro.Entidad), ("entidadId", registro.EntidadId),
            ("resultado", Recortar(registro.Resultado, 160)), ("codigo", registro.Codigo is null ? null : Recortar(registro.Codigo, 80)),
            ("correlacion", Recortar(registro.CorrelationId, 64)), ("fecha", registro.Fecha.UtcDateTime)).ExecuteNonQueryAsync(ct);

    private static string Recortar(string texto, int maximo) => texto.Length <= maximo ? texto : texto[..maximo];
}
