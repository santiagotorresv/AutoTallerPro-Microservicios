using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
using AutoTallerPro.Ordenes.Application.CasosDeUso;
using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Application.Puertos;
using AutoTallerPro.Ordenes.Domain;
using AutoTallerPro.Ordenes.Domain.Resultados;
using AutoTallerPro.Ordenes.Infrastructure.Anulacion;
using ServicioCatalogo = AutoTallerPro.Ordenes.Application.Modelos.ServicioCatalogo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
namespace AutoTallerPro.GrupoUno.Tests;

// P6: saga orquestada de Órdenes con dobles en memoria (sin PostgreSQL ni RabbitMQ).
public sealed class OrdenesSagaTests
{
    private static readonly Guid ClienteId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid VehiculoId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ServicioA = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ServicioB = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private const string MecanicoId = "65a1b2c3d4e5f60718293a4b";
    private static readonly IdentidadAuditoria Actor = new(TokensPrueba.Emisor, "usuario-prueba", "prueba");

    [Fact]
    public async Task CaminoFelizReservaAsignaYConfirmaConEventoR1()
    {
        var p = new Prueba();
        var alta = await p.CrearAsync();
        Assert.Equal(EstadoOrden.Pendiente, alta.Estado);
        var orden = p.Repositorio.Ordenes[alta.OrdenId];
        Assert.Equal(250m, orden.Total);
        Assert.Equal(FabricaMensajes.ValidarCliente, Assert.Single(p.Repositorio.Outbox).RoutingKey);
        Assert.Equal("ClienteValidado", await p.ResponderAsync(orden, Participante.Clientes, OperacionPaso.Validar, true));
        Assert.Equal(PasoSaga.ValidarVehiculo, p.Repositorio.Ordenes[orden.Id].Paso);
        Assert.Equal(FabricaMensajes.ValidarVehiculo, p.Repositorio.Outbox[^1].RoutingKey);
        Assert.Equal("VehiculoValidado", await p.ResponderAsync(orden, Participante.Vehiculos, OperacionPaso.Validar, true));
        Assert.Equal(FabricaMensajes.ReservarServicios, p.Repositorio.Outbox[^1].RoutingKey);

        Assert.Equal("ServiciosReservados", await p.ResponderAsync(orden, Participante.Servicios, OperacionPaso.Reservar, true));
        Assert.Equal(FabricaMensajes.AsignarMecanico, p.Repositorio.Outbox[^1].RoutingKey);
        Assert.Equal("MecanicoAsignado", await p.ResponderAsync(orden, Participante.Mecanicos, OperacionPaso.Asignar, true));

        Assert.Equal(EstadoOrden.Confirmada, p.Repositorio.Ordenes[orden.Id].Estado);
        var evento = p.Repositorio.Outbox[^1];
        Assert.Equal(FabricaMensajes.OrdenConfirmada, evento.RoutingKey);
        using var json = JsonDocument.Parse(evento.Cuerpo);
        Assert.Equal(orden.Id, json.RootElement.GetProperty("ordenId").GetGuid());
        Assert.Equal(250m, json.RootElement.GetProperty("datos").GetProperty("total").GetDecimal());
        Assert.Equal(2, json.RootElement.GetProperty("datos").GetProperty("lineas").GetArrayLength());
        Assert.All(p.Repositorio.Outbox, x => Assert.Equal(orden.CorrelationId, x.CorrelationId));
    }

