using MySqlConnector;

namespace AutoTallerPro.Reportes.Infrastructure.Persistencia;

public sealed class Conexion(string cadena)
{
    public MySqlConnection Crear() => new(cadena);
}
