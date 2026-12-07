using Npgsql;
using AutoTallerPro.ClientesVehiculos.Application;
using AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;
using AutoTallerPro.ClientesVehiculos.Infrastructure.Persistencia;

namespace AutoTallerPro.GrupoUno.Tests;
public sealed class InterfazPostgresFactAttribute : FactAttribute
{
    public InterfazPostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("P1_INTERFAZ_POSTGRES") is null)
            Skip = "Ejecutar scripts/grupo-1/verificar_interfaz_clientes.py con PostgreSQL temporal.";
    }
}
public sealed class InterfazPostgresTests
{
    [InterfazPostgresFact] public async Task MigracionConservaDatosHistoricosYGuardaLosCamposNuevos()
    {
        var cadena = Environment.GetEnvironmentVariable("P1_INTERFAZ_POSTGRES")!;
        var opciones = new NpgsqlConnectionStringBuilder(cadena);
        if (opciones.Host != "127.0.0.1" || !opciones.Database!.StartsWith("test_interfaz_", StringComparison.Ordinal))
            throw new InvalidOperationException("Solo se admiten recursos temporales locales de esta prueba.");
        await using var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync();
        foreach (var archivo in new[] { "001_clientes_vehiculos.sql", "002_placa_extranjera.sql", "003_auditoria_clientes_vehiculos.sql", "004_identidad_auditoria.sql" })
        {
            await using var cmd = new NpgsqlCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", archivo)), conexion);
            await cmd.ExecuteNonQueryAsync();
        }
        var anteriorCliente = Guid.NewGuid(); var anteriorVehiculo = Guid.NewGuid();
        await using (var cmd = new NpgsqlCommand("INSERT INTO clientes(id,documento,nombre,telefono,activo,fecharegistro,fechaactualizacion) VALUES (@c,'1234567','Razón social histórica','71234567',true,now(),now()); INSERT INTO vehiculos(id,clienteid,placa,marca,modelo,anio,color,activo,fecharegistro,fechaactualizacion) VALUES(@v,@c,'123ABC','Antigua','Fuera de catálogo',1998,'Azul',true,now(),now())", conexion))
        {
            cmd.Parameters.AddWithValue("c", anteriorCliente); cmd.Parameters.AddWithValue("v", anteriorVehiculo); await cmd.ExecuteNonQueryAsync();
        }
        for (int n = 0; n < 2; n++)
        {
            await using var cmd = new NpgsqlCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "005_interfaz_clientes_vehiculos.sql")), conexion);
            await cmd.ExecuteNonQueryAsync();
        }
        var clientes = new ClienteRepositorio(new(cadena)); var vehiculos = new VehiculoRepositorio(new(cadena));
        var historico = (await clientes.ObtenerAsync(anteriorCliente, default))!;
        Assert.Equal("Razón social histórica", historico.Nombre); Assert.Null(historico.Nombres);
        var vehiculoHistorico = (await vehiculos.ObtenerAsync(anteriorVehiculo, default))!;
        Assert.Equal(1998, vehiculoHistorico.Anio); Assert.Equal("Azul", vehiculoHistorico.Color); Assert.Null(vehiculoHistorico.Kilometraje);
        var clienteServicio = new ClienteServicio(clientes); var vehiculoServicio = new VehiculoServicio(vehiculos, clientes);
        var datos = new DatosCliente("7654321-1A", "", "71234567", null, Nombres: "maría josé", PrimerApellido: "pérez", SegundoApellido: "muñoz");
        var cliente = (await clienteServicio.GuardarAsync(null, datos, default)).Valor;
        var guardado = (await new ClienteRepositorio(new(cadena)).ObtenerAsync(cliente.Id, default))!;
        Assert.Equal("María José Pérez Muñoz", guardado.Nombre); Assert.Equal("Muñoz", guardado.SegundoApellido);
        var vehiculo = (await vehiculoServicio.GuardarAsync(null, new(cliente.Id, "9876XYZ", "Toyota", "Corolla", Kilometraje: 45000, Observaciones: "Revisar frenos"), default)).Valor;
        var persistido = (await new VehiculoRepositorio(new(cadena)).ObtenerAsync(vehiculo.Id, default))!;
        Assert.Equal(45000, persistido.Kilometraje); Assert.Equal("Revisar frenos", persistido.Observaciones); Assert.Null(persistido.Anio);
        var actualizado = await vehiculoServicio.GuardarAsync(vehiculo.Id, new(cliente.Id, "9876XYZ", "Toyota", "Yaris", Kilometraje: 46000, Observaciones: ""), default);
        Assert.True(actualizado.EsExitoso);
        persistido = (await vehiculos.ObtenerAsync(vehiculo.Id, default))!;
        Assert.Equal(46000, persistido.Kilometraje); Assert.Equal("", persistido.Observaciones);
        var duplicado = await clienteServicio.GuardarAsync(null, datos, default); Assert.False(duplicado.EsExitoso);
        await using (var cmd = new NpgsqlCommand("UPDATE vehiculos SET kilometraje=-1 WHERE id=@id", conexion))
        {
            cmd.Parameters.AddWithValue("id", vehiculo.Id);
            Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync())).SqlState);
        }
    }
}
