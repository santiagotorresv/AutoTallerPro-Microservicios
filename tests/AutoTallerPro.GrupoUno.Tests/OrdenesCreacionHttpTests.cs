using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using Clientes = AutoTallerPro.ClientesVehiculos.Application;
using CatalogoApp = AutoTallerPro.Servicios.Application;
using PersonalApp = AutoTallerPro.Mecanicos.Application;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed partial class GatewayRazorTests
{
    [Fact]
    public Task AltaOrden_UsaCatalogosConservaBorradorYNoConfirmaUnaOrden() => ConCatalogosAsync(async (proxy, frontend) =>
    {
        var propietario = await CrearCatalogoAsync(proxy, "/api/clientes-vehiculos/clientes",
            new Clientes.DatosCliente("7400001", "Propietaria P5", "71111111", null));
        var vehiculo = await CrearCatalogoAsync(proxy, "/api/clientes-vehiculos/vehiculos",
            new Clientes.DatosVehiculo(propietario, "5432VBN", "Toyota", "Yaris", 2022, null));
        var categoria = await CrearCatalogoAsync(proxy, "/api/servicios/categorias",
            new CatalogoApp.DatosCategoriaServicio("Mantenimiento P5", null));
        var servicio = await CrearCatalogoAsync(proxy, "/api/servicios/servicios",
            new CatalogoApp.DatosServicio(categoria, "Afinado P5", null, 125.50m, 55));
        var pendiente = await CrearCatalogoAsync(proxy, "/api/servicios/servicios",
            new CatalogoApp.DatosServicio(categoria, "Balanceo P5", null, 50, 20));
        await CrearCatalogoAsync(proxy, "/api/servicios/servicios",
            new CatalogoApp.DatosServicio(categoria, "Afinado inactivo P5", null, 12, null, false));
        using var respuestaMecanico = await proxy.PostAsJsonAsync("/api/mecanicos/mecanicos",
            new PersonalApp.DatosMecanico("Ana", "López", "7400002", "71111122", null, "Electricidad"));
        Assert.Equal(HttpStatusCode.Created, respuestaMecanico.StatusCode);
        var mecanico = (await respuestaMecanico.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;

        frontend.ClientOptions.AllowAutoRedirect = false;
        using var navegador = frontend.CreateClient();
        var pagina = "/Ordenes/Crear";
        var html = await navegador.GetStringAsync(pagina);
        Assert.Contains("Nueva orden de trabajo", html);

        var sugerenciasVehiculo = await navegador.GetFromJsonAsync<JsonElement[]>(pagina + "?handler=SugerenciasVehiculos&termino=5432");
        Assert.Equal(vehiculo, Assert.Single(sugerenciasVehiculo!).GetProperty("id").GetGuid());
        var seleccion = await navegador.GetFromJsonAsync<JsonElement>(pagina + $"?handler=VehiculoSeleccionado&id={vehiculo}");
        Assert.Equal(propietario, seleccion.GetProperty("clienteId").GetGuid());
        Assert.Contains("Propietaria P5", seleccion.GetProperty("detalle").GetString());

        var sugerenciasServicio = await navegador.GetFromJsonAsync<JsonElement[]>(pagina + "?handler=SugerenciasServicios&termino=Afinado");
        var opcion = Assert.Single(sugerenciasServicio!);
        Assert.Equal(servicio, opcion.GetProperty("id").GetGuid());
        Assert.Equal(125.50m, opcion.GetProperty("precioUnitario").GetDecimal());
        Assert.Equal("Mantenimiento P5", opcion.GetProperty("categoria").GetString());

        var sugerenciasMecanico = await navegador.GetFromJsonAsync<JsonElement[]>(pagina + "?handler=SugerenciasMecanicos&termino=Ana");
        Assert.Equal(mecanico, Assert.Single(sugerenciasMecanico!).GetProperty("id").GetString());

        var datos = new Dictionary<string, string>
        {
            ["Formulario.VehiculoId"] = vehiculo.ToString(),
            ["Formulario.MecanicoId"] = mecanico,
            ["Formulario.ServicioPendienteId"] = pendiente.ToString(),
            ["Formulario.Lineas.Index"] = servicio.ToString(),
            [$"Formulario.Lineas[{servicio}].ServicioId"] = servicio.ToString(),
            [$"Formulario.Lineas[{servicio}].Cantidad"] = "3"
        };

        using var sinAntiforgery = await navegador.PostAsync(pagina + "?handler=NuevoVehiculo", new FormUrlEncodedContent(datos));
        Assert.Equal(HttpStatusCode.BadRequest, sinAntiforgery.StatusCode);

        using var alta = await EnviarOrdenAsync(navegador, pagina + "?handler=NuevoVehiculo", html, datos);
        var cuerpoAlta = await alta.Content.ReadAsStringAsync();
        var validaciones = Regex.Matches(cuerpoAlta, "(?:field-validation-error[^>]*>|<li>)([^<]+)")
            .Select(x => WebUtility.HtmlDecode(x.Groups[1].Value.Trim())).Where(x => x.Length > 0);
        Assert.True(alta.StatusCode == HttpStatusCode.Redirect, $"{alta.StatusCode}: {string.Join(" / ", validaciones)}");
        var destino = new Uri(navegador.BaseAddress!, alta.Headers.Location!);
        Assert.Equal("/Ordenes/Vehiculo", destino.AbsolutePath);
        var borradorId = QueryHelpers.ParseQuery(destino.Query)["borradorId"].ToString();
        var regreso = pagina + "?borradorId=" + borradorId;

        var formVehiculo = await navegador.GetStringAsync(destino);
        Assert.Contains(regreso, formVehiculo, StringComparison.OrdinalIgnoreCase);
        var cancelado = await navegador.GetStringAsync(regreso);
        Assert.Contains($"data-servicio-id=\"{servicio}\"", cancelado);
        Assert.Contains("376,50", cancelado);
        Assert.Contains($"data-id-seleccionado=\"{mecanico}\"", cancelado);
        Assert.Contains($"data-id-seleccionado=\"{pendiente}\"", cancelado);

        using var ajeno = frontend.CreateClient();
        ajeno.DefaultRequestHeaders.Add("X-Prueba-Sujeto", "otro-usuario");
        Assert.Equal(HttpStatusCode.NotFound, (await ajeno.GetAsync(regreso)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ajeno.GetAsync(destino)).StatusCode);
        ajeno.DefaultRequestHeaders.Remove("X-Prueba-Sujeto");
        ajeno.DefaultRequestHeaders.Add("X-Prueba-Emisor", "https://otro.example");
        Assert.Equal(HttpStatusCode.NotFound, (await ajeno.GetAsync(regreso)).StatusCode);

        var altaVehiculo = new Dictionary<string, string>
        {
            ["BorradorId"] = borradorId,
            ["Input.ClienteId"] = propietario.ToString(),
            ["Input.Placa"] = "1234TGB",
            ["Input.Modelo"] = "Versa",
            ["Input.Anio"] = "2021",
            ["Input.Activo"] = "true",
            ["returnUrl"] = "https://externo.example"
        };
        using var invalido = await EnviarOrdenAsync(navegador, destino.PathAndQuery, formVehiculo, altaVehiculo);
        Assert.Equal(HttpStatusCode.OK, invalido.StatusCode);
        Assert.Contains("Marca: este campo es obligatorio.", await invalido.Content.ReadAsStringAsync());
        Assert.Contains("376,50", await navegador.GetStringAsync(regreso));

        altaVehiculo["Input.Marca"] = "Nissan";
        using var registrado = await EnviarOrdenAsync(navegador, destino.PathAndQuery, formVehiculo, altaVehiculo);
        Assert.Equal(HttpStatusCode.Redirect, registrado.StatusCode);
        Assert.False(registrado.Headers.Location!.IsAbsoluteUri);
        var restaurado = await navegador.GetStringAsync(registrado.Headers.Location);
        Assert.Contains("1234TGB", restaurado);
        Assert.Contains("376,50", restaurado);
        Assert.Contains($"data-id-seleccionado=\"{mecanico}\"", restaurado);
        Assert.Contains("5432VBN", await navegador.GetStringAsync(regreso));

        using var sinConfirmacion = await EnviarOrdenAsync(navegador, pagina + "?handler=Guardar", html, datos);
        Assert.Contains("Revisa y confirma el borrador antes de continuar.", await sinConfirmacion.Content.ReadAsStringAsync());

        datos["Confirmado"] = "true";
        using var confirmado = await EnviarOrdenAsync(navegador, pagina + "?handler=Guardar", html, datos);
        Assert.Equal(HttpStatusCode.Redirect, confirmado.StatusCode);
        Assert.Contains("El borrador se conservó.", WebUtility.HtmlDecode(await navegador.GetStringAsync(confirmado.Headers.Location!)));

        datos[$"Formulario.Lineas[{servicio}].Cantidad"] = "2.5";
        using var fraccion = await EnviarOrdenAsync(navegador, pagina + "?handler=Guardar", html, datos);
        Assert.Contains("cantidades enteras positivas", await fraccion.Content.ReadAsStringAsync());

        if (Environment.GetEnvironmentVariable("P51_PRUEBA_NAVEGADOR") is { } pruebaUi)
        {
            using var visual = frontend.WithWebHostBuilder(_ => { });
            visual.UseKestrel(0);
            using var servidor = visual.CreateClient();
            await VerificarNavegadorOrdenAsync(pruebaUi, servidor.BaseAddress!);
        }
    });

    private static async Task<Guid> CrearCatalogoAsync(HttpClient proxy, string ruta, object datos)
    {
        using var respuesta = await proxy.PostAsJsonAsync(ruta, datos);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> EnviarOrdenAsync(HttpClient navegador, string ruta, string html,
        Dictionary<string, string> datos)
    {
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        var cuerpo = new Dictionary<string, string>(datos)
        {
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token)
        };
        return navegador.PostAsync(ruta, new FormUrlEncodedContent(cuerpo));
    }

    private static async Task VerificarNavegadorOrdenAsync(string moduloPlaywright, Uri destino)
    {
        var inicio = new ProcessStartInfo("node")
        {
            WorkingDirectory = Raiz(), UseShellExecute = false, RedirectStandardError = true
        };
        inicio.ArgumentList.Add(Path.Combine("tests", "AutoTallerPro.GrupoUno.Tests", "ordenes-creacion-ui.cjs"));
        inicio.ArgumentList.Add(destino.AbsoluteUri);
        inicio.ArgumentList.Add(moduloPlaywright);
        using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No se inició Node.js.");
        var errores = proceso.StandardError.ReadToEndAsync();
        await proceso.WaitForExitAsync();
        Assert.True(proceso.ExitCode == 0, await errores);
    }
}
