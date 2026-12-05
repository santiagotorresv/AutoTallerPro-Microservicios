using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Infrastructure.Http;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ConsultasOrdenesHttpTests
{
    [Fact] public async Task AdaptadoresHttpListanUnaFilaPorOrdenYDevuelvenDetalleSinEscribir()
    {
        var datos = new ConsultasOrdenesTests.Datos(); datos.Cabeceras.Add(datos.Cabeceras[0]);
        using var servidor = Crear(datos); using var http = servidor.GetTestClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/ordenes-trabajo")).StatusCode);
        http.DefaultRequestHeaders.Add("X-Test-Rol", "Cliente");
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/ordenes-trabajo")).StatusCode);
        http.DefaultRequestHeaders.Remove("X-Test-Rol"); http.DefaultRequestHeaders.Add("X-Test-Rol", "Administrador");
        var correlacion = Guid.NewGuid(); http.DefaultRequestHeaders.Add("X-Correlation-Id", correlacion.ToString());
        var respuesta = await http.GetAsync("/api/ordenes-trabajo");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(3, (await respuesta.Content.ReadFromJsonAsync<CabeceraOrden[]>())!.Length);
        Assert.Equal(correlacion.ToString(), respuesta.Headers.GetValues("X-Correlation-Id").Single());
        var detalle = await http.GetFromJsonAsync<DetalleOrden>($"/api/ordenes-trabajo/{datos.Id(3)}");
        Assert.Equal(2, detalle!.Lineas.Count); Assert.Equal(60m, detalle.Cabecera.Subtotal);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/ordenes-trabajo/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await http.PostAsJsonAsync("/api/ordenes-trabajo", new { })).StatusCode);
        Assert.Contains(datos.Bitacora, x => x.Actor.Sujeto == "actor-http" && x.CorrelationId == correlacion);
    }
    [Fact] public async Task AdaptadoresReportesProducenR2YR3YErroresExplicitos()
    {
        var datos = new ConsultasOrdenesTests.Datos(); using var servidor = Crear(datos); using var http = servidor.GetTestClient();
        http.DefaultRequestHeaders.Add("X-Test-Rol", "Recepcionista");
        var periodo = "desde=2026-01-01T00:00:00Z&hastaExclusiva=2026-02-01T00:00:00Z";
        var r2 = await http.GetFromJsonAsync<FilaReporteR2[]>("/api/reportes/r2?" + periodo + "&ordenar=total");
        Assert.Equal(datos.Id(2), r2![0].OrdenId);
        var r3 = await http.GetFromJsonAsync<ReporteR3>("/api/reportes/r3?" + periodo);
        Assert.Equal(110m, r3!.TotalSinImpuestos);
        datos.Fallar = "catalogo";
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync("/api/reportes/r3?" + periodo)).StatusCode);
        http.DefaultRequestHeaders.Add("X-Correlation-Id", "invalido");
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/ordenes-trabajo")).StatusCode);
    }
    private static IHost Crear(ConsultasOrdenesTests.Datos datos)
        => new HostBuilder().ConfigureWebHost(web => web.UseTestServer().ConfigureServices(s =>
        {
            s.AddLogging(); s.AddRouting();
            s.AddAuthentication("PruebaConsultas").AddScheme<AuthenticationSchemeOptions, AutenticacionPrueba>("PruebaConsultas", _ => { });
            s.AddAuthorization(o => o.AddPolicy("PersonalAutorizado", p => p.RequireAuthenticatedUser().RequireRole("Administrador", "Recepcionista")));
            s.AddSingleton<IListadoOrdenes>(datos); s.AddSingleton<IDetalleOrdenes>(datos);
            s.AddSingleton<ICatalogoServiciosConsulta>(datos); s.AddSingleton<IBitacoraConsultas>(datos);
            s.AgregarConsultasOrdenesP1P2();
        }).Configure(app =>
        {
            app.UseRouting(); app.UseAuthentication(); app.UseAuthorization();
            app.UseEndpoints(e =>
            {
                e.MapGroup("/api/ordenes-trabajo").MapearLecturasOrdenes("PersonalAutorizado");
                e.MapGroup("/api/reportes").MapearReportesP1P2("PersonalAutorizado");
            });
        })).Start();
    // Esquema exclusivo del TestServer; no se registra en ninguna aplicación del producto.
    private sealed class AutenticacionPrueba(IOptionsMonitor<AuthenticationSchemeOptions> opciones,
        ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var rol = Request.Headers["X-Test-Rol"].ToString();
            if (rol.Length == 0) return Task.FromResult(AuthenticateResult.NoResult());
            var identidad = new ClaimsIdentity([new("iss", TokensPrueba.Emisor), new("sub", "actor-http"), new(ClaimTypes.Role, rol)], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new(identidad), Scheme.Name)));
        }
    }
}
