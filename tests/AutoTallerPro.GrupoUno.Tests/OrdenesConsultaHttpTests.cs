using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.Frontend.Pages.Ordenes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ClientesApp = AutoTallerPro.ClientesVehiculos.Application;
using CatalogoApp = AutoTallerPro.Servicios.Application;
using PersonalApp = AutoTallerPro.Mecanicos.Application;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed partial class GatewayRazorTests
{
    [Fact]
    public Task Ordenes_SinRutaPublicadaMuestraIndisponibilidadYConservaAlta() => ConCatalogosAsync(async (_, frontend) =>
    {
        using var http = frontend.CreateClient();
        var pagina = WebUtility.HtmlDecode(await http.GetStringAsync("/Ordenes"));
        Assert.Contains("La consulta de órdenes no está disponible.", pagina);
        Assert.DoesNotContain("No existen órdenes registradas.", pagina);
        Assert.Contains("Nueva orden", pagina);
        Assert.Contains("Nueva orden de trabajo", await http.GetStringAsync("/Ordenes/Crear"));
    });

    [Fact]
    public async Task Ordenes_ConsumeProyeccionesYEsperaElEstadoRealTrasAnular()
    {
        using var doble = new GatewayOrdenesDoble();
        await ConCatalogosAsync(async (proxy, frontend) =>
        {
            doble.ClienteId = await CrearCatalogoAsync(proxy, "/api/clientes-vehiculos/clientes",
                new ClientesApp.DatosCliente("7700001", "Cliente consulta", "71111111", null));
            doble.VehiculoId = await CrearCatalogoAsync(proxy, "/api/clientes-vehiculos/vehiculos",
                new ClientesApp.DatosVehiculo(doble.ClienteId, "3265PQR", "Toyota", "Corolla", 2022, null));
            var categoria = await CrearCatalogoAsync(proxy, "/api/servicios/categorias",
                new CatalogoApp.DatosCategoriaServicio("Categoría consulta", null));
            doble.ServicioId = await CrearCatalogoAsync(proxy, "/api/servicios/servicios",
                new CatalogoApp.DatosServicio(categoria, "Lavado de prueba", null, 999m, null));
            using var mecanico = await proxy.PostAsJsonAsync("/api/mecanicos/mecanicos",
                new PersonalApp.DatosMecanico("Rosa", "Rojas", "7700002", "71111122", null, "Electricidad"));
            Assert.Equal(HttpStatusCode.Created, mecanico.StatusCode);
            doble.MecanicoId = (await mecanico.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;

            frontend.ClientOptions.AllowAutoRedirect = false;
            using var http = frontend.CreateClient();
            var lista = WebUtility.HtmlDecode(await http.GetStringAsync("/Ordenes"));
            Assert.Equal(6, Regex.Matches(lista, "<tr>[^<]*<td><time").Count);
            Assert.Single(Regex.Matches(lista, "data-ver-comprobante").Cast<Match>());
            Assert.Contains("Cliente consulta", lista);
            Assert.Contains("Rosa Rojas", lista);
            foreach (var estado in new[] { "Pendiente", "Confirmada", "Compensando", "Rechazada", "Anulando", "Anulada" })
                Assert.Matches($""">\s*{estado}\s*</span>""", lista);

            const string filtros = "?Estado=Confirmada&Fecha=2026-12-04&TerminoBusqueda=3265";
            var filtrado = await http.GetStringAsync("/Ordenes" + filtros);
            Assert.Single(Regex.Matches(filtrado, "<tr>[^<]*<td><time").Cast<Match>());
            Assert.Contains("Refrescar", filtrado);
            Assert.Contains("Confirmada", filtrado);
            var sugerencias = await http.GetFromJsonAsync<JsonElement[]>("/Ordenes?handler=Sugerencias&Estado=Confirmada&Fecha=2026-12-04&termino=3265");
            Assert.Equal(doble.ConfirmadaId, Assert.Single(sugerencias!).GetProperty("id").GetGuid());
            Assert.Equal("/api/ordenes-trabajo", doble.UltimaConsulta.AbsolutePath);
            Assert.Empty(doble.UltimaConsulta.Query);

            var rutaDetalle = $"/Ordenes?handler=Detalle&id={doble.ConfirmadaId}";
            var detalle = WebUtility.HtmlDecode(await http.GetStringAsync(rutaDetalle));
            Assert.Contains("Lavado de prueba", detalle);
            Assert.Contains("31,25", detalle);
            Assert.Contains("62,50", detalle);
            Assert.DoesNotContain("Bs. 999,00", detalle);
            Assert.Contains("Toyota", detalle);
            Assert.Contains("Cliente consulta", detalle);
            Assert.Contains("Rosa Rojas", detalle);
            Assert.DoesNotContain("<form", detalle);
            Assert.DoesNotContain("<input", detalle);
            Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/Ordenes?handler=Detalle&id={Guid.NewGuid()}")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/Ordenes?handler=Detalle&id=1")).StatusCode);

            var post = $"/Ordenes?handler=Anular&id={doble.ConfirmadaId}";
            var formulario = new Dictionary<string, string> { ["Estado"] = "Confirmada", ["Fecha"] = "2026-12-04", ["TerminoBusqueda"] = "3265" };
            using var sinConfirmar = await EnviarOrdenAsync(http, post, filtrado, formulario);
            Assert.Equal(HttpStatusCode.BadRequest, sinConfirmar.StatusCode);
            formulario["Confirmado"] = "true";
            using var sinAntiforgery = await http.PostAsync(post, new FormUrlEncodedContent(formulario));
            Assert.Equal(HttpStatusCode.BadRequest, sinAntiforgery.StatusCode);

            using var recepcionista = frontend.CreateClient();
            recepcionista.DefaultRequestHeaders.Add("X-Prueba-Rol", "Recepcionista");
            var recepcion = await recepcionista.GetStringAsync("/Ordenes" + filtros);
            Assert.DoesNotContain("data-confirmar-anulacion", recepcion);
            using var prohibido = await EnviarOrdenAsync(recepcionista, post, recepcion, formulario);
            Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);

            using var sinRuta = frontend.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
                c.AddInMemoryCollection(new Dictionary<string, string?> { ["Ordenes:AnulacionHabilitada"] = "false" })));
            sinRuta.ClientOptions.AllowAutoRedirect = false;
            using var habitual = sinRuta.CreateClient();
            var vistaSinRuta = await habitual.GetStringAsync("/Ordenes" + filtros);
            Assert.Contains("Anulación pendiente de integración", WebUtility.HtmlDecode(vistaSinRuta));
            using var bloqueado = await EnviarOrdenAsync(habitual, post, vistaSinRuta, formulario);
            Assert.Equal(HttpStatusCode.Redirect, bloqueado.StatusCode);
            Assert.Contains("todavía no está disponible.", WebUtility.HtmlDecode(await habitual.GetStringAsync(bloqueado.Headers.Location!)));
            Assert.Equal(0, doble.Escrituras);

            doble.RespuestaAnulacion = HttpStatusCode.Conflict;
            using var conflicto = await EnviarOrdenAsync(http, post, filtrado, formulario);
            Assert.Contains("ya tiene una anulación", WebUtility.HtmlDecode(await http.GetStringAsync(conflicto.Headers.Location!)));
            doble.RespuestaAnulacion = HttpStatusCode.ServiceUnavailable;
            using var noDisponible = await EnviarOrdenAsync(http, post, filtrado, formulario);
            Assert.Contains("No se pudo confirmar si se recibió", WebUtility.HtmlDecode(await http.GetStringAsync(noDisponible.Headers.Location!)));
            Assert.Equal(2, doble.Escrituras);
            Assert.False(doble.AnulacionAceptada);

            doble.RespuestaAnulacion = HttpStatusCode.Accepted;
            using var aceptado = await EnviarOrdenAsync(http, post, filtrado, formulario);
            Assert.Equal(HttpStatusCode.Redirect, aceptado.StatusCode);
            var regreso = aceptado.Headers.Location!.OriginalString;
            Assert.Contains("Fecha=2026-12-04", regreso);
            Assert.Contains("Estado=Confirmada", regreso);
            Assert.Contains("TerminoBusqueda=3265", regreso);
            Assert.Contains("solicitud de anulación se aceptó", WebUtility.HtmlDecode(await http.GetStringAsync(regreso)));
            var enProceso = await http.GetStringAsync(rutaDetalle);
            Assert.Matches(""">\s*Anulando\s*</span>""", enProceso);
            Assert.DoesNotContain(">Anulada<", enProceso);

            doble.EstadoLectura = HttpStatusCode.ServiceUnavailable;
            var unavailable = WebUtility.HtmlDecode(await http.GetStringAsync("/Ordenes"));
            Assert.Contains("La consulta de órdenes no está disponible.", unavailable);
            Assert.DoesNotContain("No existen órdenes registradas.", unavailable);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync(rutaDetalle)).StatusCode);
            doble.EstadoLectura = HttpStatusCode.OK;

            if (Environment.GetEnvironmentVariable("P52_PRUEBA_NAVEGADOR") is { } modulo)
            {
                doble.AnulacionAceptada = false;
                using var visual = frontend.WithWebHostBuilder(_ => { });
                visual.UseKestrel(0);
                using var servidor = visual.CreateClient();
                await VerificarNavegadorConsultaAsync(modulo, servidor.BaseAddress!);
                Assert.Equal(4, doble.Escrituras);
            }
        }, builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["Ordenes:AnulacionHabilitada"] = "true" }));
            builder.ConfigureTestServices(servicios => servicios.AddHttpClient<ClienteOrdenes>()
                .ConfigurePrimaryHttpMessageHandler(() => doble));
        });
    }

    private static async Task VerificarNavegadorConsultaAsync(string modulo, Uri url)
    {
        var inicio = new ProcessStartInfo("node")
        {
            WorkingDirectory = Raiz(), UseShellExecute = false, RedirectStandardError = true
        };
        inicio.ArgumentList.Add(Path.Combine("tests", "AutoTallerPro.GrupoUno.Tests", "ordenes-consulta-ui.cjs"));
        inicio.ArgumentList.Add(url.AbsoluteUri);
        inicio.ArgumentList.Add(modulo);
        using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No se inició Node.js.");
        var errores = proceso.StandardError.ReadToEndAsync();
        await proceso.WaitForExitAsync();
        Assert.True(proceso.ExitCode == 0, await errores);
    }

    private sealed class GatewayOrdenesDoble : HttpMessageHandler
    {
        private const string Ruta = "/api/ordenes-trabajo";
        private static readonly DateTimeOffset Fecha = new(2026, 12, 5, 2, 0, 0, TimeSpan.Zero);
        private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
        private readonly Guid[] ids = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
        private int escrituras;

        public Guid ClienteId { get; set; }
        public Guid VehiculoId { get; set; }
        public Guid ServicioId { get; set; }
        public string MecanicoId { get; set; } = "";
        public Guid ConfirmadaId => ids[1];
        public bool AnulacionAceptada { get; set; }
        public int Escrituras => escrituras;
        public Uri UltimaConsulta { get; private set; } = new("http://localhost");
        public HttpStatusCode RespuestaAnulacion { get; set; } = HttpStatusCode.Accepted;
        public HttpStatusCode EstadoLectura { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken cancelacion)
        {
            Assert.Equal("Bearer", solicitud.Headers.Authorization?.Scheme);
            Assert.False(string.IsNullOrWhiteSpace(solicitud.Headers.Authorization?.Parameter));
            Assert.True(Guid.TryParse(Assert.Single(solicitud.Headers.GetValues("X-Correlation-Id")), out var correlacion));
            Assert.NotEqual(Guid.Empty, correlacion);

            return Task.FromResult(Responder(solicitud));
        }

        private HttpResponseMessage Responder(HttpRequestMessage solicitud)
        {
            var ruta = solicitud.RequestUri!.AbsolutePath;
            if (solicitud.Method == HttpMethod.Post && ruta == $"{Ruta}/{ConfirmadaId:D}/anular")
            {
                Interlocked.Increment(ref escrituras);
                if (RespuestaAnulacion == HttpStatusCode.Accepted) AnulacionAceptada = true;
                return new(RespuestaAnulacion);
            }

            UltimaConsulta = solicitud.RequestUri;
            if (EstadoLectura != HttpStatusCode.OK) return new(EstadoLectura);

            if (ruta == Ruta)
            {
                var ordenes = Enumerable.Range(0, ids.Length).Select(Nodo).Append(Nodo(1)).ToArray();
                return Json(ordenes);
            }

            var indice = Array.FindIndex(ids, id => ruta == $"{Ruta}/{id:D}");
            return indice < 0
                ? new(HttpStatusCode.NotFound)
                : Json(new { cabecera = Nodo(indice), lineas = new[] { new LineaOrden(ServicioId, ServicioId, 2, 31.25m, 62.50m) } });
        }

        private JsonNode Nodo(int indice)
        {
            var estado = indice == 1 && AnulacionAceptada ? EstadoOrdenLectura.Anulando : (EstadoOrdenLectura)Math.Min(indice, 4);
            var cabecera = new CabeceraOrden(ids[indice], ClienteId, VehiculoId, MecanicoId, Fecha, 62.50m, 0, 62.50m,
                estado, new ActorConsulta(TokensPrueba.Emisor, "actor-orden"));
            var nodo = JsonSerializer.SerializeToNode(cabecera, Web)!;
            if (indice == 5) nodo["estado"] = "Compensando";
            return nodo;
        }

        private static HttpResponseMessage Json<T>(T contenido) => new(HttpStatusCode.OK) { Content = JsonContent.Create(contenido) };
    }
}
