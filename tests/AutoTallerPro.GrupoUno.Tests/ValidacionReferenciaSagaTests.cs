using AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Domain;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ValidacionReferenciaSagaTests
{
    [Fact]
    public async Task ValidaLaReferenciaSinModificarClienteNiVehiculoYConservaActor()
    {
        var p = new Prueba();
        var r = await p.Servicio.ProcesarAsync(p.Solicitud, default);
        Assert.True(r.EsExitoso);
        Assert.True(r.Valor.Resultado.EsExitoso);
        Assert.Equal("evt.clientes-vehiculos.validado", r.Valor.Ruta);
        Assert.Equal(p.Solicitud.OrdenId, r.Valor.Contexto.ValidacionId);
        Assert.Equal(p.Solicitud.CorrelationId, r.Valor.Contexto.CorrelationId);
        Assert.Equal(p.Solicitud.Actor, r.Valor.Contexto.Actor);
        Assert.Equal(0, p.Clientes.Escrituras + p.Vehiculos.Escrituras);
        Assert.Single(p.Mensajes.Datos);
    }

    [Theory]
    [InlineData("cliente.ausente")]
    [InlineData("vehiculo.ausente")]
    [InlineData("referencia.propietario")]
    [InlineData("referencia.inactiva")]
    public async Task UnRechazoDeNegocioTambienSePersisteYSeResponde(string codigo)
    {
        var p = new Prueba();
        if (codigo == "cliente.ausente") p.Clientes.Datos.Clear();
        if (codigo == "vehiculo.ausente") p.Vehiculos.Datos.Clear();
        if (codigo == "referencia.propietario") p.Vehiculos.Datos[p.Vehiculo.Id] = p.VehiculoCon(Guid.NewGuid(), true);
        if (codigo == "referencia.inactiva") p.Vehiculos.Datos[p.Vehiculo.Id] = p.VehiculoCon(p.Cliente.Id, false);
        var r = await p.Servicio.ProcesarAsync(p.Solicitud, default);
        Assert.True(r.EsExitoso);
        Assert.False(r.Valor.Resultado.EsExitoso);
        Assert.Equal(codigo, r.Valor.Resultado.Error!.Codigo);
        Assert.Equal("evt.clientes-vehiculos.rechazado", r.Valor.Ruta);
        Assert.Single(p.Mensajes.Datos);
        Assert.Equal(0, p.Clientes.Escrituras + p.Vehiculos.Escrituras);
    }

    [Fact]
    public async Task RepetirElMensajeConservaLaRespuestaAunqueElCatalogoCambie()
    {
        var p = new Prueba();
        var original = (await p.Servicio.ProcesarAsync(p.Solicitud, default)).Valor;
        p.Clientes.Datos.Clear();
        var repetido = (await p.Servicio.ProcesarAsync(p.Solicitud, default)).Valor;
        Assert.Equal(original, repetido);
        Assert.Single(p.Mensajes.Datos);
        Assert.Equal(1, p.Mensajes.Escrituras);
    }

    [Fact]
    public async Task LosDosParticipantesValidanSoloSuEntidadYNoCompartenLaIdentidadDelMensaje()
    {
        var p = new Prueba();
        p.Vehiculos.Datos.Clear();
        var cliente = (await p.Servicio.ProcesarAsync(p.Solicitud, default, OperacionValidacion.ValidarCliente)).Valor;
        Assert.Equal("evt.clientes.validado", cliente.Ruta);
        Assert.Equal("mensaje.reutilizado", (await p.Servicio.ProcesarAsync(p.Solicitud, default,
            OperacionValidacion.ValidarVehiculo)).Error!.Codigo);

        p.Clientes.Datos.Clear();
        p.Vehiculos.Datos[p.Vehiculo.Id] = p.Vehiculo;
        var comandoVehiculo = p.Solicitud with { MessageId = Guid.NewGuid() };
        var vehiculo = (await p.Servicio.ProcesarAsync(comandoVehiculo, default, OperacionValidacion.ValidarVehiculo)).Valor;
        Assert.Equal("evt.vehiculos.validado", vehiculo.Ruta);
        Assert.Equal(cliente.Contexto, vehiculo.Contexto);
        Assert.Equal(2, p.Mensajes.Escrituras);
    }

    [Fact]
    public async Task ReutilizarMessageIdConOtroVehiculoOActorEsConflicto()
    {
        var p = new Prueba();
        await p.Servicio.ProcesarAsync(p.Solicitud, default);
        foreach (var otra in new[] { p.Solicitud with { VehiculoId = Guid.NewGuid() },
            p.Solicitud with { Actor = new("https://id", "otro") }, p.Solicitud with { CorrelationId = Guid.NewGuid() } })
            Assert.Equal("mensaje.reutilizado", (await p.Servicio.ProcesarAsync(otra, default)).Error!.Codigo);
        Assert.Equal(1, p.Mensajes.Escrituras);
    }

    [Fact]
    public async Task ContratosInvalidosNoConsultanNiPersisten()
    {
        var p = new Prueba();
        foreach (var invalida in new[] { p.Solicitud with { Version = 2 }, p.Solicitud with { MessageId = Guid.Empty },
            p.Solicitud with { OrdenId = Guid.Empty }, p.Solicitud with { Actor = null! },
            p.Solicitud with { Actor = new("https://id", " ") } })
            Assert.Equal("referencia.contrato", (await p.Servicio.ProcesarAsync(invalida, default)).Error!.Codigo);
        Assert.Empty(p.Mensajes.Datos);
    }

    private sealed class Prueba
    {
        public ClienteMemoria Clientes { get; } = new();
        public VehiculoMemoria Vehiculos { get; } = new();
        public MensajesMemoria Mensajes { get; } = new();
        public Cliente Cliente { get; } = AutoTallerPro.ClientesVehiculos.Domain.Cliente.Crear(Guid.NewGuid(), "1234567", "Ana Pérez", "71234567", null, true).Valor;
        public Vehiculo Vehiculo { get; }
        public SolicitudValidacionReferencia Solicitud { get; }
        public ValidarReferenciaSagaServicio Servicio => new(new(Clientes, Vehiculos), Mensajes, TimeProvider.System);
        public Prueba()
        {
            Vehiculo = VehiculoCon(Cliente.Id, true);
            Clientes.Datos[Cliente.Id] = Cliente;
            Vehiculos.Datos[Vehiculo.Id] = Vehiculo;
            Solicitud = new(Guid.NewGuid(), Guid.NewGuid(), Cliente.Id, Vehiculo.Id, Guid.NewGuid(), new("https://id", "recepcionista"));
        }
        public Vehiculo VehiculoCon(Guid cliente, bool activo) => AutoTallerPro.ClientesVehiculos.Domain.Vehiculo.Crear(
            Vehiculo?.Id ?? Guid.NewGuid(), cliente, "1234ABC", "Toyota", "Yaris", null, null, activo).Valor;
    }

    private sealed class MensajesMemoria : IValidacionesReferencia
    {
        public Dictionary<Guid, ValidacionReferenciaPersistida> Datos { get; } = [];
        public int Escrituras { get; private set; }
        public Task<ValidacionReferenciaPersistida?> ObtenerAsync(Guid id, CancellationToken ct) => Task.FromResult(Datos.GetValueOrDefault(id));
        public Task<Resultado<EventoValidacionReferencia>> GuardarAsync(SolicitudValidacionReferencia s, string huella,
            EventoValidacionReferencia evento, CancellationToken ct)
        {
            Datos.Add(s.MessageId, new(huella, evento)); Escrituras++;
            return Task.FromResult(Resultado<EventoValidacionReferencia>.Exito(evento));
        }
        public Task<IReadOnlyList<PublicacionReferencia>> ReclamarAsync(DateTimeOffset ahora, CancellationToken ct) => throw new NotSupportedException();
        public Task ConfirmarAsync(PublicacionReferencia p, DateTimeOffset ahora, CancellationToken ct) => throw new NotSupportedException();
        public Task ReintentarAsync(PublicacionReferencia p, DateTimeOffset ahora, CancellationToken ct) => throw new NotSupportedException();
    }
}
