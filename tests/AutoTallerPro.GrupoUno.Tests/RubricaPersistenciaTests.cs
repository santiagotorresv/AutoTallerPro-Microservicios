using AutoTallerPro.Auditoria;
using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Domain;
using AutoTallerPro.Reportes.Infrastructure.Persistencia;
using MySqlConnector;
using Npgsql;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed class RubricaMySqlFactAttribute : FactAttribute
{
    public RubricaMySqlFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RUBRICA_MYSQL") is null)
            Skip = "Ejecutar verificar_rubrica.py con una base temporal test_rubrica_.";
    }
}
public sealed class RubricaPostgresFactAttribute : FactAttribute
{
    public RubricaPostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RUBRICA_POSTGRES") is null)
            Skip = "Ejecutar verificar_rubrica.py con una base temporal test_rubrica_.";
    }
}

[Collection("RubricaPersistencia")]
public sealed class RubricaPersistenciaTests
{
    [RubricaMySqlFact]
    public async Task InboxRealRecuperaProcesoAbandonadoSinAckPrematuroYRechazaPropietarioAnterior()
    {
        var cadena = MySql(); await EsquemaMySql(cadena);
        var reloj = new Reloj(); var id = Guid.NewGuid(); var orden = Guid.NewGuid(); var huella = new string('a',64);
        var original = new InboxEventosMySql(new(cadena), reloj);
        var nuevo = new InboxEventosMySql(new(cadena), reloj);
        Assert.Equal(ResultadoInbox.Nuevo, await original.RegistrarAsync(id, huella, orden, default));
        Assert.Equal(ResultadoInbox.Ocupado, await nuevo.RegistrarAsync(id, huella, orden, default));
        reloj.Ahora = reloj.Ahora.AddMinutes(6);
        Assert.Equal(ResultadoInbox.Nuevo, await nuevo.RegistrarAsync(id, huella, orden, default));
        await original.MarcarFallidoAsync(id, "error.antiguo", default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => original.MarcarProcesadoAsync(id, default));
        await nuevo.MarcarProcesadoAsync(id, default);
        Assert.Equal(ResultadoInbox.Duplicado, await original.RegistrarAsync(id, huella, orden, default));
        Assert.Equal(ResultadoInbox.Conflicto, await original.RegistrarAsync(id, new string('b',64), orden, default));
        var fallido = Guid.NewGuid();
        Assert.Equal(ResultadoInbox.Nuevo, await original.RegistrarAsync(fallido, huella, orden, default));
        await original.MarcarFallidoAsync(fallido, "error.transitorio", default);
        Assert.Equal(ResultadoInbox.Nuevo, await nuevo.RegistrarAsync(fallido, huella, orden, default));
        await nuevo.MarcarProcesadoAsync(fallido, default);
    }

    [RubricaMySqlFact]
    public async Task PrimerPdfConfirmadoEsInmutableAunqueSeReintenteOSeMarqueUnFalloTardio()
    {
        var cadena=MySql(); await EsquemaMySql(cadena);
        var repositorio=new ComprobantesMySql(new(cadena)); var orden=Guid.NewGuid(); var fecha=DateTimeOffset.UtcNow;
        var primero=new ComprobanteOrden(orden, EstadoComprobante.Generado, "%PDF-primero"u8.ToArray(), fecha,
            new("https://id","actor.original","Original"), Guid.NewGuid(), 1, null);
        await repositorio.GuardarPendienteAsync(orden, primero.GeneradoPor!, primero.CorrelacionId, default);
        await repositorio.GuardarGeneradoAsync(primero, default);
        await repositorio.GuardarGeneradoAsync(primero with { Pdf="%PDF-no-reemplazar"u8.ToArray(),
            CorrelacionId=Guid.NewGuid(), GeneradoPor=new("https://id","otro","Otro"), Intentos=2 }, default);
        await repositorio.MarcarFallidoAsync(orden,"fallo.tardio",default);
        var guardado=Assert.IsType<ComprobanteOrden>(await repositorio.ObtenerAsync(orden,default));
        Assert.Equal(EstadoComprobante.Generado,guardado.Estado); Assert.Equal(primero.Pdf,guardado.Pdf);
        Assert.Equal(primero.CorrelacionId,guardado.CorrelacionId); Assert.Equal(primero.GeneradoPor,guardado.GeneradoPor);
        Assert.Equal(1,guardado.Intentos); Assert.Null(guardado.UltimoError);
    }

