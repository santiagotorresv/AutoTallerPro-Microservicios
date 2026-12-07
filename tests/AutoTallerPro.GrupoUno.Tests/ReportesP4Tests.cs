using AutoTallerPro.Reportes.Application.CasosDeUso;
using AutoTallerPro.Reportes.Application.Modelos;
using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Domain;
using AutoTallerPro.Reportes.Infrastructure.Documentos;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ReportesP4Tests
{
    private static readonly Guid OrdenId = Guid.NewGuid();
    private static readonly Guid CorrelacionId = Guid.NewGuid();
    private static readonly DateTimeOffset Fecha = new(2026, 12, 5, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ConfirmacionValidaGeneraComprobanteYRegistraExito()
    {
        var comprobantes = new ComprobantesFalso();
        var inbox = new InboxFalso();
        var bitacora = new BitacoraFalso();
        var generador = new GeneradorFalso(_ => "%PDF-1.4 prueba"u8.ToArray());
        var servicio = new GenerarComprobanteServicio(comprobantes, generador, inbox, bitacora, new RelojFijo(Fecha));

        await servicio.ProcesarAsync(Evento(), CancellationToken.None);

        var guardado = Assert.Single(comprobantes.Datos).Value;
        Assert.Equal(EstadoComprobante.Generado, guardado.Estado);
        Assert.Equal("%PDF-1.4 prueba"u8.ToArray(), guardado.Pdf);
        Assert.Equal(1, guardado.Intentos);
        Assert.Equal(1, generador.Llamadas);
        Assert.Equal("Procesado", inbox.Estado);
        Assert.Contains(bitacora.Registros, x => x.Resultado == "Exitoso" && x.Operacion == "GenerarR1");
    }

    [Fact]
    public async Task EventoInvalidoNoGeneraYQuedaAuditado()
    {
        var comprobantes = new ComprobantesFalso();
        var inbox = new InboxFalso();
        var bitacora = new BitacoraFalso();
        var generador = new GeneradorFalso(_ => throw new InvalidOperationException());
        var servicio = new GenerarComprobanteServicio(comprobantes, generador, inbox, bitacora, new RelojFijo(Fecha));
        var evento = Evento() with { Datos = Datos(total: 999m) };

        await servicio.ProcesarAsync(evento, CancellationToken.None);

        Assert.Empty(comprobantes.Datos);
        Assert.Equal(0, generador.Llamadas);
        Assert.Null(inbox.Estado);
        Assert.Contains(bitacora.Registros, x => x.Resultado == "contrato_invalido" && x.Codigo == "evento.invalido");
    }

    [Fact]
    public async Task MensajeDuplicadoNoRegeneraNiSobrescribe()
    {
        var comprobantes = new ComprobantesFalso();
        var inbox = new InboxFalso { Resultado = ResultadoInbox.Duplicado };
        var bitacora = new BitacoraFalso();
        var generador = new GeneradorFalso(_ => throw new InvalidOperationException());
        var servicio = new GenerarComprobanteServicio(comprobantes, generador, inbox, bitacora, new RelojFijo(Fecha));

        await servicio.ProcesarAsync(Evento(), CancellationToken.None);

        Assert.Empty(comprobantes.Datos);
        Assert.Equal(0, generador.Llamadas);
        Assert.Contains(bitacora.Registros, x => x.Resultado == "duplicado" && x.Codigo == "inbox.duplicado");
    }

    [Fact]
    public async Task ComprobanteYaGeneradoSeConservaYNoSeRegenera()
    {
        var comprobantes = new ComprobantesFalso();
        comprobantes.Datos[OrdenId] = new ComprobanteOrden(OrdenId, EstadoComprobante.Generado,
            "%PDF-1.4 original"u8.ToArray(), Fecha, new ActorReporte("https://id", "actor", "Actor"), CorrelacionId, 1, null);
        var inbox = new InboxFalso();
        var bitacora = new BitacoraFalso();
        var generador = new GeneradorFalso(_ => throw new InvalidOperationException());
        var servicio = new GenerarComprobanteServicio(comprobantes, generador, inbox, bitacora, new RelojFijo(Fecha));

        await servicio.ProcesarAsync(Evento(), CancellationToken.None);

        Assert.Equal("%PDF-1.4 original"u8.ToArray(), comprobantes.Datos[OrdenId].Pdf);
        Assert.Equal(0, generador.Llamadas);
        Assert.Equal("Procesado", inbox.Estado);
        Assert.Contains(bitacora.Registros, x => x.Resultado == "reutilizado" && x.Codigo == "r1.inmutable");
    }

    [Fact]
    public async Task FalloDelGeneradorMarcaComprobanteEInbox()
    {
        var comprobantes = new ComprobantesFalso();
        var inbox = new InboxFalso();
        var bitacora = new BitacoraFalso();
        var generador = new GeneradorFalso(_ => throw new InvalidOperationException("fallo de prueba"));
        var servicio = new GenerarComprobanteServicio(comprobantes, generador, inbox, bitacora, new RelojFijo(Fecha));

        await Assert.ThrowsAsync<InvalidOperationException>(() => servicio.ProcesarAsync(Evento(), CancellationToken.None));

        Assert.Equal(EstadoComprobante.Fallido, comprobantes.Datos[OrdenId].Estado);
        Assert.Equal("Fallido", inbox.Estado);
        Assert.Contains(bitacora.Registros, x => x.Resultado == "fallido" && x.Codigo == "r1.generacion");
    }

    [Fact]
    public async Task InboxOcupadoNoSeConfirmaComoDuplicado()
    {
        var comprobantes = new ComprobantesFalso();
        var inbox = new InboxFalso { Resultado = ResultadoInbox.Ocupado };
        var generador = new GeneradorFalso(_ => throw new InvalidOperationException());
        var servicio = new GenerarComprobanteServicio(comprobantes, generador, inbox, new BitacoraFalso(), new RelojFijo(Fecha));
        await Assert.ThrowsAsync<InvalidOperationException>(() => servicio.ProcesarAsync(Evento(), default));
        Assert.Null(inbox.Estado);
        Assert.Equal(0, generador.Llamadas);
    }

    [Theory]
    [InlineData("lectura")]
    [InlineData("pendiente")]
    public async Task FalloPrevioAlGeneradorLiberaInboxParaRedelivery(string etapa)
    {
        var comprobantes = new ComprobantesFalso { FallarEn = etapa };
        var inbox = new InboxFalso();
        var generador = new GeneradorFalso(_ => "%PDF-1.4 recuperado"u8.ToArray());
        var servicio = new GenerarComprobanteServicio(comprobantes, generador, inbox, new BitacoraFalso(), new RelojFijo(Fecha));
        var evento = Evento();
        await Assert.ThrowsAsync<IOException>(() => servicio.ProcesarAsync(evento, default));
        Assert.Equal("Fallido", inbox.Estado);
        Assert.Equal(0, generador.Llamadas);
        comprobantes.FallarEn = null;
        await servicio.ProcesarAsync(evento, default);
        Assert.Equal("Procesado", inbox.Estado);
        Assert.Equal(EstadoComprobante.Generado, comprobantes.Datos[OrdenId].Estado);
        Assert.Equal(1, generador.Llamadas);
    }

    [Fact]
    public async Task ConsultaDistingueGeneradoPendienteEInexistente()
    {
        var comprobantes = new ComprobantesFalso();
        var bitacora = new BitacoraFalso();
        var servicio = new ConsultarComprobanteServicio(comprobantes, bitacora, new RelojFijo(Fecha));
        var actor = new ActorReporte("https://id", "actor", "Actor");

        Assert.Equal(EstadoConsultaComprobante.Inexistente,
            (await servicio.ObtenerAsync(OrdenId, actor, CorrelacionId, CancellationToken.None)).Estado);

        comprobantes.Datos[OrdenId] = new ComprobanteOrden(OrdenId, EstadoComprobante.Pendiente, null, null,
            actor, CorrelacionId, 0, null);
        Assert.Equal(EstadoConsultaComprobante.Pendiente,
            (await servicio.ObtenerAsync(OrdenId, actor, CorrelacionId, CancellationToken.None)).Estado);

        comprobantes.Datos[OrdenId] = new ComprobanteOrden(OrdenId, EstadoComprobante.Generado,
            "%PDF-1.4"u8.ToArray(), Fecha, actor, CorrelacionId, 1, null);
        var resultado = await servicio.ObtenerAsync(OrdenId, actor, CorrelacionId, CancellationToken.None);
        Assert.Equal(EstadoConsultaComprobante.Generado, resultado.Estado);
        Assert.Equal("%PDF-1.4"u8.ToArray(), resultado.Pdf);
        Assert.Equal(3, bitacora.Registros.Count(x => x.Operacion == "ConsultarR1"));
    }

    [Fact]
    public void GeneradorQuestPdfProduceUnPdfConLosDatosDeLaOrden()
    {
        var generador = new GeneradorComprobanteQuestPdf(new RelojFijo(Fecha));

        var pdf = generador.Generar(Evento().Comprobante());

        Assert.True(pdf.AsSpan().StartsWith("%PDF-"u8));
        Assert.True(pdf.Length > 1000);
    }

    private static EventoConfirmacionOrden Evento() => new(Guid.NewGuid(), EventoConfirmacionOrden.TipoEsperado,
        EventoConfirmacionOrden.VersionEsperada, Fecha, "huella-de-prueba", CorrelacionId, OrdenId,
        new ActorReporte("https://identidad.ejemplo.invalid/realms/autotaller", "recepcionista", "Recepcionista"),
        Datos());

    private static DatosOrdenConfirmada Datos(decimal total = 116m) => new(
        "Cliente de prueba", "1234ABC", "Mecánico de prueba", Fecha, 100m, 16m, total,
        [new(Guid.NewGuid(), "Cambio de aceite", "Mantenimiento", 1, 100m, 100m)]);

    private sealed class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private sealed class ComprobantesFalso : IComprobantes
    {
        public Dictionary<Guid, ComprobanteOrden> Datos { get; } = [];
        public string? FallarEn { get; set; }

        public Task<ComprobanteOrden?> ObtenerAsync(Guid ordenId, CancellationToken ct)
            => FallarEn == "lectura" ? throw new IOException("lectura") : Task.FromResult(Datos.TryGetValue(ordenId, out var valor) ? valor : null);

        public Task GuardarPendienteAsync(Guid ordenId, ActorReporte actor, Guid correlacion, CancellationToken ct)
        {
            if (FallarEn == "pendiente") throw new IOException("pendiente");
            if (!Datos.ContainsKey(ordenId))
                Datos[ordenId] = new(ordenId, EstadoComprobante.Pendiente, null, null, actor, correlacion, 0, null);
            return Task.CompletedTask;
        }

        public Task GuardarGeneradoAsync(ComprobanteOrden comprobante, CancellationToken ct)
        {
            Datos[comprobante.OrdenId] = comprobante;
            return Task.CompletedTask;
        }

        public Task MarcarFallidoAsync(Guid ordenId, string error, CancellationToken ct)
        {
            if (!Datos.TryGetValue(ordenId, out var anterior)) return Task.CompletedTask;
            Datos[ordenId] = anterior with { Estado = EstadoComprobante.Fallido, UltimoError = error };
            return Task.CompletedTask;
        }
    }

    private sealed class InboxFalso : IInboxEventos
    {
        public ResultadoInbox Resultado { get; set; } = ResultadoInbox.Nuevo;
        public string? Estado { get; private set; }

        public Task<ResultadoInbox> RegistrarAsync(Guid messageId, string huella, Guid ordenId, CancellationToken ct)
            => Task.FromResult(Resultado);

        public Task MarcarProcesadoAsync(Guid messageId, CancellationToken ct)
        {
            Estado = "Procesado";
            return Task.CompletedTask;
        }

        public Task MarcarFallidoAsync(Guid messageId, string error, CancellationToken ct)
        {
            Estado = "Fallido";
            return Task.CompletedTask;
        }
    }

    private sealed class BitacoraFalso : IBitacoraReportes
    {
        public List<RegistroAuditoriaReporte> Registros { get; } = [];

        public Task RegistrarAsync(RegistroAuditoriaReporte registro, CancellationToken ct)
        {
            Registros.Add(registro);
            return Task.CompletedTask;
        }
    }

    private sealed class GeneradorFalso(Func<DatosComprobante, byte[]> generar) : IGeneradorComprobante
    {
        public int Llamadas { get; private set; }

        public byte[] Generar(DatosComprobante datos)
        {
            Llamadas++;
            return generar(datos);
        }
    }
}
