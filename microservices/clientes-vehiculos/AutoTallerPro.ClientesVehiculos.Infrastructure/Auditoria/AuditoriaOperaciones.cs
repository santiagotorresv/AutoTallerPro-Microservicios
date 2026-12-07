using AutoTallerPro.Auditoria;
namespace AutoTallerPro.ClientesVehiculos.Infrastructure.Auditoria;

public sealed class AuditoriaOperaciones(Persistencia.Conexion conexiones) : IAuditoriaOperaciones
{
    public async Task IniciarAsync(RegistroOperacionHttp registro, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = """
            INSERT INTO auditoria_operaciones (id, actor_emisor, actor_sujeto, usuario, metodo, ruta, recurso_id, correlacion_id, inicio, resultado)
            VALUES (@id, @emisor, @sujeto, @usuario, @metodo, @ruta, @recurso, @correlacion, @inicio, 'EnCurso')
            """;
        comando.Parameters.AddWithValue("id", registro.Id.ToString());
        comando.Parameters.AddWithValue("emisor", registro.Emisor);
        comando.Parameters.AddWithValue("sujeto", registro.Sujeto);
        comando.Parameters.AddWithValue("usuario", (object?)registro.Usuario ?? DBNull.Value);
        comando.Parameters.AddWithValue("metodo", registro.Metodo);
        comando.Parameters.AddWithValue("ruta", registro.Ruta);
        comando.Parameters.AddWithValue("recurso", (object?)registro.RecursoId ?? DBNull.Value);
        comando.Parameters.AddWithValue("correlacion", registro.CorrelacionId.ToString());
        comando.Parameters.AddWithValue("inicio", registro.Inicio.UtcDateTime);
        await comando.ExecuteNonQueryAsync(ct);
    }
    public async Task CompletarAsync(Guid id, int estadoHttp, DateTimeOffset fin, CancellationToken ct)
    {
        await using var conexion = conexiones.Crear();
        await conexion.OpenAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "UPDATE auditoria_operaciones SET estado_http=@estado, fin=@fin, resultado=@resultado WHERE id=@id";
        comando.Parameters.AddWithValue("id", id.ToString());
        comando.Parameters.AddWithValue("estado", estadoHttp);
        comando.Parameters.AddWithValue("fin", fin.UtcDateTime);
        comando.Parameters.AddWithValue("resultado", estadoHttp < 400 ? "Exitoso" : "Fallido");
        if (await comando.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("No existe el inicio de auditoría.");
    }
}
