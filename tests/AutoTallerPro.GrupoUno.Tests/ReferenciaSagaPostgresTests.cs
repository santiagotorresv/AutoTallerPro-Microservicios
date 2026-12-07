using System.Text.Json;
using AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Infrastructure.Persistencia;
using Npgsql;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ReferenciaSagaPostgresFactAttribute : FactAttribute
{
    public ReferenciaSagaPostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("P1_SAGA_POSTGRES") is null)
            Skip = "Ejecutar scripts/primera-instancia/verificar_referencias.py en PostgreSQL temporal.";
    }
}

[Collection("ReferenciaSagaPostgres")]
public sealed class ReferenciaSagaPostgresTests
{
    [ReferenciaSagaPostgresFact]
    public async Task ConcurrenciaCommitAtomicoYArrendamientosDelOutboxEnPostgresReal()
    {
        var cadena = ReferenciaSagaEntorno.Cadena("P1_SAGA_POSTGRES");
        await ReferenciaSagaEntorno.PrepararClientesAsync(cadena);
        var repositorio = new ValidacionesReferenciaPostgres(new(cadena));
        var solicitud = new SolicitudValidacionReferencia(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), new("https://id", "prueba-referencias"));
        var servicio = new ValidarReferenciaSagaServicio(new(new ClienteRepositorio(new(cadena)),
            new VehiculoRepositorio(new(cadena))), repositorio, TimeProvider.System);
        var concurrentes = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => servicio.ProcesarAsync(solicitud, default)));
        Assert.All(concurrentes, x => Assert.True(x.EsExitoso));
        Assert.Single(concurrentes.Select(x => x.Valor.EventoId).Distinct());
        Assert.Equal("cliente.ausente", concurrentes[0].Valor.Resultado.Error!.Codigo);
        Assert.Equal(1, await ReferenciaSagaEntorno.ContarAsync(cadena, "auditoria_referencia", "message_id", solicitud.MessageId));
        Assert.Equal(1, await ReferenciaSagaEntorno.ContarAsync(cadena, "validaciones_referencia", "message_id", solicitud.MessageId));

        var ahora = DateTimeOffset.UtcNow.AddSeconds(1);
        var reclamos = await Task.WhenAll(repositorio.ReclamarAsync(ahora, default), repositorio.ReclamarAsync(ahora, default));
        var primero = Assert.Single(reclamos.SelectMany(x => x));
        Assert.Empty(await repositorio.ReclamarAsync(ahora, default));
        var recuperado = Assert.Single(await repositorio.ReclamarAsync(ahora.AddSeconds(31), default));
        Assert.Equal(primero.Evento.EventoId, recuperado.Evento.EventoId);
        Assert.NotEqual(primero.Arrendamiento, recuperado.Arrendamiento);
        await repositorio.ConfirmarAsync(primero, ahora.AddSeconds(32), default);
        Assert.Equal(0, await ReferenciaSagaEntorno.ContarPublicadosAsync(cadena, solicitud.MessageId));
        await repositorio.ReintentarAsync(recuperado, ahora.AddSeconds(32), default);
        Assert.Empty(await repositorio.ReclamarAsync(ahora.AddSeconds(36), default));
        var reintento = Assert.Single(await repositorio.ReclamarAsync(ahora.AddSeconds(37), default));
        Assert.Equal(primero.Evento.EventoId, reintento.Evento.EventoId);
        await repositorio.ConfirmarAsync(reintento, ahora.AddSeconds(38), default);
        Assert.Equal(1, await ReferenciaSagaEntorno.ContarPublicadosAsync(cadena, solicitud.MessageId));

        var otra = solicitud with { MessageId = Guid.NewGuid() };
        var eventoInvalido = concurrentes[0].Valor with { EventoId = Guid.NewGuid(),
            Resultado = new(false, new(new string('x', 101), "Fallo de auditoría provocado solo en la prueba")) };
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.GuardarAsync(otra, "huella", eventoInvalido, default));
        Assert.Null(await repositorio.ObtenerAsync(otra.MessageId, default));
        Assert.Equal(0, await ReferenciaSagaEntorno.ContarAsync(cadena, "auditoria_referencia", "message_id", otra.MessageId));
    }
}

internal static class ReferenciaSagaEntorno
{
    public static string Cadena(string nombre)
    {
        var s = Environment.GetEnvironmentVariable(nombre) ?? throw new InvalidOperationException("Falta el entorno temporal.");
        var opciones = new NpgsqlConnectionStringBuilder(s);
        if (opciones.Host != "127.0.0.1" || opciones.Database is null || !opciones.Database.StartsWith("test_referencias_", StringComparison.Ordinal))
            throw new InvalidOperationException("Estas pruebas solo admiten bases temporales locales test_referencias_.");
        return s;
    }

    public static async Task PrepararClientesAsync(string cadena)
    {
        foreach (var nombre in new[] { "001_clientes_vehiculos.sql", "002_placa_extranjera.sql", "003_auditoria_clientes_vehiculos.sql",
            "004_identidad_auditoria.sql", "005_interfaz_clientes_vehiculos.sql", "006_validaciones_saga.sql", "006_validaciones_saga.sql" })
            await EjecutarArchivoAsync(cadena, Path.Combine(AppContext.BaseDirectory, "Sql", nombre));
    }

    public static async Task EjecutarArchivoAsync(string cadena, string archivo)
    {
        await using var c = new NpgsqlConnection(cadena);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(await File.ReadAllTextAsync(archivo), c);
        await cmd.ExecuteNonQueryAsync();
    }

    public static async Task<long> ContarAsync(string cadena, string tabla, string campo, Guid id)
    {
        if (tabla is not ("auditoria_referencia" or "validaciones_referencia" or "auditoria_orden")
            || campo is not ("message_id" or "entidad_id")) throw new ArgumentException("Consulta de prueba no permitida.");
        await using var c = new NpgsqlConnection(cadena); await c.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {tabla} WHERE {campo}=@id", c);
        cmd.Parameters.AddWithValue("id", id);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    public static async Task<long> ContarPublicadosAsync(string cadena, Guid id)
    {
        await using var c = new NpgsqlConnection(cadena); await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM validaciones_referencia WHERE message_id=@id AND publicado_en IS NOT NULL", c);
        cmd.Parameters.AddWithValue("id", id);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    public static string Raiz()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "AutoTallerPro.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("No se encontró el repositorio.");
    }
}