    [Fact]
    public async Task ServiciosSinCupoRechazaLaOrdenSinCompensar()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        await p.ValidarReferenciaAsync(orden);
        Assert.Equal("ServiciosRechazados", await p.ResponderAsync(orden, Participante.Servicios, OperacionPaso.Reservar, false, "reserva.sin_cupo"));
        var final = p.Repositorio.Ordenes[orden.Id];
        Assert.Equal(EstadoOrden.Rechazada, final.Estado);
        Assert.Equal("reserva.sin_cupo", final.Motivo);
        Assert.Equal(3, p.Repositorio.Outbox.Count);
        Assert.DoesNotContain(p.Repositorio.Outbox, x => x.RoutingKey.StartsWith("cmp.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MecanicoOcupadoCompensaYRechazaCuandoAmbosLiberan()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        await p.ValidarReferenciaAsync(orden);
        await p.ResponderAsync(orden, Participante.Servicios, OperacionPaso.Reservar, true);
        Assert.Equal("MecanicoRechazado", await p.ResponderAsync(orden, Participante.Mecanicos, OperacionPaso.Asignar, false, "mecanico.ocupado"));
        Assert.Equal(EstadoOrden.Compensando, p.Repositorio.Ordenes[orden.Id].Estado);
        Assert.Contains(p.Repositorio.Outbox, x => x.RoutingKey == FabricaMensajes.LiberarServicios);
        Assert.Contains(p.Repositorio.Outbox, x => x.RoutingKey == FabricaMensajes.LiberarMecanico);

        await p.ResponderAsync(orden, Participante.Servicios, OperacionPaso.Liberar, true);
        Assert.Equal(EstadoOrden.Compensando, p.Repositorio.Ordenes[orden.Id].Estado);
        await p.ResponderAsync(orden, Participante.Mecanicos, OperacionPaso.Liberar, true);
        Assert.Equal(EstadoOrden.Rechazada, p.Repositorio.Ordenes[orden.Id].Estado);
        Assert.Equal("mecanico.ocupado", p.Repositorio.Ordenes[orden.Id].Motivo);
    }

    [Fact]
    public async Task EventosDuplicadosTardiosODeOtraReservaSeIgnoran()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        await p.ValidarReferenciaAsync(orden);
        var evento = Guid.NewGuid();
        var reservado = new ResultadoPaso(Participante.Servicios, OperacionPaso.Reservar, orden.ReservaId, true);
        Assert.Equal("ServiciosReservados", await p.Orquestador.ProcesarAsync(evento, orden.Id, orden.CorrelationId, reservado, default));
        Assert.Equal("Duplicado", await p.Orquestador.ProcesarAsync(evento, orden.Id, orden.CorrelationId, reservado, default));
        Assert.Equal("Ignorado", await p.Orquestador.ProcesarAsync(Guid.NewGuid(), orden.Id, orden.CorrelationId, reservado, default));
        var otraReserva = reservado with { Referencia = Guid.NewGuid() };
        Assert.Equal("Ignorado", await p.Orquestador.ProcesarAsync(Guid.NewGuid(), orden.Id, orden.CorrelationId, otraReserva, default));
        Assert.Equal("OrdenAusente", await p.Orquestador.ProcesarAsync(Guid.NewGuid(), Guid.NewGuid(), orden.CorrelationId, reservado, default));
        Assert.Equal(4, p.Repositorio.Outbox.Count);
    }

    [Fact]
    public async Task AnulacionTerminaEnAnuladaSoloConLasDosLiberaciones()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        await p.ValidarReferenciaAsync(orden);
        await p.ResponderAsync(orden, Participante.Servicios, OperacionPaso.Reservar, true);
        await p.ResponderAsync(orden, Participante.Mecanicos, OperacionPaso.Asignar, true);
        var confirmada = p.Repositorio.Ordenes[orden.Id];
        var anulando = Copiar(confirmada, EstadoOrden.Anulando, PasoSaga.LiberarRecursos);
        p.Repositorio.Ordenes[orden.Id] = anulando;

