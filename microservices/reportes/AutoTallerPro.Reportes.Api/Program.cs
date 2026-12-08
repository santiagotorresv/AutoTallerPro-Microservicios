using AutoTallerPro.Auditoria;
using AutoTallerPro.Auditoria.Http;
using AutoTallerPro.Reportes.Infrastructure.Auditoria;
using MySqlConnector;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Infrastructure.Http;
using AutoTallerPro.Reportes.Api.Adaptadores;
using AutoTallerPro.Reportes.Api.Seguridad;
using AutoTallerPro.Reportes.Application.CasosDeUso;
using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Infrastructure.Documentos;
using AutoTallerPro.Reportes.Infrastructure.Http;
using AutoTallerPro.Reportes.Infrastructure.Mensajeria;
using AutoTallerPro.Reportes.Infrastructure.Persistencia;

var builder = WebApplication.CreateBuilder(args);
builder.AgregarSeguridadReportes();
builder.Services.AddProblemDetails(opciones => opciones.CustomizeProblemDetails = contexto =>
{
    if (contexto.ProblemDetails.Status >= 500)
    {
        contexto.ProblemDetails.Title = "No se pudo completar la operación.";
        contexto.ProblemDetails.Detail = null;
    }
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(_ => new Conexion(new MySqlConnectionStringBuilder
{
    Server = Requerido("Host"),
    Port = uint.Parse(builder.Configuration["Database:Port"] ?? "3306"),
    UserID = Requerido("User"),
    Password = Requerido("Password"),
    Database = Requerido("Name")
}.ConnectionString));

builder.Services.AddScoped<IComprobantes, ComprobantesMySql>();
builder.Services.AddScoped<IBitacoraReportes, AuditoriaReportesMySql>();
builder.Services.AddScoped<IInboxEventos, InboxEventosMySql>();
builder.Services.AddScoped<IGeneradorComprobante, GeneradorComprobanteQuestPdf>();
builder.Services.AddSingleton<IExportadorReportes, ExportadorReportes>();
builder.Services.AddScoped<IProcesadorConfirmacion, GenerarComprobanteServicio>();
builder.Services.AddScoped<ConsultarComprobanteServicio>();

builder.Services.AddScoped<ITokenAccesoConsulta, TokenAccesoHttpContext>();
builder.Services.AddScoped<IBitacoraConsultas, BitacoraConsultasMySql>();
builder.Services.AddHttpClient<ClienteOrdenesHttp>(cliente =>
    {
        cliente.BaseAddress = new Uri(Gateway());
        cliente.Timeout = TimeSpan.FromSeconds(15);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IListadoOrdenes>(proveedor => proveedor.GetRequiredService<ClienteOrdenesHttp>());
builder.Services.AddScoped<IDetalleOrdenes>(proveedor => proveedor.GetRequiredService<ClienteOrdenesHttp>());
builder.Services.AddHttpClient<ClienteCatalogoServiciosHttp>(cliente =>
    {
        cliente.BaseAddress = new Uri(Gateway());
        cliente.Timeout = TimeSpan.FromSeconds(15);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<ICatalogoServiciosConsulta>(proveedor => proveedor.GetRequiredService<ClienteCatalogoServiciosHttp>());
builder.Services.AgregarConsultasOrdenesP1P2();
builder.Services.AddHostedService<ConsumidorConfirmacionRabbitMq>();

builder.Services.AddScoped<IAuditoriaOperaciones, AuditoriaOperaciones>();
var app = builder.Build();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuditoriaOperaciones();
app.UseAuthorization();
app.MapGet("/salud", () => Results.Ok(new { estado = "OK" })).AllowAnonymous();
app.MapearReportes();
app.Run();

string Gateway() => builder.Configuration["Integraciones:Gateway"] ?? "http://127.0.0.1:5100/";
string Requerido(string clave) => builder.Configuration[$"Database:{clave}"]
    ?? throw new InvalidOperationException($"Falta Database:{clave}.");
public partial class Program;
