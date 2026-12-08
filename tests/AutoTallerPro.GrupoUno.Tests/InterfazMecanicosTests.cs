using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AutoTallerPro.Frontend.GrupoUno;
using AutoTallerPro.Mecanicos.Application;
using AutoTallerPro.Mecanicos.Application.CasosDeUso;
using AutoTallerPro.Mecanicos.Domain;
namespace AutoTallerPro.GrupoUno.Tests;

public sealed class InterfazMecanicosTests
{
    private static MecanicoInput Valido() => new() { Ci = "1234567", ComplementoCi = "1a", Nombres = "  MARÍA   JOSÉ ", PrimerApellido = "PÉREZ", SegundoApellido = "Muñoz", Genero = "Femenino", Celular = "71234567", Especialidad = "Motores" };
    private static List<ValidationResult> Validar(MecanicoInput input)
    { var errores = new List<ValidationResult>(); Validator.TryValidateObject(input, new(input), errores, true); return errores; }
    [Theory]
    [InlineData("Ci", "1234")][InlineData("Ci", "123456789")][InlineData("Ci", "123 4567")][InlineData("Ci", "12345A")]
    [InlineData("ComplementoCi", "A1")][InlineData("ComplementoCi", "1 ")][InlineData("ComplementoCi", "12A")]
    [InlineData("Nombres", "Ana3")][InlineData("PrimerApellido", "")][InlineData("SegundoApellido", "Pérez2")]
    [InlineData("Genero", "Otro")][InlineData("Genero", "")][InlineData("Especialidad", "Otra")]
    [InlineData("Celular", "81234567")][InlineData("Celular", "7123456")][InlineData("Celular", "71 23456")]
    public void FormularioRechazaDatosInvalidos(string campo, string valor)
    {
        var input = Valido(); typeof(MecanicoInput).GetProperty(campo)!.SetValue(input, valor); Assert.NotEmpty(Validar(input));
    }
    [Fact] public void ComplementoYSegundoApellidoSonOpcionalesYNombresTienenHastaCienCaracteres()
    {
        var input = Valido(); input.ComplementoCi = ""; input.SegundoApellido = "";
        Assert.Empty(Validar(input)); Assert.Equal("1234567", input.Documento); Assert.Equal("Pérez", input.Apellidos);
        input.Nombres = new string('a', 100); Assert.Empty(Validar(input));
        input.Nombres += "a"; Assert.NotEmpty(Validar(input));
    }
    [Fact] public async Task ApiConservaCamposSeparadosNormalizaYRechazaDuplicados()
    {
        var memoria = new MecanicoMemoria(); var servicio = new MecanicoServicio(memoria);
        var datos = new DatosMecanico("  MARÍA   JOSÉ ", "Ignorado", "1234567-1a", "71234567", null, "Motores", PrimerApellido: "PÉREZ", SegundoApellido: "MUÑOZ", Genero: "Femenino");
        var creado = (await servicio.GuardarAsync(null, datos, default)).Valor;
        Assert.Equal(("María José", "Pérez", "Muñoz", "Pérez Muñoz", "Femenino", "1234567-1A"),
            (creado.Nombres, creado.PrimerApellido, creado.SegundoApellido, creado.Apellidos, creado.Genero, creado.Documento));
        Assert.False((await servicio.GuardarAsync(null, datos, default)).EsExitoso);
        Assert.False((await servicio.GuardarAsync(null, datos with { Documento = "1234568", PrimerApellido = "" }, default)).EsExitoso);
        Assert.False((await servicio.GuardarAsync(null, datos with { Documento = "1234568", SegundoApellido = "Pérez2" }, default)).EsExitoso);
        Assert.False((await servicio.GuardarAsync(null, datos with { Documento = "1234568", Genero = "Otro" }, default)).EsExitoso);
        Assert.False((await servicio.GuardarAsync(null, datos with { Documento = "123 4568" }, default)).EsExitoso);
        Assert.Single(memoria.Datos);
        Assert.Single((await servicio.ListarAsync("71234567", null, false, default)).Valor);
    }
    [Fact] public void RegistrosAnterioresSeLeenSinInventarGeneroNiSepararApellidos()
    {
        var antiguo = Mecanico.Restaurar("0123456789abcdef01234567", "Ana", "De La Cruz Pérez", "1234567", "71234567", "ana@example.com", "Diagnóstico", false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        Assert.Null(antiguo.PrimerApellido); Assert.Null(antiguo.SegundoApellido); Assert.Null(antiguo.Genero);
        var input = JsonSerializer.Deserialize<MecanicoInput>(JsonSerializer.Serialize(antiguo))!;
        Assert.Equal("De La Cruz Pérez", input.Apellidos); Assert.Equal("1234567", input.Ci); Assert.False(input.Activo);
    }
}

public sealed partial class GatewayRazorTests
{
    [Fact] public Task MecanicosEdicionConservaCorreoEstadoEIdentidadYRestringeElModal() => ConCatalogosAsync(async (proxy, frontend) =>
    {
        using var alta = await proxy.PostAsJsonAsync("api/mecanicos/mecanicos", new DatosMecanico("Ana", "De La Cruz Pérez", "5432167", "71234567", "ana@example.com", "Diagnóstico", false));
        alta.EnsureSuccessStatusCode();
        var anterior = await alta.Content.ReadFromJsonAsync<JsonElement>(); var id = anterior.GetProperty("id").GetString()!;
        using var navegador = frontend.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        var html = await navegador.GetStringAsync("/Mecanicos");
        var campos = new Dictionary<string, string> { ["MecanicoId"] = id, ["MecanicoInput.Ci"] = "5432167", ["MecanicoInput.Nombres"] = "Ana", ["MecanicoInput.PrimerApellido"] = "De La Cruz", ["MecanicoInput.SegundoApellido"] = "Pérez", ["MecanicoInput.Genero"] = "Femenino", ["MecanicoInput.Celular"] = "71234567", ["MecanicoInput.Especialidad"] = "Diagnóstico", ["MecanicoInput.Activo"] = "true", ["MecanicoInput.Correo"] = "otro@example.com" };
        using var cambio = await EnviarOrdenAsync(navegador, "/Mecanicos/Index?handler=Actualizar", html, campos);
        Assert.Equal(HttpStatusCode.Redirect, cambio.StatusCode);
        var despues = await proxy.GetFromJsonAsync<JsonElement>("api/mecanicos/mecanicos/" + id);
        Assert.Equal("ana@example.com", despues.GetProperty("correo").GetString()); Assert.False(despues.GetProperty("activo").GetBoolean());
        Assert.Equal(anterior.GetProperty("fechaRegistro").GetString(), despues.GetProperty("fechaRegistro").GetString());
        Assert.Equal(anterior.GetProperty("actorRegistro").ToString(), despues.GetProperty("actorRegistro").ToString());
        using var recepcion = frontend.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        recepcion.DefaultRequestHeaders.Add("X-Prueba-Rol", "Recepcionista"); var consulta = await recepcion.GetStringAsync("/Mecanicos");
        Assert.DoesNotContain("id=\"abrir-crear-mecanico\"", consulta);
        using var prohibido = await EnviarOrdenAsync(recepcion, "/Mecanicos/Index?handler=Crear", consulta, campos);
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);
    });

