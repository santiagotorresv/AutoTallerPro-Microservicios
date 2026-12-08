using System.Data.Common;
using Npgsql;
using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Application.Puertos;
using AutoTallerPro.Ordenes.Domain;
namespace AutoTallerPro.Ordenes.Infrastructure.Persistencia;

public sealed class OrdenesPostgres(Conexion conexiones) : IRepositorioOrdenes
{
    internal const string Columnas = """
        id, solicitud_id, cliente_id, cliente_nombre, vehiculo_id, placa, mecanico_id, mecanico_nombre, subtotal, impuesto, total,
        estado, paso, motivo, reserva_id, asignacion_id, servicios_liberados, mecanico_liberado, reintentos, correlation_id,
        emisor_creador, sujeto_creador, nombre_creador, fecha_creacion, fecha_actualizacion,
        emisor_anulador, sujeto_anulador, nombre_anulador, fecha_anulacion
        """;

    public async Task<OrdenTrabajo?> ObtenerAsync(Guid id, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        return (await LeerAsync(conexion, $"SELECT {Columnas} FROM ordenes_trabajo WHERE id = @id", ct, ("id", id))).FirstOrDefault();
    }

    public async Task<OrdenTrabajo?> ObtenerPorSolicitudAsync(Guid solicitudId, IdentidadAuditoria creador, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        return (await LeerAsync(conexion, $"""
            SELECT {Columnas} FROM ordenes_trabajo
            WHERE solicitud_id = @solicitud AND emisor_creador = @emisor AND sujeto_creador = @sujeto
            """, ct, ("solicitud", solicitudId), ("emisor", creador.Emisor), ("sujeto", creador.Sujeto))).FirstOrDefault();
    }

    // Lectura para el listado P1: una fila por orden, más reciente primero.
    public async Task<IReadOnlyList<OrdenTrabajo>> ListarTodasAsync(CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        return await LeerAsync(conexion, $"SELECT {Columnas} FROM ordenes_trabajo ORDER BY fecha_creacion DESC, id", ct);
    }

    public async Task<IReadOnlyList<OrdenTrabajo>> ListarEnCursoAsync(DateTimeOffset sinCambiosDesde, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        return await LeerAsync(conexion, $"""
            SELECT {Columnas} FROM ordenes_trabajo
            WHERE estado IN ('Pendiente','Compensando','Anulando') AND fecha_actualizacion < @limite
            ORDER BY fecha_actualizacion LIMIT 50
            """, ct, ("limite", sinCambiosDesde.UtcDateTime));
    }

    public async Task<bool> CrearAsync(OrdenTrabajo orden, MensajeSaliente mensaje, RegistroBitacora registro, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var transaccion = await conexion.BeginTransactionAsync(ct);
        try
        {
            await Sql.Comando(conexion, transaccion, """
                INSERT INTO ordenes_trabajo (id, solicitud_id, cliente_id, cliente_nombre, vehiculo_id, placa, mecanico_id, mecanico_nombre,
                    subtotal, impuesto, total, estado, paso, reserva_id, asignacion_id, correlation_id,
                    emisor_creador, sujeto_creador, nombre_creador, fecha_creacion, fecha_actualizacion)
                VALUES (@id, @solicitud, @cliente, @clienteNombre, @vehiculo, @placa, @mecanico, @mecanicoNombre,
                    @subtotal, @impuesto, @total, @estado, @paso, @reserva, @asignacion, @correlacion,
                    @emisor, @sujeto, @nombre, @fecha, @fecha)
                """,
                ("id", orden.Id), ("solicitud", orden.SolicitudId), ("cliente", orden.ClienteId), ("clienteNombre", orden.ClienteNombre),
                ("vehiculo", orden.VehiculoId), ("placa", orden.Placa), ("mecanico", orden.MecanicoId), ("mecanicoNombre", orden.MecanicoNombre),
                ("subtotal", orden.Subtotal), ("impuesto", orden.Impuesto), ("total", orden.Total), ("estado", orden.Estado.ToString()),
                ("paso", orden.Paso.ToString()), ("reserva", orden.ReservaId), ("asignacion", orden.AsignacionId),
                ("correlacion", orden.CorrelationId), ("emisor", orden.Creador.Emisor), ("sujeto", orden.Creador.Sujeto),
                ("nombre", orden.Creador.Nombre), ("fecha", orden.FechaCreacion.UtcDateTime)).ExecuteNonQueryAsync(ct);
            foreach (var linea in orden.Lineas)
                await Sql.Comando(conexion, transaccion, """
                    INSERT INTO detalle_orden_trabajo (id, orden_id, servicio_id, servicio_nombre, categoria, cantidad, precio_unitario, importe)
                    VALUES (@id, @orden, @servicio, @nombre, @categoria, @cantidad, @precio, @importe)
                    """, ("id", linea.Id), ("orden", orden.Id), ("servicio", linea.ServicioId), ("nombre", linea.ServicioNombre),
                    ("categoria", linea.Categoria), ("cantidad", linea.Cantidad), ("precio", linea.PrecioUnitario), ("importe", linea.Importe))
                    .ExecuteNonQueryAsync(ct);
            await InsertarMensajeAsync(conexion, transaccion, orden.Id, mensaje, registro.Fecha, ct);
            await BitacoraOrdenesPostgres.InsertarAsync(conexion, transaccion, registro, ct);
            await transaccion.CommitAsync(ct);
            return true;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await transaccion.RollbackAsync(ct);
            return false;
        }
    }

