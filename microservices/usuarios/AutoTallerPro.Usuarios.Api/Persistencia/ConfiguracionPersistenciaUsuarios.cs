using AutoTallerPro.Usuarios.Application.Persistencia;
using AutoTallerPro.Usuarios.Infrastructure.Persistencia;
using AutoTallerPro.Usuarios.Infrastructure.Persistencia.MySql;
using AutoTallerPro.Usuarios.Infrastructure.Persistencia.MySql.Fabricas;
using MySqlConnector;

namespace AutoTallerPro.Usuarios.Api.Persistencia;

internal static class ConfiguracionPersistenciaUsuarios
{
    internal static void AddPersistenciaUsuarios(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(_ =>
        {
            var configuracion = builder.Configuration.GetRequiredSection("Database");
            var conexion = new MySqlConnectionStringBuilder
            {
                Server = LeerCampo(configuracion, "Host"),
                Port = configuracion.GetValue<uint>("Port", 3306),
                Database = LeerCampo(configuracion, "Name"),
                UserID = LeerCampo(configuracion, "User"),
                Password = LeerCampo(configuracion, "Password"),
                DateTimeKind = MySqlDateTimeKind.Utc
            };
            return new MySqlDataSourceBuilder(conexion.ConnectionString).Build();
        });
        AgregarRepositorio<FichasAdministrativasMySql, CreadorFichasAdministrativas>(builder.Services);
        builder.Services.AddScoped<IFichasAdministrativas>(s => s.GetRequiredService<FichasAdministrativasMySql>());
        builder.Services.AddScoped<IConsultaFichasUsuarios>(s => s.GetRequiredService<FichasAdministrativasMySql>());
        AgregarRepositorio<IAuditoriaAdministrativa, CreadorAuditoriaAdministrativa>(builder.Services);
        AgregarRepositorio<IAltasUsuarios, CreadorAltasUsuarios>(builder.Services);
        AgregarRepositorio<IAdministracionUsuarios, CreadorAdministracionUsuarios>(builder.Services);
    }

    private static void AgregarRepositorio<TRepositorio, TCreador>(IServiceCollection servicios)
        where TRepositorio : class
        where TCreador : CreadorPadreRepositorio
    {
        servicios.AddScoped<TCreador>();
        servicios.AddScoped<TRepositorio>(s => (TRepositorio)s.GetRequiredService<TCreador>().CrearRepositorio());
    }

    internal static async Task VerificarConexionAsync(IServiceProvider servicios)
    {
        const string consulta = "SELECT 1;";
        var origen = servicios.GetRequiredService<MySqlDataSource>();
        await using var conexion = await origen.OpenConnectionAsync();
        await using var comando = conexion.CreateCommand();
        comando.CommandText = consulta;
        await comando.ExecuteScalarAsync();
    }

    private static string LeerCampo(IConfiguration configuracion, string nombre) =>
        configuracion[nombre] is { Length: > 0 } valor
            ? valor
            : throw new InvalidOperationException($"Database:{nombre} es obligatorio.");
}
