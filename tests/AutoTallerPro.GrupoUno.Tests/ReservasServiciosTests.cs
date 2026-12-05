using AutoTallerPro.Servicios.Application.CasosDeUso;
using AutoTallerPro.Servicios.Application.Puertos;
using AutoTallerPro.Servicios.Domain.Reservas;
using AutoTallerPro.Servicios.Domain.Resultados;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ReservasServiciosTests
{
    internal static ContextoReserva Contexto() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new(TokensPrueba.Emisor, "actor-prueba"));
    [Theory] [InlineData(0)] [InlineData(-1)] [InlineData(int.MinValue)]
    public async Task CantidadInvalidaNoAccedeAPersistencia(int cantidad)
    {
        var puerto = new ReservasContadas(); var s = new ReservaServiciosServicio(puerto);
        var r = await s.ReservarAsync(new(Contexto(), [new(Guid.NewGuid(), cantidad)]), default);
        Assert.Equal("reserva.cantidad", r.Error!.Codigo); Assert.Equal(0, puerto.Llamadas);
    }
    [Fact] public async Task RechazaServicioRepetidoEIdentidadInvalida()
    {
        var puerto = new ReservasContadas(); var s = new ReservaServiciosServicio(puerto); var id = Guid.NewGuid();
        Assert.Equal("reserva.servicio_repetido", (await s.ReservarAsync(new(Contexto(), [new(id, 1), new(id, 1)]), default)).Error!.Codigo);
        Assert.False((await s.ReservarAsync(new(Contexto() with { Actor = new("", "") }, [new(id, 1)]), default)).EsExitoso);
        Assert.False((await s.LiberarAsync(Contexto() with { Version = 2 }, default)).EsExitoso);
        Assert.Equal(0, puerto.Llamadas);
    }
    [Fact] public async Task LaCapacidadNoEstaFijadaEnElCasoDeUso()
    {
        var puerto = new ReservasContadas(); var s = new ReservaServiciosServicio(puerto);
        await s.ReservarAsync(new(Contexto(), [new(Guid.NewGuid(), 27)]), default);
        Assert.Equal(1, puerto.Llamadas);
    }
    [Fact] public async Task OutboxExigeConfirmacionAntesDeMarcarPublicado()
    {
        var outbox = new OutboxMemoria(); var publicador = new Publicador(false);
        Assert.Equal(EstadoDespachoReserva.Publicado, await new DespachadorOutboxReservas(outbox, publicador).DespacharUnoAsync(default));
        Assert.True(outbox.Confirmado); Assert.Single(publicador.Eventos);
    }
    [Fact] public async Task FalloDePublicacionPosponeYConservaElIdentificador()
    {
        var outbox = new OutboxMemoria(); var publicador = new Publicador(true);
        var s = new DespachadorOutboxReservas(outbox, publicador);
        Assert.Equal(EstadoDespachoReserva.Reintentar, await s.DespacharUnoAsync(default));
        Assert.False(outbox.Confirmado); Assert.True(outbox.Pospuesto);
        publicador.Fallar = false;
        Assert.Equal(EstadoDespachoReserva.Publicado, await s.DespacharUnoAsync(default));
        Assert.Equal(publicador.Eventos[0], publicador.Eventos[1]);
    }
    private sealed class ReservasContadas : IReservasServicios
    {
        internal int Llamadas;
        public Task<Resultado<ComprobanteReserva>> ReservarAsync(SolicitudReserva s, CancellationToken ct)
        { Llamadas++; return Task.FromResult(Resultado<ComprobanteReserva>.Fallo("prueba", "Puerto de prueba.")); }
        public Task<Resultado<ComprobanteReserva>> LiberarAsync(ContextoReserva c, CancellationToken ct) => throw new NotSupportedException();
    }
    private sealed class OutboxMemoria : IOutboxReservas
    {
        internal bool Confirmado, Pospuesto;
        private readonly EntregaOutboxReserva entrega = new(new(Guid.NewGuid(), "Reservar", Contexto(), new(false, null, new("prueba", "Prueba", TipoError.Conflicto)), DateTimeOffset.UtcNow), Guid.NewGuid());
        public Task<EntregaOutboxReserva?> TomarAsync(CancellationToken ct) => Task.FromResult<EntregaOutboxReserva?>(Confirmado ? null : entrega);
        public Task<bool> ConfirmarAsync(EntregaOutboxReserva e, CancellationToken ct) { Confirmado = true; return Task.FromResult(true); }
        public Task PosponerAsync(EntregaOutboxReserva e, CancellationToken ct) { Pospuesto = true; return Task.CompletedTask; }
    }
    private sealed class Publicador(bool fallar) : IPublicadorResultadoReserva
    {
        internal bool Fallar = fallar;
        internal List<Guid> Eventos = [];
        public Task PublicarConfirmadoAsync(ResultadoMensajeReserva mensaje, CancellationToken ct)
        { Eventos.Add(mensaje.EventoId); if (Fallar) throw new IOException("Fallo simulado."); return Task.CompletedTask; }
    }
}
