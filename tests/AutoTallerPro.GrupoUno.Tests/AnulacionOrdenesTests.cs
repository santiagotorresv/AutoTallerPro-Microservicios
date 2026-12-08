using AutoTallerPro.AnulacionOrdenes.Application.CasosDeUso;
using AutoTallerPro.AnulacionOrdenes.Application.Modelos;
using AutoTallerPro.AnulacionOrdenes.Application.Puertos;
using AutoTallerPro.AnulacionOrdenes.Application.Resultados;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class AnulacionOrdenesTests
{
    private static readonly ActorAnulacion Actor = new("https://identidad.ejemplo.invalid/realms/autotaller", "usuario-admin");
    private readonly OrdenesAnulacionMemoria ordenes = new();
    private readonly CompensacionesFake compensaciones = new();
    private readonly BitacoraAnulacionFake bitacora = new();
    private AnularOrdenServicio Anular => new(ordenes, compensaciones, bitacora);
    private CompensarAltaFallidaServicio Compensar => new(ordenes, compensaciones, bitacora);

    [Fact] public async Task AnularConfirmadaConAmbasConfirmacionesQuedaAnulada()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Confirmada;
        var correlacionHttp = Guid.NewGuid().ToString("D");
        var r = await Anular.AnularAsync(new(id, Actor, correlacionHttp), default);
        Assert.True(r.EsExitoso);
        Assert.Equal(correlacionHttp, r.Valor.CorrelationId);
        Assert.Equal(EstadoOrden.Anulada, r.Valor.Estado);
        Assert.Equal(EstadoOrden.Anulada, ordenes.Estados[id]);
        Assert.Equal((1, 1), (compensaciones.Servicios, compensaciones.Mecanicos));
        Assert.Contains(bitacora.Registros, x => x.Resultado == "Anulando");
        Assert.Contains(bitacora.Registros, x => x.Resultado == "Anulada");
        Assert.All(bitacora.Registros, x =>
        {
            Assert.Equal(correlacionHttp, x.CorrelationId);
            Assert.Equal(id, x.OrdenId);
            Assert.Equal(Actor, x.Actor);
        });
    }

    [Fact] public async Task AnularConFalloDeServiciosQuedaAnulandoYReintenta()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Confirmada;
        compensaciones.ServiciosOk = false;
        var primera = await Anular.AnularAsync(new(id, Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(EstadoOrden.Anulando, primera.Valor.Estado);
        Assert.Equal(EstadoOrden.Anulando, ordenes.Estados[id]);
        compensaciones.ServiciosOk = true;
        var segunda = await Anular.AnularAsync(new(id, Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(EstadoOrden.Anulada, segunda.Valor.Estado);
        Assert.Equal(2, compensaciones.Servicios);
    }

    [Theory] [InlineData(EstadoOrden.Pendiente)] [InlineData(EstadoOrden.Rechazada)] [InlineData(EstadoOrden.Compensando)]
    public async Task AnularOrdenNoConfirmadaEsConflicto(EstadoOrden estado)
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = estado;
        var r = await Anular.AnularAsync(new(id, Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(TipoErrorAnulacion.Conflicto, r.Error!.Tipo);
        Assert.Equal(0, compensaciones.Servicios);
    }

    [Fact] public async Task AnularUsaLosIdentificadoresPersistidosParaCompensar()
    {
        var id = Guid.NewGuid(); var reserva = Guid.NewGuid(); var asignacion = Guid.NewGuid();
        ordenes.Estados[id] = EstadoOrden.Confirmada; ordenes.Recursos[id] = (reserva, asignacion);
        await Anular.AnularAsync(new(id, Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal((reserva, asignacion), (compensaciones.UltimaReserva, compensaciones.UltimaAsignacion));
    }

    [Fact] public async Task AnularOrdenAusenteEsNoEncontrado()
    {
        var r = await Anular.AnularAsync(new(Guid.NewGuid(), Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(TipoErrorAnulacion.NoEncontrado, r.Error!.Tipo);
    }

    [Fact] public async Task AnularAnuladaEsIdempotenteYNoCompensaDeNuevo()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Anulada;
        var r = await Anular.AnularAsync(new(id, Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(EstadoOrden.Anulada, r.Valor.Estado);
        Assert.Equal((0, 0), (compensaciones.Servicios, compensaciones.Mecanicos));
    }

    [Fact] public async Task AnularRequiereIdentidadYCorrelacion()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Confirmada;
        var sinActor = await Anular.AnularAsync(new(id, new("", ""), Guid.NewGuid().ToString("D")), default);
        Assert.Equal(TipoErrorAnulacion.NoAutorizado, sinActor.Error!.Tipo);
        var sinCorrelacion = await Anular.AnularAsync(new(id, Actor, "no-es-uuid"), default);
        Assert.Equal(TipoErrorAnulacion.Validacion, sinCorrelacion.Error!.Tipo);
    }

    [Fact] public async Task AnularConExcepcionDeCompensacionQuedaAnulando()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Confirmada;
        compensaciones.LanzarServicios = true;
        var r = await Anular.AnularAsync(new(id, Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(EstadoOrden.Anulando, r.Valor.Estado);
        Assert.Contains(bitacora.Registros, x => x.Resultado == "Anulando:servicios.no_disponible");
    }

    [Fact] public async Task AnularConExcepcionDeMecanicosQuedaAnulando()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Confirmada;
        compensaciones.LanzarMecanicos = true;
        var r = await Anular.AnularAsync(new(id, Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(EstadoOrden.Anulando, r.Valor.Estado);
        Assert.Contains(bitacora.Registros, x => x.Resultado == "Anulando:mecanicos.no_disponible");
    }

    [Fact] public async Task CompensarPendienteConExitoQuedaRechazada()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Pendiente;
        var r = await Compensar.CompensarAsync(new(id, Guid.NewGuid(), Guid.NewGuid(), Actor, Guid.NewGuid().ToString("D")), default);
        Assert.True(r.EsExitoso);
        Assert.Equal(EstadoOrden.Rechazada, r.Valor.Estado);
        Assert.Equal(EstadoOrden.Rechazada, ordenes.Estados[id]);
        Assert.Contains(bitacora.Registros, x => x.Operacion == "CompensarAlta" && x.Resultado == "Rechazada");
    }

    [Fact] public async Task CompensarConFalloQuedaCompensandoYReintenta()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Pendiente;
        compensaciones.MecanicosOk = false;
        var primera = await Compensar.CompensarAsync(new(id, null, Guid.NewGuid(), Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(EstadoOrden.Compensando, primera.Valor.Estado);
        Assert.Equal(EstadoOrden.Compensando, ordenes.Estados[id]);
        compensaciones.MecanicosOk = true;
        var segunda = await Compensar.CompensarAsync(new(id, null, Guid.NewGuid(), Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(EstadoOrden.Rechazada, segunda.Valor.Estado);
    }

    [Fact] public async Task CompensarOrdenConfirmadaEsConflicto()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Confirmada;
        var r = await Compensar.CompensarAsync(new(id, null, null, Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(TipoErrorAnulacion.Conflicto, r.Error!.Tipo);
    }

    [Fact] public async Task CompensarRechazadaEsIdempotente()
    {
        var id = Guid.NewGuid(); ordenes.Estados[id] = EstadoOrden.Rechazada;
        var r = await Compensar.CompensarAsync(new(id, null, null, Actor, Guid.NewGuid().ToString("D")), default);
        Assert.Equal(EstadoOrden.Rechazada, r.Valor.Estado);
        Assert.Equal((0, 0), (compensaciones.Servicios, compensaciones.Mecanicos));
    }
}

internal sealed class OrdenesAnulacionMemoria : IOrdenesAnulacion
{
    internal readonly Dictionary<Guid, EstadoOrden> Estados = [];
    internal readonly Dictionary<Guid, (Guid? Reserva, Guid? Asignacion)> Recursos = [];
    public Task<OrdenAnulacion?> ObtenerAsync(Guid ordenId, CancellationToken ct)
    {
        if (!Estados.TryGetValue(ordenId, out var estado)) return Task.FromResult<OrdenAnulacion?>(null);
        var recursos = Recursos.GetValueOrDefault(ordenId);
        return Task.FromResult<OrdenAnulacion?>(new(ordenId, estado, null, recursos.Reserva, recursos.Asignacion));
    }
    public Task<bool> MarcarAnulandoAsync(Guid ordenId, string correlationId, CancellationToken ct)
    {
        if (!Estados.TryGetValue(ordenId, out var estado) || estado != EstadoOrden.Confirmada) return Task.FromResult(false);
        Estados[ordenId] = EstadoOrden.Anulando; return Task.FromResult(true);
    }
    public Task MarcarAnuladaAsync(Guid ordenId, string correlationId, CancellationToken ct) { Estados[ordenId] = EstadoOrden.Anulada; return Task.CompletedTask; }
    public Task<bool> MarcarCompensandoAsync(Guid ordenId, string correlationId, CancellationToken ct)
    {
        if (!Estados.TryGetValue(ordenId, out var estado) || estado is not (EstadoOrden.Pendiente or EstadoOrden.Compensando)) return Task.FromResult(false);
        Estados[ordenId] = EstadoOrden.Compensando;
        return Task.FromResult(true);
    }
    public Task MarcarRechazadaAsync(Guid ordenId, string correlationId, CancellationToken ct) { Estados[ordenId] = EstadoOrden.Rechazada; return Task.CompletedTask; }
}

internal sealed class CompensacionesFake : ICompensacionesSaga
{
    internal bool ServiciosOk = true; internal bool MecanicosOk = true;
    internal bool LanzarServicios; internal bool LanzarMecanicos;
    internal int Servicios; internal int Mecanicos;
    internal Guid? UltimaReserva; internal Guid? UltimaAsignacion;
    public Task<ConfirmacionLiberacion> LiberarServiciosAsync(Guid ordenId, Guid? reservaId, string correlationId, CancellationToken ct)
    {
        Servicios++; UltimaReserva = reservaId;
        if (LanzarServicios) throw new InvalidOperationException("fallo simulado");
        return Task.FromResult(new ConfirmacionLiberacion("servicios", reservaId ?? ordenId, ServiciosOk, ServiciosOk ? null : "servicios.no_disponible"));
    }
    public Task<ConfirmacionLiberacion> LiberarMecanicosAsync(Guid ordenId, Guid? asignacionId, string correlationId, CancellationToken ct)
    {
        Mecanicos++; UltimaAsignacion = asignacionId;
        if (LanzarMecanicos) throw new InvalidOperationException("fallo simulado");
        return Task.FromResult(new ConfirmacionLiberacion("mecanicos", asignacionId ?? ordenId, MecanicosOk, MecanicosOk ? null : "mecanicos.no_disponible"));
    }
}

internal sealed class BitacoraAnulacionFake : IBitacoraAnulacion
{
    internal readonly List<RegistroAnulacion> Registros = [];
    public Task RegistrarAsync(RegistroAnulacion registro, CancellationToken ct) { Registros.Add(registro); return Task.CompletedTask; }
}
