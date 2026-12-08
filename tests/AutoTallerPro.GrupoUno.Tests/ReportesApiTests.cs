using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Domain;
using AutoTallerPro.Reportes.Infrastructure.Mensajeria;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ReportesApiTests
{
    private static readonly Guid ClienteId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid VehiculoId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ServicioId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid CategoriaId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid OrdenId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly DateTimeOffset Fecha = new(2026, 12, 5, 16, 0, 0, TimeSpan.Zero);
    private const string Periodo = "desde=2026-12-01T00:00:00-04:00&hastaExclusiva=2026-12-06T00:00:00-04:00";

    [Fact]
    public async Task ReportesAplicaPoliticasContratosYComprobantes()
    {
        using var fabrica = new FabricaReportes();
        using var http = fabrica.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await http.GetAsync("/api/reportes/ordenes?" + Periodo)).StatusCode);

        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TokensPrueba.Crear(rol: "Recepcionista"));
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/reportes/ordenes?" + Periodo)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await http.GetAsync("/api/reportes/resumen-servicios?" + Periodo)).StatusCode);

        var pdf = "%PDF-1.4 comprobante"u8.ToArray();
        fabrica.Comprobantes.Datos[OrdenId] = new ComprobanteOrden(OrdenId, EstadoComprobante.Generado, pdf,
            Fecha, new ActorReporte(TokensPrueba.Emisor, "usuario-prueba", "prueba"), Guid.NewGuid(), 1, null);
        using var generado = await http.GetAsync($"/api/reportes/comprobantes/{OrdenId}");
        Assert.Equal(HttpStatusCode.OK, generado.StatusCode);
        Assert.Equal("application/pdf", generado.Content.Headers.ContentType?.MediaType);
        Assert.Equal(pdf, await generado.Content.ReadAsByteArrayAsync());
        Assert.True(generado.Headers.CacheControl?.NoStore);

        Assert.Equal(HttpStatusCode.NotFound,
            (await http.GetAsync($"/api/reportes/comprobantes/{Guid.NewGuid()}")).StatusCode);

        fabrica.Comprobantes.Datos[OrdenId] = new ComprobanteOrden(OrdenId, EstadoComprobante.Pendiente, null,
            null, null, Guid.NewGuid(), 0, null);
        Assert.Equal(HttpStatusCode.Accepted,
            (await http.GetAsync($"/api/reportes/comprobantes/{OrdenId}")).StatusCode);

        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TokensPrueba.Crear(rol: "Administrador"));
        var correlacion = Guid.NewGuid();
        http.DefaultRequestHeaders.Add("X-Correlation-Id", correlacion.ToString());

        var r2 = await http.GetFromJsonAsync<FilaReporteR2[]>("/api/reportes/ordenes?" + Periodo +
            "&ordenar=total&descendente=true");
        var fila = Assert.Single(r2!);
        Assert.Equal(OrdenId, fila.OrdenId);
        Assert.Equal(116m, fila.Total);
        Assert.Equal(EstadoOrdenLectura.Confirmada, fila.Estado);
        Assert.Single(fila.Servicios);

        var r3 = await http.GetFromJsonAsync<ReporteR3>("/api/reportes/resumen-servicios?" + Periodo);
        Assert.Equal(100m, r3!.TotalSinImpuestos);
        Assert.Equal(1, r3.OrdenesConfirmadas);
        var categoria = Assert.Single(r3.Categorias);
        Assert.Equal(CategoriaId, categoria.CategoriaId);
        Assert.Equal(1, categoria.Cantidad);

        var alias = await http.GetFromJsonAsync<FilaReporteR2[]>("/api/reportes/r2?" + Periodo);
        Assert.Single(alias!);

        var respuestaR1 = await http.GetAsync($"/api/reportes/comprobantes/{OrdenId}");
        Assert.Equal(HttpStatusCode.Accepted, respuestaR1.StatusCode);
        Assert.Equal(correlacion.ToString(), respuestaR1.Headers.GetValues("X-Correlation-Id").Single());
        Assert.Equal(correlacion.ToString(),
            (await http.GetAsync("/api/reportes/r3?" + Periodo)).Headers.GetValues("X-Correlation-Id").Single());

        Assert.Contains(fabrica.Datos.Bitacora,
            x => x.CorrelationId == correlacion && x.Operacion == "GenerarR2" && x.Resultado == "Exitoso");
        Assert.Contains(fabrica.Datos.Bitacora,
            x => x.CorrelationId == correlacion && x.Operacion == "GenerarR3" && x.Resultado == "Exitoso");
        Assert.Contains(fabrica.Bitacora.Registros,
            x => x.CorrelacionId == correlacion && x.Operacion == "ConsultarR1");

        http.DefaultRequestHeaders.Remove("X-Correlation-Id");
        http.DefaultRequestHeaders.Add("X-Correlation-Id", "invalido");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.GetAsync("/api/reportes/ordenes?" + Periodo)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.GetAsync($"/api/reportes/comprobantes/{OrdenId}")).StatusCode);
    }

    [Fact]
    public async Task GatewayPublicaReportesSinPerderLaRutaYReescribeSalud()
    {
        using var reportes = new FabricaReportes();
        reportes.UseKestrel(0);
        using var api = reportes.CreateClient();
        using var gateway = new WebApplicationFactory<AutoTallerPro.GrupoUno.GatewayVerificacion.EntradaGateway>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Development")
                .UseContentRoot(Path.Combine(Raiz(), "gateway/AutoTallerPro.Gateway"))
                .ConfigureAppConfiguration((_, configuracion) =>
                {
                    configuracion.AddJsonFile(Path.Combine(Raiz(), "gateway/AutoTallerPro.Gateway/appsettings.json"));
                    configuracion.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ReverseProxy:Clusters:ms-reportes:Destinations:principal:Address"] = api.BaseAddress!.ToString()
                    });
                })
                .ConfigureServices(TokensPrueba.Configurar));
        using var proxy = gateway.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await proxy.GetAsync("/api/reportes/salud")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await proxy.GetAsync("/api/reportes/ordenes?" + Periodo)).StatusCode);

        proxy.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TokensPrueba.Crear(rol: "Administrador"));
        var filas = await proxy.GetFromJsonAsync<FilaReporteR2[]>("/api/reportes/ordenes?" + Periodo);
        Assert.Single(filas!);
        using var archivo = await proxy.GetAsync("/api/reportes/resumen-servicios/exportar/pdf?" + Periodo);
        Assert.Equal(HttpStatusCode.OK, archivo.StatusCode);
        Assert.Equal("application/pdf", archivo.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("ordenes", "reporte-ordenes", "pdf")]
    [InlineData("ordenes", "reporte-ordenes", "xlsx")]
    [InlineData("resumen-servicios", "resumen-servicios", "pdf")]
    [InlineData("resumen-servicios", "resumen-servicios", "xlsx")]
    public async Task ExportacionesProtegenLosDatosYGeneranArchivosValidos(string modulo, string nombre, string formato)
    {
        using var fabrica = new FabricaReportes();
        using var http = fabrica.CreateClient();
        var ruta = $"/api/reportes/{modulo}/exportar/{formato}?{Periodo}&ordenar=total&descendente=true";
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync(ruta)).StatusCode);
        http.DefaultRequestHeaders.Authorization = new("Bearer", TokensPrueba.Crear(rol: "Recepcionista"));
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync(ruta)).StatusCode);
        http.DefaultRequestHeaders.Authorization = new("Bearer", TokensPrueba.Crear(rol: "Administrador"));
        fabrica.Datos.SoloHistorico = true;

        using var respuesta = await http.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.True(respuesta.Headers.CacheControl?.NoStore);
        Assert.Equal($"{nombre}.{formato}", respuesta.Content.Headers.ContentDisposition?.FileNameStar);
        var bytes = await respuesta.Content.ReadAsByteArrayAsync();
        if (formato == "pdf")
        {
            Assert.Equal("application/pdf", respuesta.Content.Headers.ContentType?.MediaType);
            Assert.True(bytes.AsSpan().StartsWith("%PDF-"u8));
        }
        else
        {
            using var libro = new XLWorkbook(new MemoryStream(bytes));
            var hoja = libro.Worksheet(1);
            Assert.Contains("01/12/2026 al 05/12/2026", hoja.Cell(3, 1).GetString());
            if (modulo == "ordenes")
            {
                Assert.Contains("total descendente", hoja.Cell(3, 1).GetString());
                Assert.Equal(OrdenId.ToString(), hoja.Cell(7, 1).GetString());
                Assert.Equal(new DateTime(2026, 12, 5), hoja.Cell(7, 2).GetDateTime());
                Assert.Equal(116m, hoja.Cell(7, 6).GetValue<decimal>());
            }
            else
            {
                Assert.Equal("Alineación", hoja.Cell(8, 1).GetString());
                Assert.Equal(1, hoja.Cell(8, 2).GetValue<int>());
                Assert.Equal(100m, hoja.Cell(8, 3).GetValue<decimal>());
                Assert.Equal(2, hoja.Pictures.Count());
            }
        }
    }

    [Fact]
    public async Task ExportacionesCompartenValidacionesDeLosReportes()
    {
        using var fabrica = new FabricaReportes();
        using var http = fabrica.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", TokensPrueba.Crear(rol: "Administrador"));
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/reportes/ordenes/exportar/csv?" + Periodo)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.GetAsync("/api/reportes/ordenes/exportar/pdf?" + Periodo + "&ordenar=cliente")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync(
            "/api/reportes/resumen-servicios/exportar/xlsx?desde=2026-12-06T00:00:00-04:00&hastaExclusiva=2026-12-01T00:00:00-04:00"))
            .StatusCode);
        using var vacio = await http.GetAsync(
            "/api/reportes/resumen-servicios/exportar/pdf?desde=2026-11-01T00:00:00-04:00&hastaExclusiva=2026-11-06T00:00:00-04:00");
        Assert.Equal(HttpStatusCode.OK, vacio.StatusCode);
        Assert.True((await vacio.Content.ReadAsByteArrayAsync()).AsSpan().StartsWith("%PDF-"u8));

        fabrica.Datos.CatalogoCaido = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync("/api/reportes/ordenes/exportar/pdf?" + Periodo)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await http.GetAsync("/api/reportes/resumen-servicios/exportar/xlsx?" + Periodo)).StatusCode);
    }

    private static string Raiz()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "AutoTallerPro.sln")))
            directorio = directorio.Parent;
        return directorio?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }

    private sealed class FabricaReportes : WebApplicationFactory<AutoTallerPro.Reportes.Api.ApiAssembly>
    {
        public DatosReportes Datos { get; } = new();
        public ComprobantesFalso Comprobantes { get; } = new();
        public BitacoraFalso Bitacora { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuracion) => configuracion.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Database:Host"] = "127.0.0.1",
                    ["Database:Port"] = "3309",
                    ["Database:Name"] = "reportes",
                    ["Database:User"] = "reportes_pruebas",
                    ["Database:Password"] = "reportes_pruebas",
                    ["RabbitMq:Habilitado"] = "false"
                }));
            builder.ConfigureServices(servicios =>
            {
                TokensPrueba.Configurar(servicios);
                var consumidor = servicios.FirstOrDefault(x =>
                    x.ImplementationType == typeof(ConsumidorConfirmacionRabbitMq));
                if (consumidor is not null) servicios.Remove(consumidor);

                servicios.RemoveAll<IListadoOrdenes>();
                servicios.AddSingleton<IListadoOrdenes>(Datos);
                servicios.RemoveAll<IDetalleOrdenes>();
                servicios.AddSingleton<IDetalleOrdenes>(Datos);
                servicios.RemoveAll<ICatalogoServiciosConsulta>();
                servicios.AddSingleton<ICatalogoServiciosConsulta>(Datos);
                servicios.RemoveAll<IBitacoraConsultas>();
                servicios.AddSingleton<IBitacoraConsultas>(Datos);
                servicios.RemoveAll<IComprobantes>();
                servicios.AddSingleton<IComprobantes>(Comprobantes);
                servicios.RemoveAll<IBitacoraReportes>();
                servicios.AddSingleton<IBitacoraReportes>(Bitacora);
                servicios.RemoveAll<IInboxEventos>();
                servicios.AddSingleton<IInboxEventos>(new InboxFalso());
                servicios.RemoveAll<IGeneradorComprobante>();
                servicios.AddSingleton<IGeneradorComprobante>(new GeneradorFalso());
                servicios.RemoveAll<ITokenAccesoConsulta>();
                servicios.AddSingleton<ITokenAccesoConsulta>(new TokenFalso());
            });
        }
    }

    private sealed class DatosReportes : IListadoOrdenes, IDetalleOrdenes, ICatalogoServiciosConsulta, IBitacoraConsultas
    {
        private static readonly CabeceraOrden Cabecera = new(OrdenId, ClienteId, VehiculoId, null, Fecha,
            100m, 16m, 116m, EstadoOrdenLectura.Confirmada,
            new ActorConsulta("https://identidad.ejemplo.invalid/realms/autotaller", "usuario-prueba"));
        private static readonly DetalleOrden Detalle = new(Cabecera,
            [new(Guid.Parse("66666666-6666-6666-6666-666666666666"), ServicioId, 1, 100m, 100m, "Alineación", "Alineación")]);
        private static readonly CatalogoServicios Catalogo = new(
            [new ServicioCatalogo(ServicioId, CategoriaId, "Alineación")],
            [new CategoriaCatalogo(CategoriaId, "Alineación")]);

        public List<RegistroConsulta> Bitacora { get; } = [];
        public bool SoloHistorico { get; set; }
        public bool CatalogoCaido { get; set; }

        public Task<ResultadoConsulta<IReadOnlyList<CabeceraOrden>>> ListarAsync(ContextoConsulta contexto,
            CancellationToken ct)
            => Task.FromResult(ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Exito([Cabecera]));

        public Task<ResultadoConsulta<DetalleOrden>> ObtenerAsync(Guid id, ContextoConsulta contexto,
            CancellationToken ct)
            => Task.FromResult(id == OrdenId
                ? ResultadoConsulta<DetalleOrden>.Exito(Detalle)
                : ResultadoConsulta<DetalleOrden>.Fallo("orden.no_encontrada", "No existe.",
                    TipoErrorConsulta.NoEncontrado));

        public Task<ResultadoConsulta<CatalogoServicios>> ObtenerAsync(ContextoConsulta contexto, CancellationToken ct)
            => Task.FromResult(CatalogoCaido
                ? ResultadoConsulta<CatalogoServicios>.Fallo("catalogo.caido", "Catálogo no disponible.", TipoErrorConsulta.NoDisponible)
                : ResultadoConsulta<CatalogoServicios>.Exito(SoloHistorico ? new([], []) : Catalogo));

        public Task RegistrarAsync(RegistroConsulta registro, CancellationToken ct)
        {
            Bitacora.Add(registro);
            return Task.CompletedTask;
        }
    }

    private sealed class ComprobantesFalso : IComprobantes
    {
        public Dictionary<Guid, ComprobanteOrden> Datos { get; } = [];

        public Task<ComprobanteOrden?> ObtenerAsync(Guid ordenId, CancellationToken ct)
            => Task.FromResult(Datos.TryGetValue(ordenId, out var valor) ? valor : null);

        public Task GuardarPendienteAsync(Guid ordenId, ActorReporte actor, Guid correlacion, CancellationToken ct)
            => Task.CompletedTask;

        public Task GuardarGeneradoAsync(ComprobanteOrden comprobante, CancellationToken ct)
        {
            Datos[comprobante.OrdenId] = comprobante;
            return Task.CompletedTask;
        }

        public Task MarcarFallidoAsync(Guid ordenId, string error, CancellationToken ct) => Task.CompletedTask;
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

    private sealed class InboxFalso : IInboxEventos
    {
        public Task<ResultadoInbox> RegistrarAsync(Guid messageId, string huella, Guid ordenId, CancellationToken ct)
            => Task.FromResult(ResultadoInbox.Nuevo);

        public Task MarcarProcesadoAsync(Guid messageId, CancellationToken ct) => Task.CompletedTask;

        public Task MarcarFallidoAsync(Guid messageId, string error, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class GeneradorFalso : IGeneradorComprobante
    {
        public byte[] Generar(DatosComprobante datos) => "%PDF-1.4 prueba"u8.ToArray();
    }

    private sealed class TokenFalso : ITokenAccesoConsulta
    {
        public Task<string?> ObtenerAsync(CancellationToken ct) => Task.FromResult<string?>("token-de-prueba");
    }
}
