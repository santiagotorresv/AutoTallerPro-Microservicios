using MySqlConnector;

namespace AutoTallerPro.Usuarios.Infrastructure.Persistencia.MySql.Fabricas;

public sealed class CreadorAdministracionUsuarios(MySqlDataSource origen) : CreadorPadreRepositorio
{
    public override IRepository CrearRepositorio() => new AdministracionUsuariosMySql(origen);
}
