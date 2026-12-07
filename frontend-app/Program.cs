using AutoTallerPro.Frontend.ApiUsuarios;
using AutoTallerPro.Frontend.Pages.Ordenes;
using AutoTallerPro.Frontend.Pages.Reportes;
using AutoTallerPro.Frontend.Seguridad;

var builder = WebApplication.CreateBuilder(args);

builder.AddSesionKeycloak();
builder.Services.AddRazorPages(opciones =>
{
    opciones.Conventions.AuthorizeFolder("/Administracion/Usuarios", SesionKeycloak.SoloAdministrador);
    opciones.Conventions.AuthorizeFolder("/Reportes", SesionKeycloak.SoloAdministrador);
    opciones.Conventions.AllowAnonymousToPage("/Error");
    opciones.Conventions.AllowAnonymousToPage("/Privacy");
    opciones.Conventions.AllowAnonymousToPage("/Cuenta/ErrorSesion");
}).AddMvcOptions(opciones =>
{
    var mensajes = opciones.ModelBindingMessageProvider;
    mensajes.SetValueMustBeANumberAccessor(campo => $"{campo}: ingrese un número válido.");
    mensajes.SetAttemptedValueIsInvalidAccessor((valor, campo) => $"{campo}: el valor «{valor}» no es válido.");
    mensajes.SetValueIsInvalidAccessor(valor => $"El valor «{valor}» no es válido.");
    mensajes.SetValueMustNotBeNullAccessor(_ => "Este campo es obligatorio.");
    mensajes.SetMissingBindRequiredValueAccessor(campo => $"{campo}: este campo es obligatorio.");
    mensajes.SetUnknownValueIsInvalidAccessor(campo => $"{campo}: el valor no es válido.");
    mensajes.SetNonPropertyAttemptedValueIsInvalidAccessor(valor => $"El valor «{valor}» no es válido.");
    mensajes.SetNonPropertyUnknownValueIsInvalidAccessor(() => "El valor no es válido.");
    mensajes.SetNonPropertyValueMustBeANumberAccessor(() => "Ingrese un número válido.");
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<BorradoresOrden>();
builder.Services.AddSingleton<AutoTallerPro.Frontend.GrupoUno.BorradoresVehiculo>();
builder.Services.AddScoped<ReintentosUsuarios>();
// La URL se lee al crear cada cliente, con la configuración final del host (incluida la de pruebas).
void ConfigurarGateway(IServiceProvider servicios, HttpClient cliente)
{
    var gateway = servicios.GetRequiredService<IConfiguration>()["GrupoUno:GatewayUrl"] ??
        (Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true"
            ? "http://gateway:8080/"
            : "http://127.0.0.1:5100/");
    cliente.BaseAddress = new Uri(gateway.TrimEnd('/') + "/");
    cliente.Timeout = TimeSpan.FromSeconds(20);
}
builder.Services.AddHttpClient<ClienteUsuarios>(ConfigurarGateway)
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient<ClienteOrdenes>(ConfigurarGateway)
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient<ClienteReportes>(ConfigurarGateway)
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();

app.Run();
