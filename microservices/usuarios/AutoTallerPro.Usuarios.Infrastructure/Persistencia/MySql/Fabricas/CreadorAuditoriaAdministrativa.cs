using MySqlConnector;

namespace AutoTallerPro.Usuarios.Infrastructure.Persistencia.MySql.Fabricas;

public sealed class CreadorAuditoriaAdministrativa(MySqlDataSource origen) : CreadorPadreRepositorio
{
    public override IRepository CrearRepositorio() => new AuditoriaAdministrativaMySql(origen);
}
