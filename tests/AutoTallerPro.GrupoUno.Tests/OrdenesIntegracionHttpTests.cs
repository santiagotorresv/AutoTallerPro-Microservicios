using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.Frontend.Pages.Ordenes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Clientes = AutoTallerPro.ClientesVehiculos.Application;
using CatalogoApp = AutoTallerPro.Servicios.Application;
using PersonalApp = AutoTallerPro.Mecanicos.Application;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed partial class GatewayRazorTests
{
    [Fact]
    public async Task AltaIntegrada_UsaGatewaySeguroConservaBorradorYConsultaElDetalleSinDuplicarElEnvio()
    {
        using var gateway = new GatewayAltaDoble();
        await ConCatalogosAsync(async (proxy, frontend) =>
        {
            gateway.ClienteId = await CrearCatalogoAsync(proxy, "/api/clientes-vehiculos/clientes",
                new Clientes.DatosCliente("7910001", "Titular prueba alta", "71111111", null));
            gateway.VehiculoId = await CrearCatalogoAsync(proxy, "/api/clientes-vehiculos/vehiculos",
                new Clientes.DatosVehiculo(gateway.ClienteId, "6912CBR", "Toyota", "Yaris", 2022, null));
            var categoria = await CrearCatalogoAsync(proxy, "/api/servicios/categorias",
                new CatalogoApp.DatosCategoriaServicio("Categoría integración alta", null));
            gateway.ServicioId = await CrearCatalogoAsync(proxy, "/api/servicios/servicios",
                new CatalogoApp.DatosServicio(categoria, "Afinado integración", null, 35m, null));
            using var mecanico = await proxy.PostAsJsonAsync("/api/mecanicos/mecanicos",
                new PersonalApp.DatosMecanico("Ana", "López", "7910002", "71111122", null, "Electricidad"));
            Assert.Equal(HttpStatusCode.Created, mecanico.StatusCode);
            gateway.MecanicoId = (await mecanico.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;

            frontend.ClientOptions.AllowAutoRedirect = false;
            using var web = frontend.CreateClient();
            const string crear = "/Ordenes/Crear";
            const string guardar = crear + "?handler=Guardar";
            var cuerpo = new Dictionary<string, string>
            {
                ["Confirmado"] = "true",
                ["Formulario.ClienteId"] = Guid.NewGuid().ToString(),
                ["Formulario.VehiculoId"] = gateway.VehiculoId.ToString(),
                ["Formulario.MecanicoId"] = gateway.MecanicoId,
                ["Formulario.Lineas[0].ServicioId"] = gateway.ServicioId.ToString(),
                ["Formulario.Lineas[0].Cantidad"] = "2",
                ["Formulario.Lineas[0].PrecioUnitario"] = "7.50"
            };

            async Task<string> AbrirFormularioAsync(HttpClient cliente, string ruta = crear)
            {
                var html = await cliente.GetStringAsync(ruta);
                var intento = Regex.Match(html, "name=\"IntentoId\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
                Assert.True(Guid.TryParse(intento, out _));
                cuerpo["IntentoId"] = intento;
                return html;
            }

            await AbrirFormularioAsync(web);
            using var sinAntiforgery = await web.PostAsync(guardar, new FormUrlEncodedContent(cuerpo));
            Assert.Equal(HttpStatusCode.BadRequest, sinAntiforgery.StatusCode);
            using var externo = frontend.CreateClient();
            externo.DefaultRequestHeaders.Add("X-Prueba-Rol", "Externo");
            Assert.Equal(HttpStatusCode.Forbidden, (await externo.GetAsync(crear)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await externo.PostAsync(guardar, new FormUrlEncodedContent(cuerpo))).StatusCode);

            using var apagado = frontend.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
                c.AddInMemoryCollection(new Dictionary<string, string?> { ["Ordenes:CreacionHabilitada"] = "false" })));
            apagado.ClientOptions.AllowAutoRedirect = false;
            using var habitual = apagado.CreateClient();
            var borrador = await AbrirFormularioAsync(habitual);
            using var guardadoLocal = await EnviarOrdenAsync(habitual, guardar, borrador, cuerpo);
            Assert.Equal(HttpStatusCode.Redirect, guardadoLocal.StatusCode);
            Assert.Contains("El envío de órdenes todavía no está disponible",
                WebUtility.HtmlDecode(await habitual.GetStringAsync(guardadoLocal.Headers.Location!)));
            Assert.Equal(0, gateway.Altas);

            web.DefaultRequestHeaders.Add("X-Prueba-Rol", "Recepcionista");
            var inicial = await AbrirFormularioAsync(web);
            var primerIntento = cuerpo["IntentoId"];
            gateway.EsperarAlta = true;
            var primero = EnviarOrdenAsync(web, guardar, inicial, cuerpo);
            try
            {
                await gateway.AltaRecibida.Task.WaitAsync(TimeSpan.FromSeconds(10));
                using var repetido = await EnviarOrdenAsync(web, guardar, inicial, cuerpo).WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(HttpStatusCode.Redirect, repetido.StatusCode);
                Assert.Contains("/Ordenes/Crear", repetido.Headers.Location!.OriginalString);
                Assert.Equal(1, gateway.Altas);
            }
            finally
            {
                gateway.ContinuarAlta.TrySetResult();
            }

            using var aceptado = await primero;
            Assert.Equal(HttpStatusCode.Redirect, aceptado.StatusCode);
            var progreso = aceptado.Headers.Location!;
            Assert.StartsWith($"/Ordenes/Progreso/{gateway.OrdenId:D}", progreso.OriginalString);
            Assert.Equal(primerIntento, gateway.Correlacion);
            gateway.EsperarAlta = false;
            gateway.Consulta = HttpStatusCode.NotFound;
            var eventual = await web.GetStringAsync(progreso);
            Assert.Contains("Estado recibido al enviar la solicitud", eventual);
            Assert.Contains(">Pendiente<", eventual);
            Assert.DoesNotContain("Consultar comprobante", eventual);
            using var otroActor = frontend.CreateClient();
            otroActor.DefaultRequestHeaders.Add("X-Prueba-Sujeto", "otro-usuario");
            Assert.DoesNotContain(">Pendiente<", await otroActor.GetStringAsync(progreso));

            gateway.Consulta = HttpStatusCode.OK;
            var pendiente = await web.GetStringAsync(progreso);
            Assert.Contains("Estado actual", pendiente);
            Assert.Contains(">Pendiente<", pendiente);
            gateway.EstadoConsulta = EstadoOrdenLectura.Confirmada;
            var confirmada = await web.GetStringAsync(progreso);
            Assert.Contains(">Confirmada<", confirmada);
            Assert.Contains("Consultar comprobante", confirmada);
            Assert.Contains($"OrdenSeleccionadaId={gateway.OrdenId:D}", confirmada);
            Assert.Equal(1, gateway.Altas);

            foreach (var (codigo, mensaje, incierto) in new[]
            {
                (HttpStatusCode.BadRequest, "los datos de la orden no son válidos", false),
                (HttpStatusCode.UnprocessableEntity, "rechazó la solicitud", false),
                (HttpStatusCode.Unauthorized, "Vuelve a iniciar sesión", false),
                (HttpStatusCode.Forbidden, "Tu cuenta no puede enviar", false),
                (HttpStatusCode.ServiceUnavailable, "se bloqueó su reenvío", true)
            })
            {
                inicial = await AbrirFormularioAsync(web);
                gateway.Alta = codigo;
                var previas = gateway.Altas;
                using var error = await EnviarOrdenAsync(web, guardar, inicial, cuerpo);
                Assert.Equal(HttpStatusCode.Redirect, error.StatusCode);
                var regreso = error.Headers.Location!;
                var vista = WebUtility.HtmlDecode(await web.GetStringAsync(regreso));
                Assert.Contains($"data-servicio-id=\"{gateway.ServicioId:D}\"", vista);
                Assert.Contains("70,00", vista);
                Assert.Contains(mensaje, vista);
                Assert.Contains($"data-envio-bloqueado=\"{(incierto ? "true" : "false")}\"", vista);
                Assert.Equal(previas + 1, gateway.Altas);
                if (incierto)
                {
                    cuerpo["BorradorId"] = QueryHelpers.ParseQuery(new Uri(web.BaseAddress!, regreso).Query)["borradorId"].ToString();
                    var restaurado = await AbrirFormularioAsync(web, regreso.OriginalString);
                    using var bloqueado = await EnviarOrdenAsync(web, guardar, restaurado, cuerpo);
                    Assert.Equal(HttpStatusCode.Redirect, bloqueado.StatusCode);
                    Assert.Equal(previas + 1, gateway.Altas);
                    cuerpo.Remove("BorradorId");
                }
            }

            gateway.Alta = HttpStatusCode.Created;
            gateway.Respuesta = "Rechazada";
            gateway.EstadoConsulta = EstadoOrdenLectura.Rechazada;
            inicial = await AbrirFormularioAsync(web);
            using var rechazada = await EnviarOrdenAsync(web, guardar, inicial, cuerpo);
            var vistaRechazada = await web.GetStringAsync(rechazada.Headers.Location!);
            Assert.Contains(">Rechazada<", vistaRechazada);
            Assert.Contains("Volver al borrador", vistaRechazada);
            Assert.DoesNotContain("Consultar comprobante", vistaRechazada);

            gateway.Alta = HttpStatusCode.Accepted;
            gateway.Respuesta = "Confirmada";
            inicial = await AbrirFormularioAsync(web);
            using var contradictoria = await EnviarOrdenAsync(web, guardar, inicial, cuerpo);
            Assert.StartsWith(crear, contradictoria.Headers.Location!.OriginalString);
            var sinConfirmacion = WebUtility.HtmlDecode(await web.GetStringAsync(contradictoria.Headers.Location));
            Assert.Contains("no confirmó el resultado", sinConfirmacion);
            Assert.DoesNotContain("Consultar comprobante", sinConfirmacion);
        }, builder =>
        {
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ordenes:CreacionHabilitada"] = "true",
                ["Ordenes:Ruta"] = "api/ordenes-p5"
            }));
            builder.ConfigureTestServices(s => s.AddHttpClient<ClienteOrdenes>().ConfigurePrimaryHttpMessageHandler(() => gateway));
        });
    }

    private sealed class GatewayAltaDoble : HttpMessageHandler
    {
        private int altas;
        public int Altas => Volatile.Read(ref altas);
        public Guid OrdenId { get; } = Guid.NewGuid();
        public Guid ClienteId { get; set; }
        public Guid VehiculoId { get; set; }
        public Guid ServicioId { get; set; }
        public string MecanicoId { get; set; } = "";
        public string? Correlacion { get; private set; }
        public bool EsperarAlta { get; set; }
        public TaskCompletionSource AltaRecibida { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ContinuarAlta { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HttpStatusCode Alta { get; set; } = HttpStatusCode.Accepted;
        public string Respuesta { get; set; } = "Pendiente";
        public HttpStatusCode Consulta { get; set; } = HttpStatusCode.OK;
        public EstadoOrdenLectura EstadoConsulta { get; set; } = EstadoOrdenLectura.Pendiente;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken cancelacion)
        {
            Assert.Equal("Bearer", solicitud.Headers.Authorization?.Scheme);
            Assert.False(string.IsNullOrWhiteSpace(solicitud.Headers.Authorization?.Parameter));
            Assert.Equal("127.0.0.1", solicitud.RequestUri?.Host);
            Assert.True(Guid.TryParse(Assert.Single(solicitud.Headers.GetValues("X-Correlation-Id")), out var correlacion));
            if (solicitud.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/ordenes-p5", solicitud.RequestUri?.AbsolutePath);
                Interlocked.Increment(ref altas);
                Correlacion = correlacion.ToString("D");
                var datos = await solicitud.Content!.ReadFromJsonAsync<JsonElement>(cancelacion);
                Assert.Equal(ClienteId, datos.GetProperty("clienteId").GetGuid());
                Assert.Equal(VehiculoId, datos.GetProperty("vehiculoId").GetGuid());
                Assert.Equal(MecanicoId, datos.GetProperty("mecanicoId").GetString());
                var linea = Assert.Single(datos.GetProperty("lineas").EnumerateArray());
                Assert.Equal(ServicioId, linea.GetProperty("servicioId").GetGuid());
                Assert.Equal(2, linea.GetProperty("cantidad").GetInt32());
                Assert.Equal(2, linea.EnumerateObject().Count());
                if (EsperarAlta)
                {
                    AltaRecibida.TrySetResult();
                    await ContinuarAlta.Task.WaitAsync(cancelacion);
                }
                if (Alta is not (HttpStatusCode.Created or HttpStatusCode.Accepted)) return new(Alta);

                var respuesta = new HttpResponseMessage(Alta) { Content = JsonContent.Create(new { ordenId = OrdenId, estado = Respuesta }) };
                respuesta.Headers.Location = new Uri("https://externo.example/progreso");
                return respuesta;
            }

            Assert.Equal(HttpMethod.Get, solicitud.Method);
            Assert.Equal($"/api/ordenes-p5/{OrdenId:D}", solicitud.RequestUri?.AbsolutePath);
            return Consulta != HttpStatusCode.OK ? new(Consulta) : new(Consulta)
            {
                Content = JsonContent.Create(new DetalleOrden(new CabeceraOrden(OrdenId, ClienteId, VehiculoId, MecanicoId,
                    DateTimeOffset.UtcNow, 70m, 0, 70m, EstadoConsulta, new ActorConsulta(TokensPrueba.Emisor, "actor")), []))
            };
        }
    }
}