    public async Task<bool> MensajeProcesadoAsync(Guid eventoId, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        return await Sql.Comando(conexion, "SELECT 1 FROM mensajes_recibidos WHERE evento_id = @id", ("id", eventoId))
            .ExecuteScalarAsync(ct) is not null;
    }

    public async Task<bool> GuardarCambioAsync(Guid eventoId, OrdenTrabajo orden, CambioSaga cambio, IReadOnlyList<MensajeSaliente> mensajes,
        RegistroBitacora registro, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var transaccion = await conexion.BeginTransactionAsync(ct);
        var nuevo = await Sql.Comando(conexion, transaccion, """
            INSERT INTO mensajes_recibidos (evento_id, orden_id, resultado, fecha) VALUES (@evento, @orden, @resultado, @fecha)
            ON CONFLICT (evento_id) DO NOTHING
            """, ("evento", eventoId), ("orden", orden.Id), ("resultado", cambio.Resultado), ("fecha", registro.Fecha.UtcDateTime))
            .ExecuteNonQueryAsync(ct);
        // Control de concurrencia optimista: la orden debe seguir exactamente como se leyó.
        var actualizadas = nuevo == 0 ? 0 : await Sql.Comando(conexion, transaccion, """
            UPDATE ordenes_trabajo SET estado = @estado, paso = @paso, motivo = @motivo, servicios_liberados = @servicios,
                mecanico_liberado = @mecanico, reintentos = 0, fecha_actualizacion = @fecha
            WHERE id = @id AND estado = @estadoActual AND paso = @pasoActual
                AND servicios_liberados = @serviciosActual AND mecanico_liberado = @mecanicoActual
            """, ("estado", cambio.Estado.ToString()), ("paso", cambio.Paso.ToString()), ("motivo", cambio.Motivo),
            ("servicios", cambio.ServiciosLiberados), ("mecanico", cambio.MecanicoLiberado), ("fecha", registro.Fecha.UtcDateTime),
            ("id", orden.Id), ("estadoActual", orden.Estado.ToString()), ("pasoActual", orden.Paso.ToString()),
            ("serviciosActual", orden.ServiciosLiberados), ("mecanicoActual", orden.MecanicoLiberado)).ExecuteNonQueryAsync(ct);
        if (actualizadas == 0)
        {
            await transaccion.RollbackAsync(ct);
            return false;
        }
        foreach (var mensaje in mensajes) await InsertarMensajeAsync(conexion, transaccion, orden.Id, mensaje, registro.Fecha, ct);
        await BitacoraOrdenesPostgres.InsertarAsync(conexion, transaccion, registro, ct);
        await transaccion.CommitAsync(ct);
        return true;
    }

    public async Task EncolarAsync(Guid ordenId, IReadOnlyList<MensajeSaliente> mensajes, RegistroBitacora registro, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var transaccion = await conexion.BeginTransactionAsync(ct);
        await Sql.Comando(conexion, transaccion,
            "UPDATE ordenes_trabajo SET reintentos = reintentos + 1, fecha_actualizacion = @fecha WHERE id = @id",
            ("fecha", registro.Fecha.UtcDateTime), ("id", ordenId)).ExecuteNonQueryAsync(ct);
        foreach (var mensaje in mensajes) await InsertarMensajeAsync(conexion, transaccion, ordenId, mensaje, registro.Fecha, ct);
        await BitacoraOrdenesPostgres.InsertarAsync(conexion, transaccion, registro, ct);
        await transaccion.CommitAsync(ct);
    }