        Assert.Equal("MecanicoLiberado", await p.ResponderAsync(anulando, Participante.Mecanicos, OperacionPaso.Liberar, true));
        Assert.Equal(EstadoOrden.Anulando, p.Repositorio.Ordenes[orden.Id].Estado);
        Assert.Equal("Ignorado", await p.ResponderAsync(anulando, Participante.Mecanicos, OperacionPaso.Liberar, true));
        Assert.Equal("Ignorado", await p.ResponderAsync(anulando, Participante.Servicios, OperacionPaso.Liberar, false, "reserva.identidad"));
        Assert.Equal("ServiciosLiberados:Anulada", await p.ResponderAsync(anulando, Participante.Servicios, OperacionPaso.Liberar, true));
        Assert.Equal(EstadoOrden.Anulada, p.Repositorio.Ordenes[orden.Id].Estado);
        Assert.Equal("Ignorado", await p.ResponderAsync(anulando, Participante.Mecanicos, OperacionPaso.Asignar, true));
    }

    [Fact]
    public async Task AnulacionProcesaLasPrimerasRespuestasConLaCorrelacionDeLaOrden()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        var anulador = new IdentidadAuditoria(Actor.Emisor, "administrador-anulacion", "Administrador");
        p.Repositorio.Ordenes[orden.Id] = Copiar(orden, EstadoOrden.Anulando, PasoSaga.LiberarRecursos, anulador: anulador);
        var correlacionHttp = Guid.NewGuid().ToString("D");
        var resultados = new List<string>();
        p.Repositorio.AlEncolar = async (mensaje, bitacora) =>
        {
            Assert.Equal(orden.CorrelationId, mensaje.CorrelationId);
            Assert.Equal(orden.CorrelationId.ToString("D"), bitacora.CorrelationId);
            Assert.Equal(anulador, bitacora.Actor);
            using var cuerpo = JsonDocument.Parse(mensaje.Cuerpo);
            Assert.Equal(orden.CorrelationId, cuerpo.RootElement.GetProperty("correlationId").GetGuid());
            Assert.Equal(anulador.Sujeto, cuerpo.RootElement.GetProperty("actor").GetProperty("sujeto").GetString());

            var liberarServicios = mensaje.RoutingKey == FabricaMensajes.LiberarServicios;
            var respuesta = new ResultadoPaso(liberarServicios ? Participante.Servicios : Participante.Mecanicos,
                OperacionPaso.Liberar, liberarServicios ? orden.ReservaId : orden.AsignacionId, true);
            var eventoId = Guid.NewGuid();
            resultados.Add(await p.Orquestador.ProcesarAsync(eventoId, orden.Id, mensaje.CorrelationId, respuesta, default));
            Assert.Equal("Duplicado", await p.Orquestador.ProcesarAsync(eventoId, orden.Id, mensaje.CorrelationId, respuesta, default));
        };
        var compensaciones = new CompensacionesSaga(p.Repositorio, TimeProvider.System);

        Assert.True((await compensaciones.LiberarServiciosAsync(orden.Id, orden.ReservaId, correlacionHttp, default)).Exitoso);
        Assert.True((await compensaciones.LiberarMecanicosAsync(orden.Id, orden.AsignacionId, correlacionHttp, default)).Exitoso);
        Assert.Equal(["ServiciosLiberados", "MecanicoLiberado:Anulada"], resultados);
        Assert.Equal(EstadoOrden.Anulada, p.Repositorio.Ordenes[orden.Id].Estado);
        Assert.True((await compensaciones.LiberarMecanicosAsync(orden.Id, orden.AsignacionId, Guid.NewGuid().ToString("D"), default)).Exitoso);
        Assert.Equal(2, resultados.Count);
    }

    [Fact]
    public async Task ReconciliadorDeAnulacionReenviaSoloLaLiberacionPendiente()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        p.Repositorio.Ordenes[orden.Id] = Copiar(orden, EstadoOrden.Anulando, PasoSaga.LiberarRecursos);
        await p.ResponderAsync(orden, Participante.Servicios, OperacionPaso.Liberar, true);
        p.Reloj.Avanzar(TimeSpan.FromMinutes(2));

        Assert.Equal(1, await p.Reconciliador.RevisarAsync(default));
        Assert.DoesNotContain(p.Repositorio.Outbox, m => m.RoutingKey == FabricaMensajes.LiberarServicios);
        var liberacion = Assert.Single(p.Repositorio.Outbox, m => m.RoutingKey == FabricaMensajes.LiberarMecanico);
        Assert.Equal(orden.CorrelationId, liberacion.CorrelationId);
    }

    [Fact]
    public async Task AltaValidaDatosYEsIdempotentePorSolicitud()
    {
        var p = new Prueba();
        var solicitud = Guid.NewGuid();
        var primera = await p.Alta.CrearAsync(Solicitud(), Actor, solicitud, default);
        var repetida = await p.Alta.CrearAsync(Solicitud(), Actor, solicitud, default);
        Assert.True(primera.Valor.EsNueva);
        Assert.False(repetida.Valor.EsNueva);
        Assert.Equal(primera.Valor.OrdenId, repetida.Valor.OrdenId);
        Assert.Single(p.Repositorio.Ordenes);

        var sinLineas = await p.Alta.CrearAsync(Solicitud() with { Lineas = [] }, Actor, Guid.NewGuid(), default);
        Assert.Equal("orden.lineas", sinLineas.Error!.Codigo);
        var repetidas = await p.Alta.CrearAsync(Solicitud() with { Lineas = [new(ServicioA, 1), new(ServicioA, 2)] }, Actor, Guid.NewGuid(), default);
        Assert.Equal("orden.servicio_repetido", repetidas.Error!.Codigo);
        var cantidad = await p.Alta.CrearAsync(Solicitud() with { Lineas = [new(ServicioA, 11)] }, Actor, Guid.NewGuid(), default);
        Assert.Equal("orden.cantidad", cantidad.Error!.Codigo);
        var mecanico = await p.Alta.CrearAsync(Solicitud() with { MecanicoId = "no-valido" }, Actor, Guid.NewGuid(), default);
        Assert.Equal("orden.mecanico", mecanico.Error!.Codigo);

        p.Catalogos.MecanicoActivo = false;
        var inactivo = await p.Alta.CrearAsync(Solicitud(), Actor, Guid.NewGuid(), default);
        Assert.Equal(TipoError.Conflicto, inactivo.Error!.Tipo);
        p.Catalogos.MecanicoActivo = true;
        var ajeno = await p.Alta.CrearAsync(Solicitud() with { VehiculoId = Guid.NewGuid() }, Actor, Guid.NewGuid(), default);
        Assert.Equal(TipoError.Conflicto, ajeno.Error!.Tipo);
        Assert.Single(p.Repositorio.Ordenes);
        Assert.Contains(p.Bitacora.Registros, x => x.Resultado == "Rechazada" && x.Codigo == "orden.cantidad");
    }

    [Fact]
    public async Task ReconciliadorReintentaYLuegoCompensaPorTiempo()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        await p.ValidarReferenciaAsync(orden);
        p.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.Equal(1, await p.Reconciliador.RevisarAsync(default));
        Assert.Equal(2, p.Repositorio.Outbox.Count(x => x.RoutingKey == FabricaMensajes.ReservarServicios));
        Assert.Equal(2, p.Repositorio.Outbox.Where(x => x.RoutingKey == FabricaMensajes.ReservarServicios).Select(x => x.MessageId).Distinct().Count());

        p.Repositorio.Ordenes[orden.Id] = Copiar(orden, EstadoOrden.Pendiente, PasoSaga.ReservarServicios, ReconciliadorSaga.MaximoReintentos);
        await p.Reconciliador.RevisarAsync(default);
        Assert.Equal(EstadoOrden.Compensando, p.Repositorio.Ordenes[orden.Id].Estado);
        Assert.Equal("saga.tiempo_agotado", p.Repositorio.Ordenes[orden.Id].Motivo);
        Assert.Contains(p.Repositorio.Outbox, x => x.RoutingKey == FabricaMensajes.LiberarMecanico);
    }

    [Fact]
    public async Task ApiYGatewayPublicanOrdenesConPoliticas()
    {
        using var ordenes = new FabricaOrdenes();
        ordenes.UseKestrel(0);
        using var api = ordenes.CreateClient();
        using var gateway = new WebApplicationFactory<AutoTallerPro.GrupoUno.GatewayVerificacion.EntradaGateway>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Development")
                .UseContentRoot(Path.Combine(Raiz(), "gateway/AutoTallerPro.Gateway"))
                .ConfigureAppConfiguration((_, configuracion) =>
                {
                    configuracion.AddJsonFile(Path.Combine(Raiz(), "gateway/AutoTallerPro.Gateway/appsettings.json"));
                    configuracion.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ReverseProxy:Clusters:ms-ordenes:Destinations:principal:Address"] = api.BaseAddress!.ToString()
                    });
                })
                .ConfigureServices(TokensPrueba.Configurar));
        using var http = gateway.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/ordenes-trabajo/salud")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/ordenes-trabajo")).StatusCode);

        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokensPrueba.Crear(rol: "Recepcionista"));
        var correlacion = Guid.NewGuid();
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, "/api/ordenes-trabajo") { Content = JsonContent.Create(Solicitud()) };
        solicitud.Headers.Add("X-Correlation-Id", correlacion.ToString());
        using var alta = await http.SendAsync(solicitud);
        Assert.Equal(HttpStatusCode.Accepted, alta.StatusCode);
        var cuerpo = await alta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Pendiente", cuerpo.GetProperty("estado").GetString());
        var ordenId = cuerpo.GetProperty("ordenId").GetGuid();

        using var repetida = new HttpRequestMessage(HttpMethod.Post, "/api/ordenes-trabajo") { Content = JsonContent.Create(Solicitud()) };
        repetida.Headers.Add("X-Correlation-Id", correlacion.ToString());
        Assert.Equal(ordenId, (await (await http.SendAsync(repetida)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ordenId").GetGuid());

        using var invalida = await http.PostAsJsonAsync("/api/ordenes-trabajo", Solicitud() with { Lineas = [] });
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        Assert.Equal("orden.lineas", (await invalida.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString());

        var listado = await http.GetFromJsonAsync<JsonElement>("/api/ordenes-trabajo");
        Assert.Equal("Compensando", listado[0].GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync($"/api/ordenes-trabajo/{ordenId}/anular", null)).StatusCode);
    }

    private static SolicitudAltaOrden Solicitud() => new(ClienteId, VehiculoId, MecanicoId, [new(ServicioA, 2), new(ServicioB, 1)]);

    [Fact]
    public async Task NoReservaHastaValidarYRechazoDeReferenciaNoCompensa()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        Assert.Equal(PasoSaga.ValidarCliente, orden.Paso);
        Assert.Equal("Ignorado", await p.Orquestador.ProcesarAsync(Guid.NewGuid(), orden.Id, Guid.NewGuid(),
            new(Participante.Clientes, OperacionPaso.Validar, orden.Id, true), default));
        Assert.Equal("Ignorado", await p.ResponderAsync(orden, Participante.ClientesVehiculos, OperacionPaso.Validar, true));
        Assert.Equal("Ignorado", await p.ResponderAsync(orden, Participante.Vehiculos, OperacionPaso.Validar, true));
        Assert.Equal("Ignorado", await p.ResponderAsync(orden, Participante.Servicios, OperacionPaso.Reservar, true));
        Assert.Single(p.Repositorio.Outbox);
        await p.ResponderAsync(orden, Participante.Clientes, OperacionPaso.Validar, true);
        Assert.Equal("ReferenciaRechazada", await p.ResponderAsync(orden, Participante.Vehiculos,
            OperacionPaso.Validar, false, "referencia.propietario"));
        Assert.Equal(EstadoOrden.Rechazada, p.Repositorio.Ordenes[orden.Id].Estado);
        Assert.Equal("Ignorado", await p.ValidarReferenciaAsync(orden));
        Assert.Equal(2, p.Repositorio.Outbox.Count);
    }

    [Fact]
    public async Task ValidacionDuplicadaNoReservaDosVecesYAnulacionNoLiberaClientes()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        await p.ValidarReferenciaAsync(orden);
        Assert.Equal("Ignorado", await p.ValidarReferenciaAsync(orden));
        Assert.Single(p.Repositorio.Outbox, x => x.RoutingKey == FabricaMensajes.ReservarServicios);
        var anulando = Copiar(orden, EstadoOrden.Anulando, PasoSaga.LiberarRecursos);
        Assert.Null(anulando.Aplicar(new(Participante.ClientesVehiculos, OperacionPaso.Liberar, orden.Id, true)));
    }

    [Fact]
    public async Task CompletaUnaOrdenQueYaEsperabaLaRespuestaConjunta()
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        p.Repositorio.Ordenes[orden.Id] = Copiar(orden, EstadoOrden.Pendiente, PasoSaga.ValidarReferencia);
        Assert.Equal("Ignorado", await p.ResponderAsync(orden, Participante.Clientes, OperacionPaso.Validar, true));
        Assert.Equal("ReferenciaValidada", await p.ResponderAsync(orden, Participante.ClientesVehiculos, OperacionPaso.Validar, true));
        Assert.Equal(FabricaMensajes.ReservarServicios, p.Repositorio.Outbox[^1].RoutingKey);
    }

    [Theory]
    [InlineData(PasoSaga.ValidarReferencia, FabricaMensajes.ValidarClienteVehiculo)]
    [InlineData(PasoSaga.ValidarCliente, FabricaMensajes.ValidarCliente)]
    [InlineData(PasoSaga.ValidarVehiculo, FabricaMensajes.ValidarVehiculo)]
    public async Task TimeoutDeReferenciaReintentaYLuegoRechazaSinConsumirRecursos(PasoSaga paso, string ruta)
    {
        var p = new Prueba();
        var orden = p.Repositorio.Ordenes[(await p.CrearAsync()).OrdenId];
        p.Repositorio.Ordenes[orden.Id] = Copiar(orden, EstadoOrden.Pendiente, paso);
        p.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        await p.Reconciliador.RevisarAsync(default);
        Assert.Equal(2, p.Repositorio.Outbox.Count);
        Assert.Equal(ruta, p.Repositorio.Outbox[^1].RoutingKey);
        p.Repositorio.Ordenes[orden.Id] = Copiar(orden, EstadoOrden.Pendiente, paso, ReconciliadorSaga.MaximoReintentos);
        await p.Reconciliador.RevisarAsync(default);
        Assert.Equal(EstadoOrden.Rechazada, p.Repositorio.Ordenes[orden.Id].Estado);
        Assert.Equal(2, p.Repositorio.Outbox.Count);
    }

    private static OrdenTrabajo Copiar(OrdenTrabajo o, EstadoOrden estado, PasoSaga paso, int reintentos = 0, IdentidadAuditoria? anulador = null)
        => OrdenTrabajo.Restaurar(o.Id, o.SolicitudId, o.ClienteId, o.ClienteNombre, o.VehiculoId, o.Placa, o.MecanicoId, o.MecanicoNombre,
            o.Lineas, estado, paso, o.Motivo, o.ReservaId, o.AsignacionId, false, false, o.CorrelationId, o.Creador, o.FechaCreacion,
            o.FechaActualizacion, anulador ?? o.Anulador, o.FechaAnulacion, reintentos);

    private static string Raiz()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "AutoTallerPro.sln")))
            directorio = directorio.Parent;
        return directorio?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }

    private sealed class Prueba
    {
        public RelojPrueba Reloj { get; } = new();
        public RepositorioMemoria Repositorio { get; } = new();
        public CatalogosFalsos Catalogos { get; } = new();
        public BitacoraMemoria Bitacora { get; } = new();
        public CrearOrdenServicio Alta => new(Repositorio, Catalogos, Bitacora, Reloj);
        public OrquestadorSaga Orquestador => new(Repositorio, Bitacora, Reloj);
        public ReconciliadorSaga Reconciliador => new(Repositorio, Reloj);

        public async Task<RespuestaAltaOrden> CrearAsync() => (await Alta.CrearAsync(Solicitud(), Actor, Guid.NewGuid(), default)).Valor;

        public async Task<string> ValidarReferenciaAsync(OrdenTrabajo orden)
        {
            await ResponderAsync(orden, Participante.Clientes, OperacionPaso.Validar, true);
            return await ResponderAsync(orden, Participante.Vehiculos, OperacionPaso.Validar, true);
        }

        public Task<string> ResponderAsync(OrdenTrabajo orden, Participante participante, OperacionPaso operacion, bool exitoso, string? codigo = null)
            => Orquestador.ProcesarAsync(Guid.NewGuid(), orden.Id, orden.CorrelationId, new(participante, operacion,
                participante is Participante.ClientesVehiculos or Participante.Clientes or Participante.Vehiculos ? orden.Id
                    : participante == Participante.Servicios ? orden.ReservaId : orden.AsignacionId, exitoso, codigo), default);
    }

    private sealed class RelojPrueba : TimeProvider
    {
        private DateTimeOffset ahora = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
        public void Avanzar(TimeSpan tiempo) => ahora += tiempo;
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private sealed class RepositorioMemoria : IRepositorioOrdenes
    {
        public Dictionary<Guid, OrdenTrabajo> Ordenes { get; } = [];
        public List<MensajeSaliente> Outbox { get; } = [];
        public Func<MensajeSaliente, RegistroBitacora, Task>? AlEncolar { get; set; }
        private readonly HashSet<Guid> procesados = [];

        public Task<OrdenTrabajo?> ObtenerAsync(Guid id, CancellationToken ct) => Task.FromResult(Ordenes.GetValueOrDefault(id));
        public Task<OrdenTrabajo?> ObtenerPorSolicitudAsync(Guid solicitudId, IdentidadAuditoria creador, CancellationToken ct)
            => Task.FromResult(Ordenes.Values.FirstOrDefault(x => x.SolicitudId == solicitudId && x.Creador.Sujeto == creador.Sujeto));
        public Task<bool> CrearAsync(OrdenTrabajo orden, MensajeSaliente mensaje, RegistroBitacora registro, CancellationToken ct)
        {
            Ordenes[orden.Id] = orden;
            Outbox.Add(mensaje);
            return Task.FromResult(true);
        }
        public Task<bool> MensajeProcesadoAsync(Guid eventoId, CancellationToken ct) => Task.FromResult(procesados.Contains(eventoId));
        public Task<bool> GuardarCambioAsync(Guid eventoId, OrdenTrabajo orden, CambioSaga cambio, IReadOnlyList<MensajeSaliente> mensajes,
            RegistroBitacora registro, CancellationToken ct)
        {
            if (!procesados.Add(eventoId)) return Task.FromResult(true);
            var o = orden;
            Ordenes[o.Id] = OrdenTrabajo.Restaurar(o.Id, o.SolicitudId, o.ClienteId, o.ClienteNombre, o.VehiculoId, o.Placa, o.MecanicoId,
                o.MecanicoNombre, o.Lineas, cambio.Estado, cambio.Paso, cambio.Motivo, o.ReservaId, o.AsignacionId, cambio.ServiciosLiberados,
                cambio.MecanicoLiberado, o.CorrelationId, o.Creador, o.FechaCreacion, registro.Fecha, o.Anulador, o.FechaAnulacion, 0);
            Outbox.AddRange(mensajes);
            return Task.FromResult(true);
        }
        public async Task EncolarAsync(Guid ordenId, IReadOnlyList<MensajeSaliente> mensajes, RegistroBitacora registro, CancellationToken ct)
        {
            Outbox.AddRange(mensajes);
            if (AlEncolar is { } procesar)
                foreach (var mensaje in mensajes)
                    await procesar(mensaje, registro);
        }
        public Task<IReadOnlyList<OrdenTrabajo>> ListarEnCursoAsync(DateTimeOffset sinCambiosDesde, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<OrdenTrabajo>>(Ordenes.Values.Where(x => x.FechaActualizacion < sinCambiosDesde
                && x.Estado is EstadoOrden.Pendiente or EstadoOrden.Compensando or EstadoOrden.Anulando).ToList());
    }

    private sealed class CatalogosFalsos : ICatalogosOrden
    {
        public bool MecanicoActivo { get; set; } = true;
        public Task<Resultado<ReferenciaCliente>> ValidarReferenciaAsync(Guid clienteId, Guid vehiculoId, Guid correlacion, CancellationToken ct)
            => Task.FromResult(clienteId == ClienteId && vehiculoId == VehiculoId
                ? Resultado<ReferenciaCliente>.Exito(new("Ana Pérez", "1234ABC"))
                : Resultado<ReferenciaCliente>.Fallo("referencia.relacion", "El vehículo no pertenece al cliente.", TipoError.Conflicto));
        public Task<Resultado<ServicioCatalogo>> ObtenerServicioAsync(Guid servicioId, Guid correlacion, CancellationToken ct)
            => Task.FromResult(Resultado<ServicioCatalogo>.Exito(new(servicioId, servicioId == ServicioA ? "Alineación" : "Cambio de aceite",
                "Mantenimiento", servicioId == ServicioA ? 100m : 50m, true)));
        public Task<Resultado<MecanicoCatalogo>> ObtenerMecanicoAsync(string mecanicoId, Guid correlacion, CancellationToken ct)
            => Task.FromResult(Resultado<MecanicoCatalogo>.Exito(new(mecanicoId, "Luis Rojas", MecanicoActivo)));
    }

    private sealed class BitacoraMemoria : IBitacoraOrdenes
    {
        public List<RegistroBitacora> Registros { get; } = [];
        public Task RegistrarAsync(RegistroBitacora registro, CancellationToken ct)
        {
            Registros.Add(registro);
            return Task.CompletedTask;
        }
    }

    private sealed class LecturasFalsas : IListadoOrdenes, IDetalleOrdenes, IBitacoraConsultas
    {
        private static readonly CabeceraOrden Cabecera = new(Guid.NewGuid(), ClienteId, VehiculoId, MecanicoId,
            DateTimeOffset.UtcNow, 250m, 0m, 250m, EstadoOrdenLectura.Compensando, new(TokensPrueba.Emisor, "usuario-prueba"));
        public Task<ResultadoConsulta<IReadOnlyList<CabeceraOrden>>> ListarAsync(ContextoConsulta contexto, CancellationToken ct)
            => Task.FromResult(ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Exito([Cabecera]));
        public Task<ResultadoConsulta<DetalleOrden>> ObtenerAsync(Guid id, ContextoConsulta contexto, CancellationToken ct)
            => Task.FromResult(ResultadoConsulta<DetalleOrden>.Exito(new(Cabecera, [])));
        public Task RegistrarAsync(RegistroConsulta registro, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FabricaOrdenes : WebApplicationFactory<AutoTallerPro.Ordenes.Api.ApiAssembly>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuracion) => configuracion.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Host"] = "127.0.0.1", ["Database:Name"] = "ordenes",
                ["Database:User"] = "ordenes_pruebas", ["Database:Password"] = "ordenes_pruebas",
                ["Mensajeria:Habilitada"] = "false"
            }));
            builder.ConfigureServices(servicios =>
            {
                TokensPrueba.Configurar(servicios);
                var lecturas = new LecturasFalsas();
                servicios.RemoveAll<IRepositorioOrdenes>(); servicios.AddSingleton<IRepositorioOrdenes>(new RepositorioMemoria());
                servicios.RemoveAll<ICatalogosOrden>(); servicios.AddSingleton<ICatalogosOrden>(new CatalogosFalsos());
                servicios.RemoveAll<IBitacoraOrdenes>(); servicios.AddSingleton<IBitacoraOrdenes>(new BitacoraMemoria());
                servicios.RemoveAll<IListadoOrdenes>(); servicios.AddSingleton<IListadoOrdenes>(lecturas);
                servicios.RemoveAll<IDetalleOrdenes>(); servicios.AddSingleton<IDetalleOrdenes>(lecturas);
                servicios.RemoveAll<IBitacoraConsultas>(); servicios.AddSingleton<IBitacoraConsultas>(lecturas);
            });
        }
    }
}
