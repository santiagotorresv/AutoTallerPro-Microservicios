using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using AutoTallerPro.Servicios.Application.Puertos;
using AutoTallerPro.Servicios.Domain.Reservas;
using AutoTallerPro.Servicios.Domain.Resultados;
using AutoTallerPro.Servicios.Infrastructure.Persistencia;
namespace AutoTallerPro.Servicios.Infrastructure.Reservas;

public sealed class ReservasServiciosMySql(Conexion conexiones) : IReservasServicios
{
    public Task<Resultado<ComprobanteReserva>> ReservarAsync(SolicitudReserva solicitud, CancellationToken ct)
    {
        if (solicitud is null)
            return Task.FromResult(Resultado<ComprobanteReserva>.Fallo("reserva.solicitud", "La solicitud es obligatoria."));
        var validacion = solicitud.Validar();
        if (!validacion.EsExitoso) return Task.FromResult(Resultado<ComprobanteReserva>.Fallo(validacion.Error!));
        var normalizada = solicitud with { Servicios = solicitud.Servicios.OrderBy(x => x.ServicioId).ToArray() };
        return EjecutarAsync(normalizada.Contexto, "Reservar", Huella(normalizada), async (c, t) =>
        {
            var estado = await AbrirReservaAsync(c, t, normalizada.Contexto, ct);
            if (estado is null) return Fallo("reserva.identidad", "La reserva pertenece a otra orden.");
            if (estado.ReservaId != normalizada.Contexto.ReservaId) return Fallo("reserva.identidad", "La orden ya tiene otra identidad de reserva.");
            var huella = Huella(new { normalizada.Contexto.OrdenId, normalizada.Contexto.ReservaId, normalizada.Servicios });
            if (estado.Huella is not null && estado.Huella != huella)
                return Fallo("reserva.reutilizada", "La orden ya tiene una solicitud de reserva diferente.");
            if (estado.Estado == "Liberada") return Fallo("reserva.liberada", "La reserva fue liberada y no puede consumirse nuevamente.");
            if (estado.RespuestaReserva is not null) return LeerResultado(estado.RespuestaReserva);

            Error? rechazo = null;
            foreach (var linea in normalizada.Servicios)
            {
                await using var cmd = Comando(c, t, @"SELECT s.activo, cat.activo, p.disponible
                    FROM servicios s JOIN categorias_servicio cat ON cat.id=s.categoriaservicioid
                    LEFT JOIN capacidad_servicio p ON p.servicio_id=s.id WHERE s.id=@id FOR UPDATE", ("id", linea.ServicioId));
                await using var lector = await cmd.ExecuteReaderAsync(ct);
                if (!await lector.ReadAsync(ct)) rechazo = new("servicio.ausente", "No se encontró un servicio solicitado.", TipoError.NoEncontrado);
                else if (!lector.GetBoolean(0) || !lector.GetBoolean(1)) rechazo = new("servicio.inactivo", "El servicio y su categoría deben estar activos.", TipoError.Conflicto);
                else if (lector.IsDBNull(2)) rechazo = new("reserva.capacidad_no_configurada", "El servicio no tiene capacidad configurada y aprobada.", TipoError.Conflicto);
                else if (lector.GetInt32(2) < linea.Cantidad) rechazo = new("reserva.sin_cupo", "No existe capacidad suficiente para todos los servicios solicitados.", TipoError.Conflicto);
                if (rechazo is not null) break;
            }
            Resultado<ComprobanteReserva> resultado;
            if (rechazo is not null) resultado = Resultado<ComprobanteReserva>.Fallo(rechazo);
            else
            {
                foreach (var linea in normalizada.Servicios)
                {
                    await using var actualizar = Comando(c, t, "UPDATE capacidad_servicio SET disponible=disponible-@cantidad WHERE servicio_id=@id AND disponible>=@cantidad", ("id", linea.ServicioId), ("cantidad", linea.Cantidad));
                    if (await actualizar.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("La capacidad bloqueada cambió inesperadamente.");
                    await using var insertar = Comando(c, t, "INSERT INTO detalle_reserva(reserva_id,servicio_id,cantidad) VALUES(@reserva,@servicio,@cantidad)", ("reserva", normalizada.Contexto.ReservaId), ("servicio", linea.ServicioId), ("cantidad", linea.Cantidad));
                    await insertar.ExecuteNonQueryAsync(ct);
                }
                resultado = Resultado<ComprobanteReserva>.Exito(new(normalizada.Contexto.OrdenId, normalizada.Contexto.ReservaId,
                    EstadoReserva.Reservada, normalizada.Servicios.Select(x => new CupoReservado(x.ServicioId, x.Cantidad)).ToArray()));
            }
            await using var guardar = Comando(c, t, "UPDATE reservas_orden SET estado=@estado,huella=@huella,respuesta_reserva=@respuesta,actualizado_utc=UTC_TIMESTAMP(6) WHERE orden_id=@orden",
                ("estado", resultado.EsExitoso ? "Reservada" : "Rechazada"), ("huella", huella), ("respuesta", JsonSerializer.Serialize(RespuestaReservaPersistida.De(resultado))), ("orden", normalizada.Contexto.OrdenId));
            await guardar.ExecuteNonQueryAsync(ct);
            return resultado;
        }, ct);
    }

    public Task<Resultado<ComprobanteReserva>> LiberarAsync(ContextoReserva contexto, CancellationToken ct)
    {
        if (contexto is null || !contexto.EsValido)
            return Task.FromResult(Resultado<ComprobanteReserva>.Fallo("reserva.contexto", "La operación requiere identidad, versión e identificadores válidos."));
        return EjecutarAsync(contexto, "Liberar", Huella(contexto), async (c, t) =>
        {
            var estado = await AbrirReservaAsync(c, t, contexto, ct);
            if (estado is null || estado.ReservaId != contexto.ReservaId) return Fallo("reserva.identidad", "La reserva no corresponde a la orden indicada.");
            if (estado.RespuestaLiberacion is not null) return LeerResultado(estado.RespuestaLiberacion);
            var lineas = new List<CupoReservado>();
            await using (var consulta = Comando(c, t, "SELECT servicio_id,cantidad FROM detalle_reserva WHERE reserva_id=@id ORDER BY servicio_id", ("id", contexto.ReservaId)))
            await using (var lector = await consulta.ExecuteReaderAsync(ct))
                while (await lector.ReadAsync(ct)) lineas.Add(new(lector.GetGuid(0), lector.GetInt32(1)));
            if (estado.Estado == "Reservada")
            {
                foreach (var linea in lineas)
                {
                    await using var actualizar = Comando(c, t, "UPDATE capacidad_servicio SET disponible=disponible+@cantidad WHERE servicio_id=@id AND disponible+@cantidad<=capacidad", ("id", linea.ServicioId), ("cantidad", linea.Cantidad));
                    if (await actualizar.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("La capacidad no coincide con la reserva original.");
                }
            }
            // Una liberación anticipada deja una barrera persistente: una reserva tardía no consumirá cupo.
            var resultado = Resultado<ComprobanteReserva>.Exito(new(contexto.OrdenId, contexto.ReservaId, EstadoReserva.Liberada, lineas));
            await using var guardar = Comando(c, t, "UPDATE reservas_orden SET estado='Liberada',respuesta_liberacion=@respuesta,actualizado_utc=UTC_TIMESTAMP(6) WHERE orden_id=@orden", ("respuesta", JsonSerializer.Serialize(RespuestaReservaPersistida.De(resultado))), ("orden", contexto.OrdenId));
            await guardar.ExecuteNonQueryAsync(ct);
            return resultado;
        }, ct);
    }

    private async Task<Resultado<ComprobanteReserva>> EjecutarAsync(ContextoReserva contexto, string operacion,
        string huellaMensaje, Func<MySqlConnection, MySqlTransaction, Task<Resultado<ComprobanteReserva>>> ejecutar, CancellationToken ct)
    {
        huellaMensaje = Huella(new { operacion, huellaMensaje });
        for (var intento = 0; ; intento++)
        {
            try
            {
                await using var c = conexiones.Crear(); await c.OpenAsync(ct);
                await using var t = await c.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                string? huellaAnterior = null, respuestaAnterior = null;
                await using (var buscar = Comando(c, t, "SELECT huella,respuesta FROM mensajes_reserva WHERE message_id=@id FOR UPDATE", ("id", contexto.MessageId)))
                await using (var lector = await buscar.ExecuteReaderAsync(ct))
                    if (await lector.ReadAsync(ct)) { huellaAnterior = lector.GetString(0); respuestaAnterior = lector.GetString(1); }
                if (respuestaAnterior is not null)
                {
                    var previo = huellaAnterior == huellaMensaje ? LeerResultado(respuestaAnterior)
                        : Fallo("mensaje.reutilizado", "El identificador de mensaje ya fue usado con otros datos.");
                    await AuditarAsync(c, t, contexto, operacion, huellaAnterior == huellaMensaje ? "Duplicado" : "mensaje.reutilizado", ct);
                    await t.CommitAsync(ct); return previo;
                }
                var resultado = await ejecutar(c, t);
                var serializado = JsonSerializer.Serialize(RespuestaReservaPersistida.De(resultado));
                await using var mensaje = Comando(c, t, "INSERT INTO mensajes_reserva(message_id,huella,respuesta,procesado_utc) VALUES(@id,@huella,@respuesta,UTC_TIMESTAMP(6))", ("id", contexto.MessageId), ("huella", huellaMensaje), ("respuesta", serializado));
                await mensaje.ExecuteNonQueryAsync(ct);
                await AuditarAsync(c, t, contexto, operacion, resultado.EsExitoso ? "Exitoso" : resultado.Error!.Codigo, ct);
                var evento = new ResultadoMensajeReserva(Guid.NewGuid(), operacion, contexto, RespuestaReservaPersistida.De(resultado), DateTimeOffset.UtcNow);
                await using var salida = Comando(c, t, "INSERT INTO outbox_reserva(id,message_id,payload,creado_utc,disponible_utc) VALUES(@id,@mensaje,@payload,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6))", ("id", evento.EventoId), ("mensaje", contexto.MessageId), ("payload", JsonSerializer.Serialize(evento)));
                await salida.ExecuteNonQueryAsync(ct);
                await t.CommitAsync(ct); return resultado;
            }
            catch (MySqlException ex) when (ex.Number is 1205 or 1213 or 1062 && intento < 3)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20 * (intento + 1)), ct);
            }
        }
    }

