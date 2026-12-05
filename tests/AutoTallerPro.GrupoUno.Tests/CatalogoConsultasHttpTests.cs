using System.Net;
using System.Net.Http.Json;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
using AutoTallerPro.ConsultasOrdenes.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AutoTallerPro.Servicios.Application.Puertos;
using AutoTallerPro.Servicios.Domain;
using Api = AutoTallerPro.Servicios.Api.ApiAssembly;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class CatalogoConsultasHttpTests
{
    private static readonly ContextoConsulta Contexto = new(new(TokensPrueba.Emisor, "usuario-prueba"), Guid.NewGuid());
    [Fact] public async Task AdaptadorConsumeDtosRealesDeApiServiciosConJwtValidado()
    {
        var categorias = new CategoriaServicioMemoria(); var servicios = new ServicioMemoria();
        var categoria = CategoriaServicio.Crear(Guid.NewGuid(), "Mantenimiento", null, true).Valor;
        var servicio = Servicio.Crear(Guid.NewGuid(), categoria.Id, "Cambio de aceite", null, 900m, 30, true).Valor;
        categorias.Datos.Add(categoria.Id, categoria); servicios.Datos.Add(servicio.Id, servicio);
        using var fabrica = new FabricaPrueba<Api>(s =>
        {
            s.RemoveAll<ICategoriaServicioRepositorio>(); s.AddSingleton<ICategoriaServicioRepositorio>(categorias);
            s.RemoveAll<IServicioRepositorio>(); s.AddSingleton<IServicioRepositorio>(servicios);
        });
        using var http = fabrica.CreateDefaultClient(new PrefijoGateway());
        var r = await new ClienteCatalogoServiciosHttp(http, new Token(TokensPrueba.Crear())).ObtenerAsync(Contexto, default);
        Assert.True(r.EsExitoso); Assert.Equal(servicio.Id, r.Valor.Servicios.Single().Id);
        Assert.Equal(categoria.Nombre, r.Valor.Categorias.Single().Nombre);
    }
    [Theory] [InlineData(401, TipoErrorConsulta.NoAutorizado)] [InlineData(403, TipoErrorConsulta.Prohibido)]
    [InlineData(503, TipoErrorConsulta.NoDisponible)] [InlineData(404, TipoErrorConsulta.ContratoInvalido)]
    public async Task ErroresHttpNoSeOcultan(int estado, TipoErrorConsulta tipo)
    {
        using var http = new HttpClient(new Respuesta((HttpStatusCode)estado, "[]")) { BaseAddress = new("https://gateway.ejemplo.invalid/") };
        var r = await new ClienteCatalogoServiciosHttp(http, new Token("token-de-prueba")).ObtenerAsync(Contexto, default);
        Assert.Equal(tipo, r.Error!.Tipo);
    }
    [Theory] [InlineData("null")] [InlineData("no-es-json")]
    public async Task RespuestaInvalidaNoPareceCatalogoVacio(string json)
    {
        using var http = new HttpClient(new Respuesta(HttpStatusCode.OK, json)) { BaseAddress = new("https://gateway.ejemplo.invalid/") };
        Assert.Equal(TipoErrorConsulta.ContratoInvalido, (await new ClienteCatalogoServiciosHttp(http, new Token("prueba")).ObtenerAsync(Contexto, default)).Error!.Tipo);
    }
    [Fact] public async Task SinTokenNoSeEnviaPeticion()
    {
        var manejador = new Respuesta(HttpStatusCode.OK, "[]");
        using var http = new HttpClient(manejador) { BaseAddress = new("https://gateway.ejemplo.invalid/") };
        var r = await new ClienteCatalogoServiciosHttp(http, new Token(null)).ObtenerAsync(Contexto, default);
        Assert.Equal(TipoErrorConsulta.NoAutorizado, r.Error!.Tipo); Assert.Equal(0, manejador.Llamadas);
    }
    [Fact] public async Task PropagaBearerYCorrelacionEnAmbasConsultas()
    {
        var manejador = new Respuesta(HttpStatusCode.OK, "[]");
        using var http = new HttpClient(manejador) { BaseAddress = new("https://gateway.ejemplo.invalid/") };
        Assert.True((await new ClienteCatalogoServiciosHttp(http, new Token("prueba")).ObtenerAsync(Contexto, default)).EsExitoso);
        Assert.Equal(2, manejador.Llamadas); Assert.All(manejador.Cabeceras, x => Assert.Equal(("Bearer prueba", Contexto.CorrelationId.ToString()), x));
    }
    private sealed class Token(string? valor) : ITokenAccesoConsulta { public Task<string?> ObtenerAsync(CancellationToken ct) => Task.FromResult(valor); }
    private sealed class PrefijoGateway : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            request.RequestUri = new Uri(request.RequestUri!.GetLeftPart(UriPartial.Authority) + request.RequestUri.AbsolutePath.Replace("/api/servicios", ""));
            return base.SendAsync(request, ct);
        }
    }
    private sealed class Respuesta(HttpStatusCode estado, string json) : HttpMessageHandler
    {
        internal int Llamadas;
        internal List<(string?, string)> Cabeceras = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Llamadas++; Cabeceras.Add((request.Headers.Authorization?.ToString(), request.Headers.GetValues("X-Correlation-Id").Single()));
            return Task.FromResult(new HttpResponseMessage(estado) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
