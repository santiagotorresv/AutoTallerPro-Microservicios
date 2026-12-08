using AutoTallerPro.Auditoria;
using AutoTallerPro.Auditoria.Http;
using AutoTallerPro.Ordenes.Infrastructure.Auditoria;
using System.Text.Json.Serialization;
using AutoTallerPro.AnulacionOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Consultas;
using AutoTallerPro.AnulacionOrdenes.Infrastructure.Http;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Infrastructure.Http;
using AutoTallerPro.Ordenes.Api.Adaptadores;
using AutoTallerPro.Ordenes.Api.Persistencia;
using AutoTallerPro.Ordenes.Api.Seguridad;
using AutoTallerPro.Ordenes.Application.CasosDeUso;
using AutoTallerPro.Ordenes.Application.Puertos;
using AutoTallerPro.Ordenes.Infrastructure.Anulacion;
using AutoTallerPro.Ordenes.Infrastructure.Http;
using AutoTallerPro.Ordenes.Infrastructure.Mensajeria;
using AutoTallerPro.Ordenes.Infrastructure.Persistencia;

var builder = WebApplication.CreateBuilder(args);
builder.AgregarSeguridad();
builder.Services.AddProblemDetails(opciones => opciones.CustomizeProblemDetails = contexto =>
{
    if (contexto.ProblemDetails.Status >= 500)
    {
        contexto.ProblemDetails.Title ??= "No se pudo completar la operación.";
        contexto.ProblemDetails.Detail = null;
    }
});
// Los estados viajan como texto ("Pendiente", "Confirmada"...), como esperan el Frontend y Reportes.
builder.Services.ConfigureHttpJsonOptions(opciones => opciones.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(_ => new Conexion(ConfiguracionPersistencia.Cadena(builder.Configuration)));

// Persistencia y bitácora (Repository + Adapter).
builder.Services.AddScoped<OrdenesPostgres>();
builder.Services.AddScoped<IRepositorioOrdenes>(sp => sp.GetRequiredService<OrdenesPostgres>());
builder.Services.AddScoped<BitacoraOrdenesPostgres>();
builder.Services.AddScoped<IBitacoraOrdenes>(sp => sp.GetRequiredService<BitacoraOrdenesPostgres>());
builder.Services.AddScoped<IBitacoraConsultas>(sp => sp.GetRequiredService<BitacoraOrdenesPostgres>());
builder.Services.AddScoped<IBitacoraAnulacion>(sp => sp.GetRequiredService<BitacoraOrdenesPostgres>());
builder.Services.AddSingleton<OutboxOrdenesPostgres>();
builder.Services.AddSingleton<EsquemaOrdenes>();

// Alta y saga.
builder.Services.AddHttpClient<ICatalogosOrden, CatalogosGatewayHttp>(cliente =>
    {
        cliente.BaseAddress = new Uri(builder.Configuration["Integraciones:Gateway"] ?? "http://127.0.0.1:5100/");
        cliente.Timeout = TimeSpan.FromSeconds(10);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<CrearOrdenServicio>();
builder.Services.AddScoped<OrquestadorSaga>();
builder.Services.AddScoped<ReconciliadorSaga>();

// Lecturas de P1 (listado y detalle) sobre la base de Órdenes.
builder.Services.AddScoped<LecturasOrdenesPostgres>();
builder.Services.AddScoped<IListadoOrdenes>(sp => sp.GetRequiredService<LecturasOrdenesPostgres>());
builder.Services.AddScoped<IDetalleOrdenes>(sp => sp.GetRequiredService<LecturasOrdenesPostgres>());
// Solo el caso de uso de lectura: R2 y R3 se publican en Reportes (P4).
builder.Services.AddScoped<ConsultaOrdenes>();

// Anulación de P3 con los adaptadores de Órdenes.
builder.Services.AddScoped<IOrdenesAnulacion, OrdenesAnulacionPostgres>();
builder.Services.AddScoped<ICompensacionesSaga, CompensacionesSaga>();
builder.Services.AgregarAnulacionOrdenes();

// RabbitMQ.
builder.Services.Configure<OpcionesMensajeria>(builder.Configuration.GetSection("Mensajeria"));
builder.Services.AddSingleton<PublicadorRabbitMq>();
builder.Services.AddHostedService<ConsumidorResultadosHosted>();
builder.Services.AddHostedService<DespachadorOutboxHosted>();
builder.Services.AddHostedService<ReconciliadorHosted>();

builder.Services.AddScoped<IAuditoriaOperaciones, AuditoriaOperaciones>();
var app = builder.Build();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuditoriaOperaciones();
app.UseAuthorization();
app.MapGet("/salud", () => Results.Ok(new { estado = "OK" })).AllowAnonymous();
app.MapGroup("/api/ordenes-trabajo").RequireAuthorization("PersonalAutorizado").MapearAltaOrden();
app.MapGroup("/api/ordenes-trabajo").MapearLecturasOrdenes("PersonalAutorizado");
app.MapGroup("/api/ordenes-trabajo").MapearAnulacionOrdenes("SoloAdministrador");
app.Run();
public partial class Program;
