using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ClienteReportes = AutoTallerPro.Frontend.Pages.Reportes.ClienteReportes;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed partial class GatewayRazorTests
{
    private const string PeriodoReportes = "Desde=2026-12-01&Hasta=2026-12-05";

    [Fact]
    public Task Reportes_SinPublicacionSeparaIndisponibilidadDeResultadosVacios() => ConCatalogosAsync(async (_, frontend) =>
    {
        frontend.ClientOptions.AllowAutoRedirect = false;
        using var http = frontend.CreateClient();
        var centro = await http.GetStringAsync("/Reportes");
        Assert.Contains("Centro de Reportes", centro);
        Assert.Contains("/Reportes/Ordenes", centro);
        Assert.Contains("/Reportes/Servicios", centro);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/css/reportes.css")).StatusCode);

        foreach (var ruta in new[] { "/Reportes/Ordenes", "/Reportes/Servicios" })
        {
            var vista = WebUtility.HtmlDecode(await http.GetStringAsync(ruta));
            Assert.Contains("El servicio de Reportes no está disponible", vista);
            Assert.DoesNotContain("No se encontraron", vista);
        }

        var id = Guid.NewGuid();
        using var pdf = await http.GetAsync($"/Ordenes/Comprobante?id={id}&handler=Archivo");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, pdf.StatusCode);

        using var recepcion = frontend.CreateClient();
        recepcion.DefaultRequestHeaders.Add("X-Prueba-Rol", "Recepcionista");
        Assert.Equal(HttpStatusCode.Forbidden, (await recepcion.GetAsync("/Reportes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await recepcion.GetAsync("/Reportes/Ordenes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await recepcion.GetAsync("/Reportes/Servicios?handler=Resultados&" + PeriodoReportes)).StatusCode);
        Assert.DoesNotContain("Centro de Reportes", await recepcion.GetStringAsync("/Ordenes"));
        using var externo = frontend.CreateClient();
        externo.DefaultRequestHeaders.Add("X-Prueba-Rol", "Externo");
        Assert.Equal(HttpStatusCode.Forbidden, (await externo.GetAsync($"/Ordenes/Comprobante?id={id}&handler=Archivo")).StatusCode);
    });

    [Fact]
    public async Task Reportes_RespetaContratosDeP1P2YEntregaSoloPdfDeGateway()
    {
        using var doble = new GatewayReportesDoble();
        await ConCatalogosAsync(async (_, frontend) =>
        {
            using var http = frontend.CreateClient();
            foreach (var criterio in new[] { "fecha", "total" })
            {
                var url = $"/Reportes/Ordenes?handler=Resultados&{PeriodoReportes}&Ordenar={criterio}&Descendente=false";
                var vista = WebUtility.HtmlDecode(await http.GetStringAsync(url));
                Assert.Contains("Alineación de prueba", vista);
                Assert.Contains("Confirmada", vista);
                Assert.Contains("Anulada", vista);
                Assert.DoesNotContain("<html", vista);
                Assert.True(vista.IndexOf(doble.OrdenId.ToString(), StringComparison.Ordinal) <
                            vista.IndexOf(doble.OtraOrdenId.ToString(), StringComparison.Ordinal));
                Assert.Equal("/api/reportes/r2", doble.UltimaRuta.AbsolutePath);
                var consulta = QueryHelpers.ParseQuery(doble.UltimaRuta.Query);
                Assert.Equal(criterio, consulta["ordenar"].ToString());
                Assert.Equal("false", consulta["descendente"].ToString());
                Assert.Equal("2026-12-01T00:00:00.0000000-04:00", consulta["desde"].ToString());
                Assert.Equal("2026-12-06T00:00:00.0000000-04:00", consulta["hastaExclusiva"].ToString());
            }

            var llamadas = doble.Llamadas;
            var periodoInvalido = WebUtility.HtmlDecode(await http.GetStringAsync("/Reportes/Servicios?Desde=2026-12-05&Hasta=2026-12-01"));
            Assert.Contains("Selecciona un período válido", periodoInvalido);
            Assert.Equal(llamadas, doble.Llamadas);
            Assert.DoesNotContain("No se encontraron", periodoInvalido);

            var resumen = WebUtility.HtmlDecode(await http.GetStringAsync("/Reportes/Servicios?" + PeriodoReportes));
            Assert.Contains("Órdenes confirmadas", resumen);
            Assert.Contains("Total sin impuestos", resumen);
            Assert.Contains("Bs. 160,00", resumen);
            Assert.Contains("Bs. 40,00", resumen);
            Assert.Contains("Alineación", resumen);
            Assert.Contains(">3</td>", resumen);
            Assert.Contains("style=\"width:33.33%\"", resumen);
            Assert.Contains("style=\"width:100%\"", resumen);
            Assert.Equal("/api/reportes/r3", doble.UltimaRuta.AbsolutePath);
            Assert.DoesNotContain("ordenar", doble.UltimaRuta.Query);
            Assert.DoesNotContain("Bearer", resumen);

            doble.ReporteInvalido = true;
            foreach (var rutaReporte in new[] { "/Reportes/Ordenes?", "/Reportes/Servicios?" })
            {
                var vistaInvalida = WebUtility.HtmlDecode(await http.GetStringAsync(rutaReporte + PeriodoReportes));
                Assert.Contains("El servicio de Reportes no está disponible", vistaInvalida);
                Assert.DoesNotContain("No se encontraron", vistaInvalida);
            }
            doble.ReporteInvalido = false;

            doble.SinResultados = true;
            Assert.Contains("No se encontraron órdenes", WebUtility.HtmlDecode(await http.GetStringAsync("/Reportes/Ordenes?" + PeriodoReportes)));
            Assert.Contains("No se encontraron servicios", WebUtility.HtmlDecode(await http.GetStringAsync("/Reportes/Servicios?" + PeriodoReportes)));
            doble.SinResultados = false;
            doble.EstadoReporte = HttpStatusCode.Forbidden;
            Assert.Contains("No tienes permisos", await http.GetStringAsync("/Reportes/Servicios?" + PeriodoReportes));
            doble.EstadoReporte = HttpStatusCode.ServiceUnavailable;
            Assert.Contains("no está disponible", WebUtility.HtmlDecode(await http.GetStringAsync("/Reportes/Servicios?" + PeriodoReportes)));
            doble.EstadoReporte = HttpStatusCode.OK;

            var ruta = $"/Ordenes/Comprobante?id={doble.OrdenId}&handler=Archivo";
            Assert.Contains("Volver a órdenes", WebUtility.HtmlDecode(await http.GetStringAsync($"/Ordenes/Comprobante?id={doble.OrdenId}")));
            using var inline = await http.GetAsync(ruta);
            Assert.Equal("application/pdf", inline.Content.Headers.ContentType?.MediaType);
            Assert.Equal("inline", inline.Content.Headers.ContentDisposition?.DispositionType);
            Assert.True(inline.Headers.CacheControl?.NoStore);
            Assert.Equal(GatewayReportesDoble.Pdf, await inline.Content.ReadAsByteArrayAsync());
            Assert.Equal($"/api/reportes/comprobantes/{doble.OrdenId:D}", doble.UltimaRuta.AbsolutePath);

            using var descarga = await http.GetAsync(ruta + "&descargar=true");
            Assert.Equal("attachment", descarga.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal($"comprobante-{doble.OrdenId:D}.pdf", descarga.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.Equal(GatewayReportesDoble.Pdf, await descarga.Content.ReadAsByteArrayAsync());

            doble.EstadoPdf = HttpStatusCode.Accepted;
            Assert.Equal(HttpStatusCode.Accepted, (await http.GetAsync(ruta)).StatusCode);
            doble.EstadoPdf = HttpStatusCode.NotFound;
            Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(ruta)).StatusCode);
            doble.EstadoPdf = HttpStatusCode.ServiceUnavailable;
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync(ruta)).StatusCode);
            doble.EstadoPdf = HttpStatusCode.OK;
            doble.PdfInvalido = true;
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync(ruta)).StatusCode);
            doble.PdfInvalido = false;

            using var rutaExterna = frontend.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
                c.AddInMemoryCollection(new Dictionary<string, string?> { ["Reportes:RutaR2"] = "https://externo.example/r2" })));
            using var clienteExterno = rutaExterna.CreateClient();
            llamadas = doble.Llamadas;
            Assert.Contains("no está disponible", WebUtility.HtmlDecode(await clienteExterno.GetStringAsync("/Reportes/Ordenes?" + PeriodoReportes)));
            Assert.Equal(llamadas, doble.Llamadas);

            if (Environment.GetEnvironmentVariable("P53_PRUEBA_NAVEGADOR") is { } modulo)
            {
                using var visual = frontend.WithWebHostBuilder(_ => { });
                visual.UseKestrel(0);
                using var servidor = visual.CreateClient();
                await VerificarNavegadorReportesAsync(servidor.BaseAddress!, modulo, doble.OrdenId);
            }
        }, builder => ConfigurarDobleReportes(builder, doble));
    }

    private static void ConfigurarDobleReportes(IWebHostBuilder builder, GatewayReportesDoble doble)
    {
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Reportes:RutaR2"] = "api/reportes/r2",
            ["Reportes:RutaR3"] = "api/reportes/r3",
            ["Reportes:ComprobantesHabilitados"] = "true"
        }));
        builder.ConfigureTestServices(s => s.AddHttpClient<ClienteReportes>().ConfigurePrimaryHttpMessageHandler(() => doble));
    }

    private static async Task VerificarNavegadorReportesAsync(Uri url, string modulo, Guid ordenId)
    {
        var inicio = new ProcessStartInfo("node")
        {
            WorkingDirectory = Raiz(), UseShellExecute = false, RedirectStandardError = true
        };
        inicio.ArgumentList.Add(Path.Combine("tests", "AutoTallerPro.GrupoUno.Tests", "reportes-ui.cjs"));
        inicio.ArgumentList.Add(url.AbsoluteUri);
        inicio.ArgumentList.Add(modulo);
        inicio.ArgumentList.Add(ordenId.ToString("D"));
        using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No se inició Node.js.");
        var errores = proceso.StandardError.ReadToEndAsync();
        await proceso.WaitForExitAsync();
        Assert.True(proceso.ExitCode == 0, await errores);
    }

    [Fact]
    public async Task RazorExportaConLosFiltrosAplicadosYConservaLosPermisos()
    {
        using var doble = new GatewayReportesDoble();
        await ConCatalogosAsync(async (_, frontend) =>
        {
            frontend.ClientOptions.AllowAutoRedirect = false;
            using var admin = frontend.CreateClient();
            using var recepcion = frontend.CreateClient();
            recepcion.DefaultRequestHeaders.Add("X-Prueba-Rol", "Recepcionista");
            foreach (var (pagina, ruta, archivo) in new[]
            {
                ("Ordenes", "r2", "reporte-ordenes"),
                ("Servicios", "r3", "resumen-servicios")
            })
            {
                var filtros = $"{PeriodoReportes}&Ordenar=total&Descendente=false";
                var html = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Reportes/{pagina}?handler=Resultados&{filtros}"));
                Assert.Contains("Ver PDF", html);
                Assert.Contains("Exportar Excel", html);
                Assert.Contains("Desde=2026-12-01", html);
                Assert.Contains("Hasta=2026-12-05", html);
                if (pagina == "Ordenes") Assert.Contains("Ordenar=total", html);

                var exportacion = $"/Reportes/{pagina}?handler=Exportar&{filtros}";
                Assert.Equal(HttpStatusCode.Forbidden, (await recepcion.GetAsync(exportacion + "&formato=pdf")).StatusCode);
                using var vista = await admin.GetAsync(exportacion + "&formato=pdf");
                Assert.Equal(HttpStatusCode.OK, vista.StatusCode);
                Assert.Null(vista.Content.Headers.ContentDisposition);
                Assert.Equal(GatewayReportesDoble.Pdf, await vista.Content.ReadAsByteArrayAsync());
                Assert.Equal($"/api/reportes/{ruta}/exportar/pdf", doble.UltimaRuta.AbsolutePath);
                Assert.Contains("2026-12-06", doble.UltimaRuta.Query);
                using var pdf = await admin.GetAsync(exportacion + "&formato=pdf&descargar=true");
                Assert.Equal($"{archivo}.pdf", pdf.Content.Headers.ContentDisposition?.FileNameStar);
                using var excel = await admin.GetAsync(exportacion + "&formato=xlsx");
                Assert.Equal($"{archivo}.xlsx", excel.Content.Headers.ContentDisposition?.FileNameStar);
                Assert.Equal($"/api/reportes/{ruta}/exportar/xlsx", doble.UltimaRuta.AbsolutePath);
                if (pagina == "Ordenes")
                {
                    Assert.Contains("ordenar=total", doble.UltimaRuta.Query);
                    Assert.Contains("descendente=false", doble.UltimaRuta.Query);
                }
            }
            doble.PdfInvalido = true;
            Assert.Equal(HttpStatusCode.BadGateway, (await admin.GetAsync(
                $"/Reportes/Ordenes?handler=Exportar&{PeriodoReportes}&formato=pdf")).StatusCode);
        }, builder => ConfigurarDobleReportes(builder, doble));
    }

    private sealed class GatewayReportesDoble : HttpMessageHandler
    {
        public static readonly byte[] Pdf = CrearPdfDePrueba();
        private static readonly DateTimeOffset Fecha = new(2026, 12, 5, 16, 0, 0, TimeSpan.Zero);
        private static readonly Guid ClienteId = Guid.NewGuid();
        private static readonly Guid VehiculoId = Guid.NewGuid();
        private static readonly Guid CategoriaId = Guid.NewGuid();
        private static readonly ServicioReporte Servicio = new(Guid.NewGuid(), "Alineación de prueba", CategoriaId, "Alineación");

        public Guid OrdenId { get; } = Guid.NewGuid();
        public Guid OtraOrdenId { get; } = Guid.NewGuid();
        public Uri UltimaRuta { get; private set; } = new("http://127.0.0.1");
        public int Llamadas { get; private set; }
        public bool SinResultados { get; set; }
        public bool ReporteInvalido { get; set; }
        public bool PdfInvalido { get; set; }
        public HttpStatusCode EstadoPdf { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode EstadoReporte { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken cancelacion)
        {
            Assert.Equal(HttpMethod.Get, solicitud.Method);
            Assert.Equal("Bearer", solicitud.Headers.Authorization?.Scheme);
            Assert.False(string.IsNullOrWhiteSpace(solicitud.Headers.Authorization?.Parameter));
            Assert.True(Guid.TryParse(Assert.Single(solicitud.Headers.GetValues("X-Correlation-Id")), out _));
            UltimaRuta = solicitud.RequestUri!;
            Assert.Equal("127.0.0.1", UltimaRuta.Host);
            Llamadas++;
            return Task.FromResult(Responder());
        }

        private HttpResponseMessage Responder()
        {
            if (UltimaRuta.AbsolutePath.Contains("/exportar/", StringComparison.Ordinal))
            {
                var esPdf = UltimaRuta.AbsolutePath.EndsWith("/pdf", StringComparison.Ordinal);
                var bytes = esPdf ? (PdfInvalido ? "inválido"u8.ToArray() : Pdf) : "PK\x03\x04 prueba"u8.ToArray();
                var contenido = new ByteArrayContent(bytes);
                contenido.Headers.ContentType = new(esPdf ? "application/pdf" :
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
                return new(HttpStatusCode.OK) { Content = contenido };
            }

            if (UltimaRuta.AbsolutePath == $"/api/reportes/comprobantes/{OrdenId:D}")
            {
                if (EstadoPdf != HttpStatusCode.OK) return new(EstadoPdf);

                var contenido = new ByteArrayContent(PdfInvalido ? "no es un pdf"u8.ToArray() : Pdf);
                contenido.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
                return new(HttpStatusCode.OK) { Content = contenido };
            }

            if (EstadoReporte != HttpStatusCode.OK) return new(EstadoReporte);
            if (ReporteInvalido)
                return UltimaRuta.AbsolutePath == "/api/reportes/r2"
                    ? Json(new FilaReporteR2?[] { null })
                    : Json(new ReporteR3([null!], 160m, 2));

            return UltimaRuta.AbsolutePath switch
            {
                "/api/reportes/r2" => Json(SinResultados ? Array.Empty<FilaReporteR2>() : new[]
                {
                    new FilaReporteR2(OrdenId, ClienteId, VehiculoId, Fecha, 120m, EstadoOrdenLectura.Confirmada, [Servicio]),
                    new FilaReporteR2(OtraOrdenId, ClienteId, VehiculoId, Fecha.AddDays(-1), 40m, EstadoOrdenLectura.Anulada, [Servicio])
                }),
                "/api/reportes/r3" => Json(SinResultados ? new ReporteR3([], 0, 0) : new ReporteR3(
                    [new(Guid.NewGuid(), "Mantenimiento", 3, 120m), new(CategoriaId, "Alineación", 1, 40m)], 160m, 2)),
                _ => new(HttpStatusCode.NotFound)
            };
        }

        private static HttpResponseMessage Json<T>(T contenido) => new(HttpStatusCode.OK) { Content = JsonContent.Create(contenido) };

        private static byte[] CrearPdfDePrueba()
        {
            const string texto = "BT /F1 22 Tf 40 220 Td (Comprobante de prueba) Tj ET";
            var objetos = new[]
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 300] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
                $"<< /Length {texto.Length} >>\nstream\n{texto}\nendstream"
            };
            var pdf = new StringBuilder("%PDF-1.4\n");
            var offsets = new List<int>();
            foreach (var objeto in objetos)
            {
                offsets.Add(pdf.Length);
                pdf.Append($"{offsets.Count} 0 obj\n{objeto}\nendobj\n");
            }

            var inicioXref = pdf.Length;
            pdf.Append($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
            foreach (var offset in offsets) pdf.Append($"{offset:0000000000} 00000 n \n");
            pdf.Append($"trailer\n<< /Root 1 0 R /Size {offsets.Count + 1} >>\nstartxref\n{inicioXref}\n%%EOF\n");
            return Encoding.ASCII.GetBytes(pdf.ToString());
        }
    }
}
