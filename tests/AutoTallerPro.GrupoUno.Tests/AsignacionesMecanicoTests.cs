using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AutoTallerPro.Mecanicos.Application.CasosDeUso;
using AutoTallerPro.Mecanicos.Application.Puertos;
using AutoTallerPro.Mecanicos.Domain;
using AutoTallerPro.Mecanicos.Domain.Asignaciones;
using AutoTallerPro.Mecanicos.Domain.Resultados;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class AsignacionesMecanicoTests
{
    private static readonly string MecanicoA = "0123456789abcdef01234567";
    private static readonly string MecanicoB = "fedcba987654321001234567";
    private readonly AsignacionesMecanicoMemoria memoria = new();
    private AsignacionMecanicoServicio Servicio => new(memoria);

    public AsignacionesMecanicoTests() { memoria.Mecanicos.Add(MecanicoA); memoria.Mecanicos.Add(MecanicoB); }

    [Fact] public async Task AsignacionValidaReservaYPublicaUnSoloEvento()
    {
        var r = await Servicio.AsignarAsync(new(Contexto(mecanicoId: MecanicoA)), default);
        Assert.True(r.EsExitoso);
        Assert.Equal(EstadoAsignacion.Asignada, r.Valor.Estado);
        Assert.Single(memoria.Outbox);
        Assert.Single(memoria.Asignaciones);
    }

    [Fact] public async Task MensajeDuplicadoConservaResultadoYNoDuplicaOutbox()
    {
        var contexto = Contexto(mecanicoId: MecanicoA);
        var primero = await Servicio.AsignarAsync(new(contexto), default);
        var segundo = await Servicio.AsignarAsync(new(contexto), default);
        Assert.Equal(primero.Valor, segundo.Valor);
        Assert.Single(memoria.Outbox);
        Assert.Contains(memoria.Auditoria, x => x == "Asignar:Duplicado");
    }

    [Fact] public async Task MensajeReutilizadoConOtrosDatosEsConflicto()
    {
        var contexto = Contexto(mecanicoId: MecanicoA);
        await Servicio.AsignarAsync(new(contexto), default);
        var otro = contexto with { OrdenId = Guid.NewGuid() };
        var r = await Servicio.AsignarAsync(new(otro), default);
        Assert.Equal(TipoError.Conflicto, r.Error!.Tipo);
        Assert.Equal("mensaje.reutilizado", r.Error.Codigo);
    }

    [Fact] public async Task SegundoMecanicoParaLaMismaOrdenEsConflicto()
    {
        var primero = Contexto(mecanicoId: MecanicoA);
        await Servicio.AsignarAsync(new(primero), default);
        var segundo = primero with { MessageId = Guid.NewGuid(), OperacionId = Guid.NewGuid(), MecanicoId = MecanicoB };
        var r = await Servicio.AsignarAsync(new(segundo), default);
        Assert.Equal(TipoError.Conflicto, r.Error!.Tipo);
        Assert.Equal("asignacion.reutilizada", r.Error.Codigo);
    }

    [Fact] public async Task MecanicoOcupadoRechazaOtraOrden()
    {
        await Servicio.AsignarAsync(new(Contexto(mecanicoId: MecanicoA)), default);
        var r = await Servicio.AsignarAsync(new(Contexto(ordenId: Guid.NewGuid(), asignacionId: Guid.NewGuid(), mecanicoId: MecanicoA)), default);
        Assert.Equal(TipoError.Conflicto, r.Error!.Tipo);
        Assert.Equal("mecanico.ocupado", r.Error.Codigo);
    }

    [Fact] public async Task ReintentoConNuevoMensajePublicaNuevoEvento()
    {
        var ordenId = Guid.NewGuid();
        var asignacionId = Guid.NewGuid();
        var rechazo = await Servicio.AsignarAsync(new(Contexto(ordenId, asignacionId, "aaaaaaaaaaaaaaaaaaaaaaaa")), default);
        Assert.Equal("mecanico.ausente", rechazo.Error!.Codigo);
        var exito = await Servicio.AsignarAsync(new(Contexto(ordenId, asignacionId, MecanicoA)), default);
        Assert.True(exito.EsExitoso);
        Assert.Equal(2, memoria.Outbox.Count);
        Assert.Equal(2, memoria.Outbox.Select(x => x.EventoId).Distinct().Count());
    }

    [Fact] public async Task MecanicoInexistenteEsNoEncontrado()
    {
        var r = await Servicio.AsignarAsync(new(Contexto(mecanicoId: "aaaaaaaaaaaaaaaaaaaaaaaa")), default);
        Assert.Equal(TipoError.NoEncontrado, r.Error!.Tipo);
    }

    [Fact] public async Task LiberacionAnticipadaBloqueaAsignacionPosterior()
    {
        var contexto = Contexto(mecanicoId: null);
        var liberado = await Servicio.LiberarAsync(contexto, default);
        Assert.True(liberado.EsExitoso);
        Assert.Null(liberado.Valor.MecanicoId);
        var alta = await Servicio.AsignarAsync(new(Contexto(ordenId: contexto.OrdenId, asignacionId: contexto.AsignacionId, mecanicoId: MecanicoA)), default);
        Assert.Equal("asignacion.liberada", alta.Error!.Codigo);
    }

    [Fact] public async Task LiberarOrdenAsignadaDejaDisponibleAlMecanico()
    {
        var alta = Contexto(mecanicoId: MecanicoA);
        await Servicio.AsignarAsync(new(alta), default);
        var liberado = await Servicio.LiberarAsync(alta with { MessageId = Guid.NewGuid(), OperacionId = Guid.NewGuid() }, default);
        Assert.True(liberado.EsExitoso);
        Assert.Equal(EstadoAsignacion.Liberada, liberado.Valor.Estado);
        var otra = await Servicio.AsignarAsync(new(Contexto(ordenId: Guid.NewGuid(), asignacionId: Guid.NewGuid(), mecanicoId: MecanicoA)), default);
        Assert.True(otra.EsExitoso);
    }

    [Fact] public async Task LiberacionConOtraIdentidadEsConflicto()
    {
        var alta = Contexto(mecanicoId: MecanicoA);
        await Servicio.AsignarAsync(new(alta), default);
        var r = await Servicio.LiberarAsync(alta with { AsignacionId = Guid.NewGuid(), MessageId = Guid.NewGuid() }, default);
        Assert.Equal("asignacion.identidad", r.Error!.Codigo);
    }

    [Fact] public async Task ContextoInvalidoNoEscribe()
    {
        var contexto = Contexto(mecanicoId: MecanicoA) with { CorrelationId = Guid.Empty };
        var r = await Servicio.AsignarAsync(new(contexto), default);
        Assert.Equal(TipoError.Validacion, r.Error!.Tipo);
        Assert.Empty(memoria.Asignaciones);
        Assert.Empty(memoria.Outbox);
    }

    [Fact] public async Task LiberarValidaContextoYVersion()
    {
        var r = await Servicio.LiberarAsync(Contexto(mecanicoId: MecanicoA) with { Version = 2 }, default);
        Assert.Equal(TipoError.Validacion, r.Error!.Tipo);
    }

    private static ContextoAsignacion Contexto(Guid? ordenId = null, Guid? asignacionId = null, string? mecanicoId = null)
        => new(Guid.NewGuid(), ordenId ?? Guid.NewGuid(), asignacionId ?? Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            new IdentidadAuditoria("https://identidad.ejemplo.invalid/realms/autotaller", "usuario-saga"), mecanicoId);
}

