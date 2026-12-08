using MySqlConnector;

namespace AutoTallerPro.Usuarios.Infrastructure.Persistencia.MySql.Fabricas;

public sealed class CreadorAltasUsuarios(MySqlDataSource origen) : CreadorPadreRepositorio
{
    public override IRepository CrearRepositorio() => new AltasUsuariosMySql(origen);
}