    private static async Task<FilaReserva?> AbrirReservaAsync(MySqlConnection c, MySqlTransaction t, ContextoReserva contexto, CancellationToken ct)
    {
        await using var insertar = Comando(c, t, @"INSERT INTO reservas_orden(orden_id,reserva_id,estado,creado_utc,actualizado_utc)
            VALUES(@orden,@reserva,'Pendiente',UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)) ON DUPLICATE KEY UPDATE orden_id=orden_id", ("orden", contexto.OrdenId), ("reserva", contexto.ReservaId));
        await insertar.ExecuteNonQueryAsync(ct);
        await using var cmd = Comando(c, t, "SELECT reserva_id,estado,huella,respuesta_reserva,respuesta_liberacion FROM reservas_orden WHERE orden_id=@orden FOR UPDATE", ("orden", contexto.OrdenId));
        await using var lector = await cmd.ExecuteReaderAsync(ct);
        return !await lector.ReadAsync(ct) ? null : new(lector.GetGuid(0), lector.GetString(1),
            lector.IsDBNull(2) ? null : lector.GetString(2), lector.IsDBNull(3) ? null : lector.GetString(3), lector.IsDBNull(4) ? null : lector.GetString(4));
    }
    private static async Task AuditarAsync(MySqlConnection c, MySqlTransaction t, ContextoReserva contexto, string operacion, string resultado, CancellationToken ct)
    {
        await using var cmd = Comando(c, t, @"INSERT INTO auditoria_reserva(id,orden_id,reserva_id,message_id,operacion_id,correlation_id,actor_emisor,actor_sujeto,operacion,resultado,fecha_utc)
            VALUES(@id,@orden,@reserva,@mensaje,@operacionId,@correlacion,@emisor,@actor,@operacion,@resultado,UTC_TIMESTAMP(6))",
            ("id", Guid.NewGuid()), ("orden", contexto.OrdenId), ("reserva", contexto.ReservaId), ("mensaje", contexto.MessageId), ("operacionId", contexto.OperacionId),
            ("correlacion", contexto.CorrelationId), ("emisor", contexto.Actor.Emisor), ("actor", contexto.Actor.Sujeto), ("operacion", operacion), ("resultado", resultado));
        await cmd.ExecuteNonQueryAsync(ct);
    }
    internal static MySqlCommand Comando(MySqlConnection c, MySqlTransaction t, string sql, params (string Nombre, object? Valor)[] parametros)
    {
        var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = sql;
        foreach (var (nombre, valor) in parametros) cmd.Parameters.AddWithValue("@" + nombre, valor is Guid id ? id.ToString() : valor ?? DBNull.Value);
        return cmd;
    }
    private static string Huella<T>(T datos) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(datos))));
    private static Resultado<ComprobanteReserva> LeerResultado(string json) => JsonSerializer.Deserialize<RespuestaReservaPersistida>(json)!.ComoResultado();
    private static Resultado<ComprobanteReserva> Fallo(string codigo, string mensaje) => Resultado<ComprobanteReserva>.Fallo(codigo, mensaje, TipoError.Conflicto);
    private sealed record FilaReserva(Guid ReservaId, string Estado, string? Huella, string? RespuestaReserva, string? RespuestaLiberacion);
}