internal sealed class AsignacionesMecanicoMemoria : IAsignacionesMecanico
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal readonly Dictionary<Guid, AsignacionMecanico> Asignaciones = [];
    internal readonly Dictionary<Guid, Entrada> Mensajes = [];
    internal readonly HashSet<string> Mecanicos = [];
    internal readonly List<ResultadoMensajeAsignacion> Outbox = [];
    internal readonly List<string> Auditoria = [];

    public Task<Resultado<ComprobanteAsignacion>> AsignarAsync(SolicitudAsignacion solicitud, CancellationToken ct)
    {
        var contexto = solicitud.Contexto;
        var huella = Huella("Asignar", contexto);
        if (Mensajes.TryGetValue(contexto.MessageId, out var previo))
        {
            if (previo.Huella != huella) return Task.FromResult(Resultado<ComprobanteAsignacion>.Fallo("mensaje.reutilizado", "Datos distintos.", TipoError.Conflicto));
            Auditoria.Add("Asignar:Duplicado");
            return Task.FromResult(previo.Evento.Resultado.ComoResultado());
        }
        Resultado<ComprobanteAsignacion> resultado;
        if (Asignaciones.TryGetValue(contexto.OrdenId, out var existente)) resultado = Resolver(existente, contexto);
        else if (!Mecanicos.Contains(contexto.MecanicoId!)) resultado = Resultado<ComprobanteAsignacion>.Fallo("mecanico.ausente", "No existe.", TipoError.NoEncontrado);
        else if (Asignaciones.Values.Any(x => x.Activa && x.MecanicoId == contexto.MecanicoId))
            resultado = Resultado<ComprobanteAsignacion>.Fallo("mecanico.ocupado", "Ocupado.", TipoError.Conflicto);
        else
        {
            var nueva = AsignacionMecanico.Crear(contexto.AsignacionId, contexto.OrdenId, contexto.MecanicoId!, contexto.Actor);
            Asignaciones[contexto.OrdenId] = nueva.Valor;
            resultado = Resultado<ComprobanteAsignacion>.Exito(new(contexto.OrdenId, contexto.AsignacionId, contexto.MecanicoId, EstadoAsignacion.Asignada));
        }
        Persistir(contexto, "Asignar", huella, resultado);
        return Task.FromResult(resultado);
    }

    public Task<Resultado<ComprobanteAsignacion>> LiberarAsync(ContextoAsignacion contexto, CancellationToken ct)
    {
        var huella = Huella("Liberar", contexto);
        if (Mensajes.TryGetValue(contexto.MessageId, out var previo))
        {
            if (previo.Huella != huella) return Task.FromResult(Resultado<ComprobanteAsignacion>.Fallo("mensaje.reutilizado", "Datos distintos.", TipoError.Conflicto));
            Auditoria.Add("Liberar:Duplicado");
            return Task.FromResult(previo.Evento.Resultado.ComoResultado());
        }
        if (!Asignaciones.TryGetValue(contexto.OrdenId, out var existente))
        {
            existente = AsignacionMecanico.LiberadaAnticipada(contexto.AsignacionId, contexto.OrdenId, contexto.MecanicoId, contexto.Actor, DateTimeOffset.UtcNow);
            Asignaciones[contexto.OrdenId] = existente;
        }
        Resultado<ComprobanteAsignacion> resultado;
        if (existente.AsignacionId != contexto.AsignacionId)
            resultado = Resultado<ComprobanteAsignacion>.Fallo("asignacion.identidad", "Otra identidad.", TipoError.Conflicto);
        else
        {
            if (existente.Activa) Asignaciones[contexto.OrdenId] = existente = existente.Liberar(contexto.Actor).Valor;
            resultado = Resultado<ComprobanteAsignacion>.Exito(new(existente.OrdenId, existente.AsignacionId, existente.MecanicoId, EstadoAsignacion.Liberada));
        }
        Persistir(contexto, "Liberar", huella, resultado);
        return Task.FromResult(resultado);
    }

    private static Resultado<ComprobanteAsignacion> Resolver(AsignacionMecanico existente, ContextoAsignacion contexto)
    {
        if (existente.AsignacionId != contexto.AsignacionId)
            return Resultado<ComprobanteAsignacion>.Fallo("asignacion.identidad", "Otra identidad.", TipoError.Conflicto);
        if (!existente.Activa)
            return Resultado<ComprobanteAsignacion>.Fallo("asignacion.liberada", "Liberada.", TipoError.Conflicto);
        if (existente.MecanicoId != contexto.MecanicoId)
            return Resultado<ComprobanteAsignacion>.Fallo("asignacion.reutilizada", "Otro mecánico.", TipoError.Conflicto);
        return Resultado<ComprobanteAsignacion>.Exito(new(existente.OrdenId, existente.AsignacionId, existente.MecanicoId, existente.Estado));
    }

    private void Persistir(ContextoAsignacion contexto, string operacion, string huella, Resultado<ComprobanteAsignacion> resultado)
    {
        var evento = new ResultadoMensajeAsignacion(Guid.NewGuid(), operacion, contexto, RespuestaAsignacionPersistida.De(resultado), DateTimeOffset.UtcNow);
        Mensajes[contexto.MessageId] = new(huella, evento);
        if (!Outbox.Any(x => x.EventoId == evento.EventoId)) Outbox.Add(evento);
        Auditoria.Add($"{operacion}:{(resultado.EsExitoso ? "Exitoso" : resultado.Error!.Codigo)}");
    }

    private static string Huella(string operacion, ContextoAsignacion contexto)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { operacion, contexto }, Json))));

    internal sealed record Entrada(string Huella, ResultadoMensajeAsignacion Evento);
}
