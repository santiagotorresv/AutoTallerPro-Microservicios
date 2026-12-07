using System.Security.Claims;
using AutoTallerPro.Auditoria;
using AutoTallerPro.Auditoria.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed class AuditoriaOperacionesTests
{
    [Theory]
    [InlineData("GET", 200)]
    [InlineData("POST", 201)]
    [InlineData("PUT", 400)]
    [InlineData("DELETE", 204)]
    public async Task RegistraActorAntesDeEjecutarYConservaResultadoSinDatosSensibles(string metodo, int estado)
    {
        var auditoria = new AuditoriaHttpMemoria();
        var contexto = Contexto(auditoria, metodo);
        var correlacion = Guid.NewGuid(); contexto.Request.Headers["X-Correlation-Id"] = correlacion.ToString();
        var ejecutada = false;
        var middleware = new AuditoriaOperacionesMiddleware(c =>
        {
            var intento = Assert.Single(auditoria.Inicios.Values);
            Assert.Equal("usuario-prueba", intento.Sujeto);
            Assert.Equal("https://identidad", intento.Emisor);
            Assert.Equal("/clientes/{id:guid}", intento.Ruta);
            Assert.Equal(correlacion, intento.CorrelacionId);
            Assert.DoesNotContain("secreto", intento.ToString());
            ejecutada = true; c.Response.StatusCode = estado; return Task.CompletedTask;
        }, NullLogger<AuditoriaOperacionesMiddleware>.Instance);
        await middleware.InvokeAsync(contexto);
        Assert.True(ejecutada);
        Assert.Equal(estado, Assert.Single(auditoria.Cierres.Values));
    }

    [Fact]
    public async Task ExcepcionDeNegocioConservaIntentoYRegistra500()
    {
        var auditoria = new AuditoriaHttpMemoria(); var contexto = Contexto(auditoria, "DELETE");
        var middleware = new AuditoriaOperacionesMiddleware(_ => throw new IOException("fallo"),
            NullLogger<AuditoriaOperacionesMiddleware>.Instance);
        await Assert.ThrowsAsync<IOException>(() => middleware.InvokeAsync(contexto));
        Assert.Single(auditoria.Inicios); Assert.Equal(500, Assert.Single(auditoria.Cierres.Values));
    }

    [Fact]
    public async Task SinBitacoraNoEjecutaLaMutacion()
    {
        var contexto = Contexto(new AuditoriaCaida(), "DELETE"); var ejecutada = false;
        var middleware = new AuditoriaOperacionesMiddleware(_ => { ejecutada = true; return Task.CompletedTask; },
            NullLogger<AuditoriaOperacionesMiddleware>.Instance);
        await middleware.InvokeAsync(contexto);
        Assert.False(ejecutada); Assert.Equal(503, contexto.Response.StatusCode);
    }

    [Fact]
    public async Task DesconexionDelClienteNoInterrumpeLaAuditoriaYNoEjecutaUnaMutacionCancelada()
    {
        var auditoria = new AuditoriaHttpMemoria(); var contexto = Contexto(auditoria, "DELETE");
        using var cancelado = new CancellationTokenSource(); cancelado.Cancel(); contexto.RequestAborted = cancelado.Token;
        var ejecutada = false;
        var middleware = new AuditoriaOperacionesMiddleware(_ => { ejecutada = true; return Task.CompletedTask; },
            NullLogger<AuditoriaOperacionesMiddleware>.Instance);
        await Assert.ThrowsAsync<OperationCanceledException>(() => middleware.InvokeAsync(contexto));
        Assert.False(ejecutada); Assert.Single(auditoria.Inicios);
        Assert.Equal(499, Assert.Single(auditoria.Cierres.Values));
    }

    [Fact]
    public async Task SaludYAnonimoNoRequierenBaseNiAlmacenanIdentidadInventada()
    {
        var contexto = new DefaultHttpContext();
        var ejecutada = false;
        var middleware = new AuditoriaOperacionesMiddleware(_ => { ejecutada = true; return Task.CompletedTask; },
            NullLogger<AuditoriaOperacionesMiddleware>.Instance);
        await middleware.InvokeAsync(contexto); Assert.True(ejecutada);
    }

    private static DefaultHttpContext Contexto(IAuditoriaOperaciones auditoria, string metodo)
    {
        var contexto = new DefaultHttpContext { RequestServices = new ServiceCollection()
            .AddSingleton(auditoria).BuildServiceProvider() };
        contexto.Response.Body = new MemoryStream(); contexto.Request.Method = metodo;
        contexto.Request.QueryString = new("?correo=secreto@example.invalid");
        contexto.Request.Headers.Authorization = "Bearer secreto";
        contexto.Request.RouteValues["id"] = Guid.NewGuid().ToString();
        contexto.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("/clientes/{id:guid}"), 0,
            EndpointMetadataCollection.Empty, "Prueba"));
        contexto.User = new(new ClaimsIdentity([new("iss", "https://identidad"), new("sub", "usuario-prueba"),
            new("preferred_username", "recepcionista")], "Prueba"));
        return contexto;
    }
    private sealed class AuditoriaCaida : IAuditoriaOperaciones
    {
        public Task IniciarAsync(RegistroOperacionHttp registro, CancellationToken ct) => throw new IOException();
        public Task CompletarAsync(Guid id, int estadoHttp, DateTimeOffset fin, CancellationToken ct) => throw new IOException();
    }
}