    [RubricaMySqlFact]
    public async Task AuditoriaDeServiciosReportesYUsuariosPersisteIdentidadYDeleteSinDependerDelRegistroEliminado()
    {
        var cadena=MySql(); await EsquemaMySql(cadena);
        await using var origen=new MySqlDataSourceBuilder(cadena).Build();
        IAuditoriaOperaciones[] adaptadores=[new AutoTallerPro.Servicios.Infrastructure.Auditoria.AuditoriaOperaciones(new(cadena)),
            new AutoTallerPro.Reportes.Infrastructure.Auditoria.AuditoriaOperaciones(new(cadena)),
            new AutoTallerPro.Usuarios.Infrastructure.Auditoria.AuditoriaOperaciones(origen)];
        foreach(var adaptador in adaptadores)
        {
            var r=Registro(); await adaptador.IniciarAsync(r,default); await adaptador.CompletarAsync(r.Id,204,DateTimeOffset.UtcNow,default);
            await using var c=new MySqlConnection(cadena);await c.OpenAsync();
            await using var q=new MySqlCommand("SELECT actor_sujeto, metodo, recurso_id, estado_http, resultado FROM auditoria_operaciones WHERE id=@id",c);
            q.Parameters.AddWithValue("id",r.Id.ToString());await using var fila=await q.ExecuteReaderAsync();Assert.True(await fila.ReadAsync());
            Assert.Equal(r.Sujeto,fila.GetString(0));Assert.Equal("DELETE",fila.GetString(1));Assert.Equal(r.RecursoId,fila.GetString(2));
            Assert.Equal(204,fila.GetInt32(3));Assert.Equal("Exitoso",fila.GetString(4));
        }
    }

    [RubricaPostgresFact]
    public async Task AuditoriaDeClientesYOrdenesPersisteIntentoYResultadoConElMismoIdentificador()
    {
        var cadena=Environment.GetEnvironmentVariable("RUBRICA_POSTGRES")!;
        var opciones=new NpgsqlConnectionStringBuilder(cadena);VerificarBase(opciones.Database!,opciones.Host!);
        await using(var c=new NpgsqlConnection(cadena))
        {
            await c.OpenAsync();await using var q=new NpgsqlCommand(await File.ReadAllTextAsync(Path.Combine(Raiz(),
                "microservices/clientes-vehiculos/AutoTallerPro.ClientesVehiculos.Infrastructure/Esquema/007_auditoria_operaciones.sql")),c);
            await q.ExecuteNonQueryAsync();await q.ExecuteNonQueryAsync();
        }
        IAuditoriaOperaciones[] adaptadores=[new AutoTallerPro.ClientesVehiculos.Infrastructure.Auditoria.AuditoriaOperaciones(new(cadena)),
            new AutoTallerPro.Ordenes.Infrastructure.Auditoria.AuditoriaOperaciones(new(cadena))];
        foreach(var a in adaptadores)
        {
            var r=Registro();await a.IniciarAsync(r,default);await a.CompletarAsync(r.Id,409,DateTimeOffset.UtcNow,default);
            await using var c=new NpgsqlConnection(cadena);await c.OpenAsync();
            await using var q=new NpgsqlCommand("SELECT actor_sujeto, estado_http, resultado FROM auditoria_operaciones WHERE id=@id",c);
            q.Parameters.AddWithValue("id",r.Id.ToString());await using var fila=await q.ExecuteReaderAsync();Assert.True(await fila.ReadAsync());
            Assert.Equal(r.Sujeto,fila.GetString(0));Assert.Equal(409,fila.GetInt32(1));Assert.Equal("Fallido",fila.GetString(2));
        }
    }

    private static RegistroOperacionHttp Registro()=>new(Guid.NewGuid(),"https://identidad","sujeto-estable","recepcionista",
        "DELETE","/recurso/{id}",Guid.NewGuid().ToString(),Guid.NewGuid(),DateTimeOffset.UtcNow);
    private static string MySql()
    {
        var cadena=Environment.GetEnvironmentVariable("RUBRICA_MYSQL")!;var c=new MySqlConnectionStringBuilder(cadena);
        VerificarBase(c.Database,c.Server);return cadena;
    }
    private static void VerificarBase(string nombre,string host)
    {
        if(host!="127.0.0.1" || !System.Text.RegularExpressions.Regex.IsMatch(nombre,@"\Atest_rubrica_[a-f0-9]{16}\z"))
            throw new InvalidOperationException("La prueba exige una base temporal local con prefijo y sufijo seguros.");
    }
    private static async Task EsquemaMySql(string cadena)
    {
        await using var c=new MySqlConnection(new MySqlConnectionStringBuilder(cadena){AllowUserVariables=true}.ConnectionString);
        await c.OpenAsync();
        foreach(var archivo in new[]{"infra/mysql/reportes/001_reportes.sql","infra/mysql/reportes/002_recuperacion_inbox.sql",
            "infra/mysql/reportes/003_auditoria_operaciones.sql","infra/mysql/reportes/002_recuperacion_inbox.sql"})
        {await using var q=new MySqlCommand(await File.ReadAllTextAsync(Path.Combine(Raiz(),archivo)),c);await q.ExecuteNonQueryAsync();}
    }
    private static string Raiz()
    {
        var d=new DirectoryInfo(AppContext.BaseDirectory);while(d is not null && !File.Exists(Path.Combine(d.FullName,"AutoTallerPro.sln"))) d=d.Parent;
        return d!.FullName;
    }
    private sealed class Reloj:TimeProvider
    {public DateTimeOffset Ahora{get;set;}=DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow()=>Ahora;}
}