    internal static async Task InsertarMensajeAsync(DbConnection conexion, DbTransaction transaccion, Guid ordenId, MensajeSaliente mensaje,
        DateTimeOffset fecha, CancellationToken ct)
        => await Sql.Comando(conexion, transaccion, """
            INSERT INTO outbox_ordenes (message_id, orden_id, routing_key, correlation_id, cuerpo, fecha_creacion, disponible_desde)
            VALUES (@id, @orden, @ruta, @correlacion, @cuerpo, @fecha, @fecha)
            """, ("id", mensaje.MessageId), ("orden", ordenId), ("ruta", mensaje.RoutingKey), ("correlacion", mensaje.CorrelationId),
            ("cuerpo", mensaje.Cuerpo), ("fecha", fecha.UtcDateTime)).ExecuteNonQueryAsync(ct);

    private static async Task<IReadOnlyList<OrdenTrabajo>> LeerAsync(NpgsqlConnection conexion, string sql, CancellationToken ct,
        params (string, object?)[] parametros)
    {
        var cabeceras = new List<FilaOrden>();
        await using (var lector = await Sql.Comando(conexion, sql, parametros).ExecuteReaderAsync(ct))
            while (await lector.ReadAsync(ct)) cabeceras.Add(FilaOrden.De(lector));
        if (cabeceras.Count == 0) return [];

        var lineas = new Dictionary<Guid, List<DetalleOrdenTrabajo>>();
        await using (var lector = await Sql.Comando(conexion, """
            SELECT id, orden_id, servicio_id, servicio_nombre, categoria, cantidad, precio_unitario, importe
            FROM detalle_orden_trabajo WHERE orden_id = ANY(@ids) ORDER BY servicio_nombre, id
            """, ("ids", cabeceras.Select(x => x.Id).ToArray())).ExecuteReaderAsync(ct))
            while (await lector.ReadAsync(ct))
            {
                var orden = (Guid)lector["orden_id"];
                if (!lineas.TryGetValue(orden, out var lista)) lineas[orden] = lista = [];
                lista.Add(new((Guid)lector["id"], (Guid)lector["servicio_id"], (string)lector["servicio_nombre"], Sql.Texto(lector, "categoria"),
                    (int)lector["cantidad"], (decimal)lector["precio_unitario"], (decimal)lector["importe"]));
            }
        return cabeceras.Select(x => x.Orden(lineas.GetValueOrDefault(x.Id) ?? [])).ToList();
    }

    // Fila de cabecera leída antes de cargar sus líneas.
    private sealed record FilaOrden(Guid Id, Func<IReadOnlyList<DetalleOrdenTrabajo>, OrdenTrabajo> Orden)
    {
        internal static FilaOrden De(DbDataReader l)
        {
            var id = (Guid)l["id"]; var solicitud = (Guid)l["solicitud_id"]; var cliente = (Guid)l["cliente_id"];
            var clienteNombre = (string)l["cliente_nombre"]; var vehiculo = (Guid)l["vehiculo_id"]; var placa = (string)l["placa"];
            var mecanico = (string)l["mecanico_id"]; var mecanicoNombre = (string)l["mecanico_nombre"];
            var estado = Enum.Parse<EstadoOrden>((string)l["estado"]); var paso = Enum.Parse<PasoSaga>((string)l["paso"]);
            var motivo = Sql.Texto(l, "motivo"); var reserva = (Guid)l["reserva_id"]; var asignacion = (Guid)l["asignacion_id"];
            var servicios = (bool)l["servicios_liberados"]; var mecanicoLiberado = (bool)l["mecanico_liberado"];
            var reintentos = (int)l["reintentos"]; var correlacion = (Guid)l["correlation_id"];
            var creador = Sql.Actor(l, "creador")!; var fechaCreacion = Sql.Fecha(l, "fecha_creacion");
            var fechaActualizacion = Sql.Fecha(l, "fecha_actualizacion"); var anulador = Sql.Actor(l, "anulador");
            var fechaAnulacion = Sql.FechaOpcional(l, "fecha_anulacion");
            var totales = new TotalesOrdenTrabajo((decimal)l["subtotal"], (decimal)l["impuesto"], (decimal)l["total"]);
            return new(id, lineas => OrdenTrabajo.Restaurar(id, solicitud, cliente, clienteNombre, vehiculo, placa, mecanico, mecanicoNombre,
                lineas, estado, paso, motivo, reserva, asignacion, servicios, mecanicoLiberado, correlacion, creador, fechaCreacion,
                fechaActualizacion, anulador, fechaAnulacion, reintentos, totales));
        }
    }
}
