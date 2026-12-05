using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;
using AutoTallerPro.ClientesVehiculos.Application.Puertos;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Domain;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;
using Api = AutoTallerPro.ClientesVehiculos.Api.ApiAssembly;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ReferenciasOrdenTests
{
    [Theory]
    [InlineData("valida", null)]
    [InlineData("cliente_ausente", "cliente.ausente")]
    [InlineData("vehiculo_ausente", "vehiculo.ausente")]
    [InlineData("otro_cliente", "referencia.propietario")]
    [InlineData("cliente_inactivo", "referencia.inactiva")]
    [InlineData("vehiculo_inactivo", "referencia.inactiva")]
    [InlineData("id_invalido", "referencia.id")]
    public async Task ValidaExistenciaRelacionYEstadoSinEscrituras(string caso, string? codigo)
    {
        var clientes = new ClienteMemoria(); var vehiculos = new VehiculoMemoria();
        var cliente = Cliente.Crear(Guid.NewGuid(), "1234567", "Ana", "71234567", null, caso != "cliente_inactivo").Valor;
        var vehiculo = Vehiculo.Crear(Guid.NewGuid(), caso == "otro_cliente" ? Guid.NewGuid() : cliente.Id,
            "1234ABC", "Toyota", "Corolla", 2022, null, caso != "vehiculo_inactivo").Valor;
        if (caso != "cliente_ausente") clientes.Datos.Add(cliente.Id, cliente);
        if (caso != "vehiculo_ausente") vehiculos.Datos.Add(vehiculo.Id, vehiculo);
        var resultado = await new ValidacionReferenciaServicio(clientes, vehiculos)
            .ValidarAsync(caso == "id_invalido" ? Guid.Empty : cliente.Id, vehiculo.Id, default);
        Assert.Equal(codigo, resultado.Error?.Codigo);
        if (codigo is null) Assert.Equal((cliente.Id, vehiculo.Id, "1234ABC"), (resultado.Valor.ClienteId, resultado.Valor.VehiculoId, resultado.Valor.Placa));
        Assert.Equal(0, clientes.Escrituras + vehiculos.Escrituras);
    }

    [Fact]
    public async Task EndpointProtegidoDevuelveReferenciaYCorrelacion()
    {
        var clientes = new ClienteMemoria(); var vehiculos = new VehiculoMemoria();
        var cliente = Cliente.Crear(Guid.NewGuid(), "1234567", "Ana", "71234567", null, true).Valor;
        var vehiculo = Vehiculo.Crear(Guid.NewGuid(), cliente.Id, "1234ABC", "Toyota", "Corolla", 2022, null, true).Valor;
        clientes.Datos.Add(cliente.Id, cliente); vehiculos.Datos.Add(vehiculo.Id, vehiculo);
        using var fabrica = Fabrica(clientes, vehiculos); using var http = fabrica.CreateClient();
        var ruta = $"/referencias/validar?clienteId={cliente.Id}&vehiculoId={vehiculo.Id}";
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync(ruta)).StatusCode);
        http.DefaultRequestHeaders.Authorization = new("Bearer", TokensPrueba.Crear("Cliente"));
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync(ruta)).StatusCode);
        http.DefaultRequestHeaders.Authorization = new("Bearer", TokensPrueba.Crear());
        var correlacion = Guid.NewGuid(); http.DefaultRequestHeaders.Add("X-Correlation-Id", correlacion.ToString());
        var respuesta = await http.GetAsync(ruta); Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(correlacion.ToString(), respuesta.Headers.GetValues("X-Correlation-Id").Single());
        Assert.Equal(vehiculo.Id, (await respuesta.Content.ReadFromJsonAsync<ReferenciaClienteVehiculo>())!.VehiculoId);
        http.DefaultRequestHeaders.Remove("X-Correlation-Id"); http.DefaultRequestHeaders.Add("X-Correlation-Id", "invalida");
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync(ruta)).StatusCode);
    }
    [Fact]
    public async Task CaidaDelRepositorioDevuelve503SinDetallesInternos()
    {
        using var fabrica = Fabrica(new ClientesCaidos(), new VehiculoMemoria()); using var http = fabrica.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", TokensPrueba.Crear());
        var respuesta = await http.GetAsync($"/referencias/validar?clienteId={Guid.NewGuid()}&vehiculoId={Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        Assert.DoesNotContain("detalle-interno", await respuesta.Content.ReadAsStringAsync());
    }
    private static FabricaPrueba<Api> Fabrica(IClienteRepositorio clientes, IVehiculoRepositorio vehiculos)
        => new(servicios =>
        {
            servicios.RemoveAll<IClienteRepositorio>(); servicios.AddSingleton(clientes);
            servicios.RemoveAll<IVehiculoRepositorio>(); servicios.AddSingleton(vehiculos);
        });
    private sealed class ClientesCaidos : IClienteRepositorio
    {
        public Task<Cliente?> ObtenerAsync(Guid id, CancellationToken ct) => throw new TimeoutException("detalle-interno");
        public Task<IReadOnlyList<Cliente>> ListarAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExisteIdentificadorAsync(string id, Guid excepto, CancellationToken ct) => throw new NotSupportedException();
        public Task<Resultado<Cliente>> GuardarAsync(Cliente entidad, bool nuevo, CancellationToken ct) => throw new NotSupportedException();
        public Task<Resultado<bool>> EliminarAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
    }
}
