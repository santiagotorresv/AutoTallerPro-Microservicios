using MySqlConnector;

namespace AutoTallerPro.Usuarios.Infrastructure.Persistencia.MySql.Fabricas;

public sealed class CreadorFichasAdministrativas(MySqlDataSource origen) : CreadorPadreRepositorio
{
    public override IRepository CrearRepositorio() => new FichasAdministrativasMySql(origen);
}