    [Fact] public Task MecanicosFormularioAnteriorValidaGuardaEditaYBusca() => ConCatalogosAsync(async (proxy, frontend) =>
    {
        using var navegador = frontend.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        var url = "/Mecanicos/Index?handler=Crear";
        var html = await navegador.GetStringAsync("/Mecanicos");
        Assert.Contains("mecanico-form-dialog", html); Assert.Contains("Primer Apellido", html); Assert.Contains("Sin Especialidad", html);
        var campos = new Dictionary<string, string> { ["MecanicoInput.Ci"] = "7654321", ["MecanicoInput.ComplementoCi"] = "1a", ["MecanicoInput.Nombres"] = "MARÍA JOSÉ", ["MecanicoInput.PrimerApellido"] = "PÉREZ", ["MecanicoInput.SegundoApellido"] = "", ["MecanicoInput.Genero"] = "Femenino", ["MecanicoInput.Celular"] = "71234567", ["MecanicoInput.Especialidad"] = "Motores" };
        campos["MecanicoInput.Celular"] = "81234567";
        using var invalido = await EnviarOrdenAsync(navegador, url, html, campos);
        Assert.Equal(HttpStatusCode.OK, invalido.StatusCode); Assert.Contains("comenzar en 5", WebUtility.HtmlDecode(await invalido.Content.ReadAsStringAsync()));
        Assert.Empty((await proxy.GetFromJsonAsync<JsonElement[]>("api/mecanicos/mecanicos"))!);
        campos["MecanicoInput.Celular"] = "71234567";
        using var creado = await EnviarOrdenAsync(navegador, url, html, campos); Assert.Equal(HttpStatusCode.Redirect, creado.StatusCode);
        var mecanico = Assert.Single((await proxy.GetFromJsonAsync<JsonElement[]>("api/mecanicos/mecanicos"))!);
        Assert.Equal("Pérez", mecanico.GetProperty("primerApellido").GetString()); Assert.Equal("Femenino", mecanico.GetProperty("genero").GetString());
        using var repetido = await EnviarOrdenAsync(navegador, url, html, campos); Assert.Contains("Ya existe", await repetido.Content.ReadAsStringAsync());
        campos["MecanicoId"] = mecanico.GetProperty("id").GetString()!; campos["MecanicoInput.SegundoApellido"] = "Muñoz";
        using var editado = await EnviarOrdenAsync(navegador, "/Mecanicos/Index?handler=Actualizar", html, campos); Assert.Equal(HttpStatusCode.Redirect, editado.StatusCode);
        Assert.Single((await navegador.GetFromJsonAsync<JsonElement[]>("/Mecanicos/Index?handler=Sugerencias&termino=7654"))!);
        var seleccionado = await navegador.GetStringAsync("/Mecanicos?MecanicoSeleccionadoId=" + campos["MecanicoId"]);
        Assert.Contains("Mu&#xF1;oz", seleccionado);
        if (Environment.GetEnvironmentVariable("MECANICOS_UI_PLAYWRIGHT") is { } modulo)
        {
            using var visual = frontend.WithWebHostBuilder(_ => { }); visual.UseKestrel(0); using var servidor = visual.CreateClient();
            var inicio = new System.Diagnostics.ProcessStartInfo("node") { WorkingDirectory = Raiz(), UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            inicio.ArgumentList.Add("tests/AutoTallerPro.GrupoUno.Tests/mecanicos-ui.cjs"); inicio.ArgumentList.Add(servidor.BaseAddress!.AbsoluteUri); inicio.ArgumentList.Add(modulo);
            using var proceso = System.Diagnostics.Process.Start(inicio)!; var salida = proceso.StandardOutput.ReadToEndAsync(); var errores = proceso.StandardError.ReadToEndAsync();
            await proceso.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(90)); Assert.True(proceso.ExitCode == 0, await salida + await errores);
        }
    });
}
