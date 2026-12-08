using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using AutoTallerPro.Frontend.GrupoUno;
using D = AutoTallerPro.ClientesVehiculos.Domain;
using A = AutoTallerPro.ClientesVehiculos.Application;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed class InterfazClientesVehiculosTests
{
    private static ClienteInput ClienteValido() => new() { Ci = "1234567", ComplementoCi = "1A", Nombres = "María José", PrimerApellido = "Pérez", SegundoApellido = "Muñoz", Telefono = "71234567" };
    private static List<ValidationResult> Validar(object datos)
    {
        var errores = new List<ValidationResult>();
        Validator.TryValidateObject(datos, new ValidationContext(datos), errores, true);
        return errores;
    }
    [Fact] public void ClienteComponeElContratoSinPerderLosNombres()
    {
        var input = ClienteValido();
        Assert.Empty(Validar(input));
        var datos = JsonSerializer.Deserialize<A.DatosCliente>(JsonSerializer.Serialize(input))!;
        Assert.Equal("1234567-1A", datos.Documento);
        var resultado = D.Cliente.Crear(Guid.NewGuid(), datos.Documento, datos.Nombre, datos.Telefono, datos.Correo, true,
            nombres: datos.Nombres, primerApellido: datos.PrimerApellido, segundoApellido: datos.SegundoApellido);
        Assert.True(resultado.EsExitoso);
        Assert.Equal("María José Pérez Muñoz", resultado.Valor.Nombre);
        Assert.Equal("Muñoz", resultado.Valor.SegundoApellido);
    }
    [Theory]
    [InlineData("Ci", "1234")][InlineData("Ci", "123456789")][InlineData("Ci", "123 456")][InlineData("Ci", "1234567-1A")]
    [InlineData("ComplementoCi", "AB")][InlineData("ComplementoCi", "1AA")]
    [InlineData("Nombres", "Ana3")][InlineData("PrimerApellido", "")][InlineData("SegundoApellido", "Pérez!")]
    [InlineData("Telefono", "81234567")][InlineData("Telefono", "7123456")]
    public void ClienteRechazaLosFormatosDelFormulario(string campo, string valor)
    {
        var input = ClienteValido();
        typeof(ClienteInput).GetProperty(campo)!.SetValue(input, valor);
        Assert.NotEmpty(Validar(input));
    }
    [Fact] public void ComplementoEsOpcionalYNombresAdmitenTildes()
    {
        var input = ClienteValido(); input.ComplementoCi = "";
        Assert.Empty(Validar(input)); Assert.Equal("1234567", input.Documento);
        input.Nombres = new string('a', 101); Assert.NotEmpty(Validar(input));
    }
    [Theory]
    [InlineData("Ana9", "Pérez", "López")][InlineData("Ana", "", "López")][InlineData("Ana", "Pérez", "L0pez")]
    public void ApiTambienRechazaNombresInvalidos(string nombres, string primero, string segundo)
    {
        Assert.False(D.Cliente.Crear(Guid.NewGuid(), "1234567", "Ignorado", "71234567", null, true,
            nombres: nombres, primerApellido: primero, segundoApellido: segundo).EsExitoso);
    }
    [Fact] public void SegundoApellidoEsOpcional()
    {
        var cliente = D.Cliente.Crear(Guid.NewGuid(), "1234567", "Ignorado", "71234567", null, true,
            nombres: "Ana", primerApellido: "Pérez", segundoApellido: "");
        Assert.True(cliente.EsExitoso);
        Assert.Equal("Ana Pérez", cliente.Valor!.Nombre);
        Assert.Null(cliente.Valor.SegundoApellido);
        var input = ClienteValido(); input.SegundoApellido = null;
        Assert.Empty(Validar(input));
    }
    [Fact] public void ComplementoDeMecanicoEsOpcional()
    {
        var input = new AutoTallerPro.Frontend.GrupoUno.MecanicoInput
        {
            Ci = "1234567", ComplementoCi = "", Nombres = "Luis", PrimerApellido = "Rojas", Genero = "Masculino",
            Celular = "71234567", Especialidad = "Motores"
        };
        Assert.Empty(Validar(input));
        Assert.Equal("1234567", input.Documento);
        // ASP.NET marca como obligatorio todo string no anulable; el complemento debe declararse string?.
        var propiedad = typeof(AutoTallerPro.Frontend.GrupoUno.MecanicoInput).GetProperty(nameof(input.ComplementoCi))!;
        Assert.Equal(System.Reflection.NullabilityState.Nullable, new System.Reflection.NullabilityInfoContext().Create(propiedad).WriteState);
    }
    [Fact] public void LecturaHistoricaNoInventaApellidosNiKilometraje()
    {
        var cliente = D.Cliente.Restaurar(Guid.NewGuid(), "1234567", "Nombre completo anterior", "71234567", null, true, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        Assert.Null(cliente.Nombres); Assert.Equal("Nombre completo anterior", cliente.Nombre);
        var vehiculo = D.Vehiculo.Restaurar(Guid.NewGuid(), cliente.Id, "123ABC", false, "Otra", "Modelo anterior", 2000, "Azul", true, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        Assert.Null(vehiculo.Kilometraje); Assert.Equal(2000, vehiculo.Anio);
    }
    [Fact] public void CatalogosFrontendYDominioCoinciden()
    {
        Assert.Equal(JsonSerializer.Serialize(D.CatalogoVehiculos.CatalogoOrdenado), JsonSerializer.Serialize(CatalogoVehiculos.CatalogoOrdenado));
    }
    [Theory]
    [InlineData("Toyota", "Corolla", 0, true)][InlineData("Toyota", "Yaris", 45000, true)]
    [InlineData("Toyota", "Versa", 0, false)][InlineData("Inventada", "Corolla", 0, false)]
    [InlineData("Toyota", "Corolla", -1, false)]
    public void MarcaModeloYKilometrajeSeValidanEnAmbosLados(string marca, string modelo, int km, bool valido)
    {
        var input = new VehiculoInput { ClienteId = Guid.NewGuid().ToString(), Placa = "123ABC", Marca = marca, Modelo = modelo, Kilometraje = km };
        Assert.Equal(valido, Validar(input).Count == 0);
        Assert.Equal(valido, D.Vehiculo.Crear(Guid.NewGuid(), Guid.Parse(input.ClienteId), input.Placa, marca, modelo, null, null, true, kilometraje: km).EsExitoso);
    }
    [Fact] public void ObservacionesYLlaveForaneaNoSePuedenEvitar()
    {
        var input = new VehiculoInput { ClienteId = Guid.Empty.ToString(), Placa = "123ABC", Marca = "Toyota", Modelo = "Corolla", Observaciones = new string('a', 251) };
        Assert.NotEmpty(Validar(input));
        Assert.False(D.Vehiculo.Crear(Guid.NewGuid(), Guid.NewGuid(), "123ABC", "Toyota", "Versa", null, null, true).EsExitoso);
        Assert.False(D.Vehiculo.Crear(Guid.NewGuid(), Guid.NewGuid(), "123ABC", "Toyota", "Corolla", null, null, true, observaciones: input.Observaciones).EsExitoso);
    }
    [Fact] public void BorradorSeAislaPorEmisorYSujetoYDevuelveCopias()
    {
        using var memoria = new MemoryCache(new MemoryCacheOptions());
        var borradores = new BorradoresVehiculo(memoria);
        ClaimsPrincipal Actor(string emisor, string sujeto) => new(new ClaimsIdentity([new("iss", emisor), new("sub", sujeto)], "prueba"));
        var usuario = Actor("emisor", "ana");
        var input = new VehiculoInput { Placa = "123ABC", Marca = "Toyota", Modelo = "Yaris", Kilometraje = 45000, Observaciones = "Conservar" };
        var id = borradores.Guardar(usuario, input)!.Value;
        input.Placa = "Cambio";
        Assert.Equal("123ABC", borradores.Obtener(usuario, id)!.Datos.Placa);
        Assert.Null(borradores.Obtener(Actor("otro", "ana"), id));
        Assert.Null(borradores.Obtener(Actor("emisor", "otro"), id));
        Assert.True(borradores.AsignarCliente(usuario, id, Guid.NewGuid().ToString()));
        Assert.Equal(45000, borradores.Obtener(usuario, id)!.Datos.Kilometraje);
    }
}

public sealed partial class GatewayRazorTests
{
    [Fact] public Task CrearClienteDesdeVehiculoConservaDatosYRegistraCamposSeparados() => ConCatalogosAsync(async (proxy, frontend) =>
    {
        using var navegador = frontend.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        var html = await navegador.GetStringAsync("/Vehiculos/Crear");
        Assert.Contains("data-marca-input", html);
        Assert.Contains("Kilometraje", html);
        var datosVehiculo = new Dictionary<string, string> { ["Input.Placa"] = "7654XYZ", ["Input.Marca"] = "Toyota", ["Input.Modelo"] = "Corolla", ["Input.Kilometraje"] = "45000", ["Input.Observaciones"] = "Golpe lateral", ["Input.Activo"] = "true" };
        using var salida = await EnviarOrdenAsync(navegador, "/Vehiculos/Crear?handler=RegistrarCliente", html, datosVehiculo);
        Assert.Equal(HttpStatusCode.Redirect, salida.StatusCode);
        var clienteUrl = salida.Headers.Location!.ToString();
        var formularioCliente = await navegador.GetStringAsync(clienteUrl);
        Assert.Contains("Input.SegundoApellido", formularioCliente);
        var borradorId = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(navegador.BaseAddress!, clienteUrl).Query)["borradorVehiculoId"].ToString();
        using var ajeno = frontend.CreateClient(); ajeno.DefaultRequestHeaders.Add("X-Prueba-Sujeto", "ajeno");
        Assert.Equal(HttpStatusCode.NotFound, (await ajeno.GetAsync("/Vehiculos/Crear?handler=Retomar&borradorId=" + borradorId)).StatusCode);
        var datosCliente = new Dictionary<string, string> { ["BorradorVehiculoId"] = borradorId, ["Input.Ci"] = "8765432", ["Input.ComplementoCi"] = "1A", ["Input.Nombres"] = "María José", ["Input.PrimerApellido"] = "Pérez", ["Input.SegundoApellido"] = "Muñoz", ["Input.Telefono"] = "71234567", ["Input.Activo"] = "true" };
        datosCliente["Input.Nombres"] = "María9";
        using var invalido = await EnviarOrdenAsync(navegador, clienteUrl, formularioCliente, datosCliente);
        Assert.Equal(HttpStatusCode.OK, invalido.StatusCode);
        Assert.Contains("solo pueden contener letras", WebUtility.HtmlDecode(await invalido.Content.ReadAsStringAsync()));
        datosCliente["Input.Nombres"] = "María José";
        using var creado = await EnviarOrdenAsync(navegador, clienteUrl, formularioCliente, datosCliente);
        Assert.Equal(HttpStatusCode.Redirect, creado.StatusCode);
        var retorno = creado.Headers.Location!;
        var reanudado = WebUtility.HtmlDecode(await navegador.GetStringAsync(retorno));
        Assert.Contains("7654XYZ", reanudado); Assert.Contains("45000", reanudado); Assert.Contains("Golpe lateral", reanudado);
        var clientes = (await proxy.GetFromJsonAsync<JsonElement[]>("api/clientes-vehiculos/clientes?buscar=8765432"))!;
        var cliente = Assert.Single(clientes);
        Assert.Equal("Muñoz", cliente.GetProperty("segundoApellido").GetString());
        datosVehiculo["Input.ClienteId"] = cliente.GetProperty("id").GetString()!;
        using var guardado = await EnviarOrdenAsync(navegador, "/Vehiculos/Crear", reanudado, datosVehiculo);
        Assert.Equal(HttpStatusCode.Redirect, guardado.StatusCode);
        var vehiculo = Assert.Single((await proxy.GetFromJsonAsync<JsonElement[]>("api/clientes-vehiculos/vehiculos?buscar=7654XYZ"))!);
        Assert.Equal(45000, vehiculo.GetProperty("kilometraje").GetInt32()); Assert.Equal(JsonValueKind.Null, vehiculo.GetProperty("anio").ValueKind);
        var sugerencias = (await navegador.GetFromJsonAsync<JsonElement[]>("/Clientes/Index?handler=Sugerencias&termino=8765"))!;
        Assert.Single(sugerencias);
        var seleccion = await navegador.GetStringAsync("/Clientes/Index?ClienteSeleccionadoId=" + cliente.GetProperty("id").GetString());
        Assert.Contains("Mar&#xED;a", seleccion);
        if (Environment.GetEnvironmentVariable("P1_UI_PLAYWRIGHT") is { } modulo)
        {
            using var visual = frontend.WithWebHostBuilder(_ => { }); visual.UseKestrel(0);
            using var servidor = visual.CreateClient();
            var inicio = new System.Diagnostics.ProcessStartInfo("node") { WorkingDirectory = Raiz(), UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            inicio.ArgumentList.Add("tests/AutoTallerPro.GrupoUno.Tests/clientes-vehiculos-ui.cjs"); inicio.ArgumentList.Add(servidor.BaseAddress!.AbsoluteUri); inicio.ArgumentList.Add(modulo);
            using var proceso = System.Diagnostics.Process.Start(inicio)!;
            var salidaUi = proceso.StandardOutput.ReadToEndAsync(); var errores = proceso.StandardError.ReadToEndAsync();
            await proceso.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(90));
            Assert.True(proceso.ExitCode == 0, await salidaUi + await errores);
        }
    });
}
