using AutoTallerPro.Auditoria;
using AutoTallerPro.Auditoria.Http;
using AutoTallerPro.Mecanicos.Infrastructure.Auditoria;
using MongoDB.Driver;
using AutoTallerPro.Mecanicos.Api.Persistencia;
using AutoTallerPro.Mecanicos.Api.Adaptadores;
using AutoTallerPro.Mecanicos.Api.Mensajeria;
using AutoTallerPro.Mecanicos.Api.Seguridad;
using AutoTallerPro.Mecanicos.Application.CasosDeUso;
using AutoTallerPro.Mecanicos.Application.Puertos;
using AutoTallerPro.Mecanicos.Infrastructure.Asignaciones;
using AutoTallerPro.Mecanicos.Infrastructure.Persistencia;
var builder = WebApplication.CreateBuilder(args);
builder.AgregarSeguridad();
builder.Services.AddProblemDetails(opciones => opciones.CustomizeProblemDetails = contexto =>
{
    if (contexto.ProblemDetails.Status >= 500)
    {
        contexto.ProblemDetails.Title = "No se pudo completar la operación.";
        contexto.ProblemDetails.Detail = null;
    }
});
builder.Services.AddSingleton<IMongoClient>(_ => new MongoClient(ConfiguracionPersistencia.Opciones(builder.Configuration)));
builder.Services.AddSingleton(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(Requerido("Name")));
builder.Services.AddScoped<IMecanicoRepositorio, MecanicoRepositorio>();
builder.Services.AddScoped<MecanicoServicio>();
builder.Services.AddScoped<IAsignacionesMecanico, AsignacionMecanicoRepositorio>();
builder.Services.AddScoped<IOutboxAsignaciones, OutboxAsignacionesMongo>();
builder.Services.AddScoped<AsignacionMecanicoServicio>();
builder.Services.AddScoped<DespachadorOutboxAsignaciones>();
builder.Services.Configure<OpcionesMensajeria>(builder.Configuration.GetSection("Mensajeria"));
builder.Services.AddSingleton<RabbitMqPublicadorResultadoAsignacion>();
builder.Services.AddSingleton<IPublicadorResultadoAsignacion>(sp => sp.GetRequiredService<RabbitMqPublicadorResultadoAsignacion>());
if (!string.IsNullOrWhiteSpace(builder.Configuration["Database:Name"]))
    builder.Services.AddHostedService<InicializadorAsignaciones>();
builder.Services.AddHostedService<RabbitMqConsumidorAsignaciones>();
builder.Services.AddHostedService<DespachadorOutboxAsignacionesHosted>();
builder.Services.AddScoped<IAuditoriaOperaciones, AuditoriaOperaciones>();
var app = builder.Build();
app.UseExceptionHandler(); app.UseAuthentication();
app.UseAuditoriaOperaciones(); app.UseAuthorization();
app.MapGet("/salud", () => Results.Ok(new { estado = "OK" })).AllowAnonymous();
app.MapearMecanico();
app.Run();
string Requerido(string clave) => builder.Configuration[$"Database:{clave}"] ?? throw new InvalidOperationException($"Falta Database:{clave}.");
public partial class Program;
