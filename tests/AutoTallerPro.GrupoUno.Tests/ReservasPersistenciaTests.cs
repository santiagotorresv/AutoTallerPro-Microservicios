using System.Text.Json;
using MySqlConnector;
using AutoTallerPro.Servicios.Application.CasosDeUso;
using AutoTallerPro.Servicios.Application.Puertos;
using AutoTallerPro.Servicios.Domain.Reservas;
using AutoTallerPro.Servicios.Infrastructure.Reservas;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ReservasMySqlFactAttribute : FactAttribute
{
    public ReservasMySqlFactAttribute()
    { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("P2_MYSQL_PRUEBAS"))) Skip = "Ejecute scripts/primera-instancia/verificar_reservas.py para usar un MySQL temporal."; }
}
public sealed class ReservasPersistenciaTests : IAsyncLifetime
{
    private string cadena = "";
    private ReservaServiciosServicio Servicio => new(new ReservasServiciosMySql(new(cadena)));
    private OutboxReservasMySql Outbox => new(new(cadena));
    public async Task InitializeAsync()
    {
        cadena = Environment.GetEnvironmentVariable("P2_MYSQL_PRUEBAS")!;
        var c = new MySqlConnectionStringBuilder(cadena);
        if (!c.Database.StartsWith("test_p2_sagas_", StringComparison.Ordinal) || c.Server != "127.0.0.1")
            throw new InvalidOperationException("Solo se permiten bases temporales test_p2_sagas_ en loopback.");
        foreach (var nombre in new[] { "001_catalogo_servicios.sql", "002_auditoria_catalogo_servicios.sql", "003_identidad_auditoria_servicios.sql" })
            await AplicarEsquema(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", nombre)));
        await AplicarEsquema(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "SqlPropuesta", "001_reservas_servicios.sql")));
    }
    public Task DisposeAsync() => Task.CompletedTask;

    [ReservasMySqlFact] public async Task ReservaPersisteEfectoMensajeAuditoriaYOutboxEnUnaTransaccion()
    {
        var id = await CrearServicio(10); var ctx = ReservasServiciosTests.Contexto();
        var r = await Servicio.ReservarAsync(new(ctx, [new(id, 3)]), default);
        Assert.True(r.EsExitoso); Assert.Equal(7, await Disponible(id)); Assert.Equal(3, r.Valor.Servicios.Single().Cantidad);
        Assert.Equal(1, await Escalar("SELECT count(*) FROM mensajes_reserva WHERE message_id=@id", ("id", ctx.MessageId)));
        Assert.Equal(1, await Escalar("SELECT count(*) FROM outbox_reserva WHERE message_id=@id", ("id", ctx.MessageId)));
        Assert.Equal(1, await Escalar("SELECT count(*) FROM auditoria_reserva WHERE orden_id=@orden AND actor_sujeto=@actor AND correlation_id=@correlacion AND operacion_id=@operacion", ("orden", ctx.OrdenId), ("actor", ctx.Actor.Sujeto), ("correlacion", ctx.CorrelationId), ("operacion", ctx.OperacionId)));
        var json = await Texto("SELECT payload FROM outbox_reserva WHERE message_id=@id", ("id", ctx.MessageId));
        var evento = JsonSerializer.Deserialize<ResultadoMensajeReserva>(json)!;
        Assert.Equal(ctx, evento.Contexto); Assert.Equal(ctx.OrdenId, evento.Resultado.Valor!.OrdenId);
    }
    [ReservasMySqlFact] public async Task LoteSinCupoNoConsumeParcialmenteYConservaRechazo()
    {
        var a = await CrearServicio(10); var b = await CrearServicio(0); var ctx = ReservasServiciosTests.Contexto();
        var r = await Servicio.ReservarAsync(new(ctx, [new(a, 3), new(b, 1)]), default);
        Assert.Equal("reserva.sin_cupo", r.Error!.Codigo); Assert.Equal(10, await Disponible(a));
        Assert.Equal(0, await Escalar("SELECT count(*) FROM detalle_reserva WHERE reserva_id=@id", ("id", ctx.ReservaId)));
        await Ejecutar("UPDATE capacidad_servicio SET capacidad=5,disponible=5 WHERE servicio_id=@id", ("id", b));
        var repetido = await Servicio.ReservarAsync(new(ctx with { MessageId = Guid.NewGuid() }, [new(a, 3), new(b, 1)]), default);
        Assert.Equal("reserva.sin_cupo", repetido.Error!.Codigo); Assert.Equal(10, await Disponible(a));
    }
    [ReservasMySqlFact] public async Task MensajeRepetidoYReintentoDeNegocioNoDuplicanEfectos()
    {
        var id = await CrearServicio(10); var ctx = ReservasServiciosTests.Contexto(); var solicitud = new SolicitudReserva(ctx, [new(id, 3)]);
        var resultados = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Servicio.ReservarAsync(solicitud, default)));
        Assert.All(resultados, r => Assert.True(r.EsExitoso)); Assert.Equal(7, await Disponible(id));
        Assert.True((await Servicio.ReservarAsync(solicitud with { Contexto = ctx with { MessageId = Guid.NewGuid(), OperacionId = Guid.NewGuid() } }, default)).EsExitoso);
        Assert.Equal(7, await Disponible(id));
        Assert.Equal("mensaje.reutilizado", (await Servicio.ReservarAsync(solicitud with { Servicios = [new(id, 4)] }, default)).Error!.Codigo);
        Assert.Equal("reserva.reutilizada", (await Servicio.ReservarAsync(new(ctx with { MessageId = Guid.NewGuid() }, [new(id, 4)]), default)).Error!.Codigo);
        Assert.Equal(7, await Disponible(id));
    }
    [ReservasMySqlFact] public async Task VeinteReservasConcurrentesNoExcedenDiezCupos()
    {
        var id = await CrearServicio(10);
        var resultados = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Servicio.ReservarAsync(new(ReservasServiciosTests.Contexto(), [new(id, 1)]), default)));
        Assert.Equal(10, resultados.Count(x => x.EsExitoso)); Assert.Equal(10, resultados.Count(x => x.Error?.Codigo == "reserva.sin_cupo"));
        Assert.Equal(0, await Disponible(id));
        Assert.Equal(10, await Escalar("SELECT sum(cantidad) FROM detalle_reserva WHERE servicio_id=@id", ("id", id)));
    }
    [ReservasMySqlFact] public async Task LiberacionSoloRestauraLaReservaOriginalYEsIdempotente()
    {
        var id = await CrearServicio(10); var a = ReservasServiciosTests.Contexto(); var b = ReservasServiciosTests.Contexto();
        await Servicio.ReservarAsync(new(a, [new(id, 3)]), default); await Servicio.ReservarAsync(new(b, [new(id, 2)]), default);
        var liberar = a with { MessageId = Guid.NewGuid(), OperacionId = Guid.NewGuid() };
        var r = await Servicio.LiberarAsync(liberar, default);
        Assert.Equal(EstadoReserva.Liberada, r.Valor.Estado); Assert.Equal(8, await Disponible(id));
        Assert.True((await Servicio.LiberarAsync(liberar, default)).EsExitoso);
        Assert.True((await Servicio.LiberarAsync(liberar with { MessageId = Guid.NewGuid() }, default)).EsExitoso);
        Assert.Equal(8, await Disponible(id));
        Assert.Equal(2, await Escalar("SELECT sum(cantidad) FROM detalle_reserva WHERE reserva_id=@id", ("id", b.ReservaId)));
        Assert.Equal(3, await Escalar("SELECT sum(cantidad) FROM detalle_reserva WHERE reserva_id=@id", ("id", a.ReservaId)));
    }
    [ReservasMySqlFact] public async Task OrdenAjenaNoLiberaYCambioDeReservaNoConsume()
    {
        var id = await CrearServicio(7); var ctx = ReservasServiciosTests.Contexto();
        await Servicio.ReservarAsync(new(ctx, [new(id, 2)]), default);
        var ajena = ctx with { OrdenId = Guid.NewGuid(), MessageId = Guid.NewGuid() };
        Assert.Equal("reserva.identidad", (await Servicio.LiberarAsync(ajena, default)).Error!.Codigo); Assert.Equal(5, await Disponible(id));
        Assert.Equal("reserva.identidad", (await Servicio.ReservarAsync(new(ctx with { ReservaId = Guid.NewGuid(), MessageId = Guid.NewGuid() }, [new(id, 2)]), default)).Error!.Codigo);
        Assert.Equal(5, await Disponible(id));
    }
    [ReservasMySqlFact] public async Task CompensacionAnticipadaImpideQueUnaReservaTardiaConsuma()
    {
        var id = await CrearServicio(10); var ctx = ReservasServiciosTests.Contexto();
        var liberada = await Servicio.LiberarAsync(ctx, default);
        Assert.True(liberada.EsExitoso); Assert.Empty(liberada.Valor.Servicios); Assert.Equal(10, await Disponible(id));
        var tardia = await Servicio.ReservarAsync(new(ctx with { MessageId = Guid.NewGuid() }, [new(id, 3)]), default);
        Assert.Equal("reserva.liberada", tardia.Error!.Codigo); Assert.Equal(10, await Disponible(id));
    }
    [ReservasMySqlFact] public async Task ServicioInexistenteInactivoOSinCapacidadNoConsume()
    {
        foreach (var modo in new[] { "ausente", "inactivo", "sinconfigurar", "categoria_inactiva" })
        {
            var id = modo == "ausente" ? Guid.NewGuid() : await CrearServicio(modo == "sinconfigurar" ? null : 4);
            if (modo == "inactivo") await Ejecutar("UPDATE servicios SET activo=0 WHERE id=@id", ("id", id));
            if (modo == "categoria_inactiva") await Ejecutar("UPDATE categorias_servicio SET activo=0 WHERE id=(SELECT categoriaservicioid FROM servicios WHERE id=@id)", ("id", id));
            var r = await Servicio.ReservarAsync(new(ReservasServiciosTests.Contexto(), [new(id, 1)]), default);
            Assert.False(r.EsExitoso);
            Assert.Equal(modo switch { "ausente" => "servicio.ausente", "sinconfigurar" => "reserva.capacidad_no_configurada", _ => "servicio.inactivo" }, r.Error!.Codigo);
            if (modo is "inactivo" or "categoria_inactiva") Assert.Equal(4, await Disponible(id));
        }
    }
    [ReservasMySqlFact] public async Task FalloAntesDelCommitRevierteTodoYPermiteReintento()
    {
        var id = await CrearServicio(10); var ctx = ReservasServiciosTests.Contexto();
        var restriccion = "fallo_" + Guid.NewGuid().ToString("N");
        await Ejecutar($"ALTER TABLE outbox_reserva ADD CONSTRAINT {restriccion} CHECK (message_id<>'{ctx.MessageId}')");
        try
        {
            await Assert.ThrowsAsync<MySqlException>(() => Servicio.ReservarAsync(new(ctx, [new(id, 3)]), default));
            Assert.Equal(10, await Disponible(id));
            Assert.Equal(0, await Escalar("SELECT count(*) FROM reservas_orden WHERE orden_id=@id", ("id", ctx.OrdenId)));
            Assert.Equal(0, await Escalar("SELECT count(*) FROM mensajes_reserva WHERE message_id=@id", ("id", ctx.MessageId)));
            Assert.Equal(0, await Escalar("SELECT count(*) FROM auditoria_reserva WHERE message_id=@id", ("id", ctx.MessageId)));
        }
        finally { await Ejecutar($"ALTER TABLE outbox_reserva DROP CHECK {restriccion}"); }
        Assert.True((await Servicio.ReservarAsync(new(ctx, [new(id, 3)]), default)).EsExitoso); Assert.Equal(7, await Disponible(id));
    }
    [ReservasMySqlFact] public async Task OutboxConArrendamientoReintentaElMismoEventoTrasFalloDePublicacion()
    {
        // Retira de la cola únicamente publicaciones de otras pruebas del mismo contenedor temporal.
        while (await Outbox.TomarAsync(default) is { } previa) Assert.True(await Outbox.ConfirmarAsync(previa, default));
        var id = await CrearServicio(10); var ctx = ReservasServiciosTests.Contexto();
        await Servicio.ReservarAsync(new(ctx, [new(id, 3)]), default);
        var entregas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Outbox.TomarAsync(default)));
        var entrega = Assert.Single(entregas.OfType<EntregaOutboxReserva>());
        Assert.Equal(ctx.MessageId, entrega.Mensaje.Contexto.MessageId);
        Assert.False(await Outbox.ConfirmarAsync(entrega with { Arrendamiento = Guid.NewGuid() }, default));
        await Ejecutar("UPDATE outbox_reserva SET disponible_utc=UTC_TIMESTAMP(6) WHERE id=@id", ("id", entrega.Mensaje.EventoId));
        var publicador = new PublicadorConFallo(); var despachador = new DespachadorOutboxReservas(Outbox, publicador);
        Assert.Equal(EstadoDespachoReserva.Reintentar, await despachador.DespacharUnoAsync(default));
        Assert.Equal(0, await Escalar("SELECT count(*) FROM outbox_reserva WHERE message_id=@id AND publicado_utc IS NOT NULL", ("id", ctx.MessageId)));
        await Ejecutar("UPDATE outbox_reserva SET disponible_utc=UTC_TIMESTAMP(6) WHERE message_id=@id", ("id", ctx.MessageId));
        publicador.Fallar = false;
        Assert.Equal(EstadoDespachoReserva.Publicado, await despachador.DespacharUnoAsync(default));
        Assert.Equal(publicador.Eventos[0], publicador.Eventos[1]); Assert.Equal(entrega.Mensaje.EventoId, publicador.Eventos[0]);
        Assert.Equal(7, await Disponible(id));
    }
    [ReservasMySqlFact] public async Task LiberacionesConcurrentesNoDevuelvenCupoDosVeces()
    {
        var id = await CrearServicio(19); var ctx = ReservasServiciosTests.Contexto();
        await Servicio.ReservarAsync(new(ctx, [new(id, 4)]), default);
        var resultados = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Servicio.LiberarAsync(ctx with { MessageId = Guid.NewGuid(), OperacionId = Guid.NewGuid() }, default)));
        Assert.All(resultados, x => Assert.True(x.EsExitoso)); Assert.Equal(19, await Disponible(id));
        Assert.Equal(4, await Escalar("SELECT sum(cantidad) FROM detalle_reserva WHERE reserva_id=@id", ("id", ctx.ReservaId)));
    }
    private async Task<Guid> CrearServicio(int? capacidad)
    {
        var cat = Guid.NewGuid(); var id = Guid.NewGuid();
        await Ejecutar("INSERT INTO categorias_servicio(id,nombre,activo,fecharegistro,fechaactualizacion) VALUES(@id,@nombre,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6))", ("id", cat), ("nombre", "Cat " + cat.ToString("N")));
        await Ejecutar("INSERT INTO servicios(id,categoriaservicioid,nombre,preciobase,duracionestimada,activo,fecharegistro,fechaactualizacion) VALUES(@id,@cat,@nombre,100,30,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6))", ("id", id), ("cat", cat), ("nombre", "Serv " + id.ToString("N")));
        if (capacidad.HasValue) await Ejecutar("INSERT INTO capacidad_servicio(servicio_id,capacidad,disponible) VALUES(@id,@cap,@cap)", ("id", id), ("cap", capacidad.Value));
        return id;
    }
    private async Task AplicarEsquema(string sql)
    {
        var opciones = new MySqlConnectionStringBuilder(cadena) { AllowUserVariables = true };
        await using var c = new MySqlConnection(opciones.ConnectionString); await c.OpenAsync();
        await using var cmd = c.CreateCommand(); cmd.CommandText = sql; await cmd.ExecuteNonQueryAsync();
    }
    private Task<long> Disponible(Guid id) => Escalar("SELECT disponible FROM capacidad_servicio WHERE servicio_id=@id", ("id", id));
    private async Task<long> Escalar(string sql, params (string, object)[] parametros) => Convert.ToInt64(await Valor(sql, parametros));
    private async Task<string> Texto(string sql, params (string, object)[] parametros) => Convert.ToString(await Valor(sql, parametros))!;
    private async Task<object?> Valor(string sql, params (string, object)[] parametros)
    {
        await using var c = new MySqlConnection(cadena); await c.OpenAsync(); await using var cmd = c.CreateCommand(); cmd.CommandText = sql;
        foreach (var (k, v) in parametros) cmd.Parameters.AddWithValue("@" + k, v is Guid g ? g.ToString() : v);
        return await cmd.ExecuteScalarAsync();
    }
    private async Task Ejecutar(string sql, params (string, object)[] parametros)
    {
        await using var c = new MySqlConnection(cadena); await c.OpenAsync(); await using var cmd = c.CreateCommand(); cmd.CommandText = sql;
        foreach (var (k, v) in parametros) cmd.Parameters.AddWithValue("@" + k, v is Guid g ? g.ToString() : v);
        await cmd.ExecuteNonQueryAsync();
    }
    private sealed class PublicadorConFallo : IPublicadorResultadoReserva
    {
        internal bool Fallar = true; internal List<Guid> Eventos = [];
        public Task PublicarConfirmadoAsync(ResultadoMensajeReserva mensaje, CancellationToken ct)
        { Eventos.Add(mensaje.EventoId); if (Fallar) throw new IOException("Confirmación simulada perdida."); return Task.CompletedTask; }
    }
}
