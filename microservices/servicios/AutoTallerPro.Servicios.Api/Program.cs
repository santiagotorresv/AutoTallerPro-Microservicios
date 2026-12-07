using AutoTallerPro.Auditoria;
using AutoTallerPro.Auditoria.Http;
using AutoTallerPro.Servicios.Infrastructure.Auditoria;
using MySqlConnector;
using AutoTallerPro.Servicios.Api.Adaptadores;
using AutoTallerPro.Servicios.Api.Mensajeria;
using AutoTallerPro.Servicios.Api.Seguridad;
using AutoTallerPro.Servicios.Application.CasosDeUso;
using AutoTallerPro.Servicios.Application.Puertos;
using AutoTallerPro.Servicios.Infrastructure.Persistencia;
using AutoTallerPro.Servicios.Infrastructure.Reservas;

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
builder.Services.AddSingleton(_ => new Conexion(new MySqlConnectionStringBuilder { Server = Requerido("Host"), Port = uint.Parse(builder.Configuration["Database:Port"] ?? "3306"), UserID = Requerido("User"), Password = Requerido("Password"), Database = Requerido("Name") }.ConnectionString));
builder.Services.AddScoped<ICategoriaServicioRepositorio, CategoriaServicioRepositorio>();
builder.Services.AddScoped<CategoriaServicioServicio>();
builder.Services.AddScoped<IServicioRepositorio, ServicioRepositorio>();
builder.Services.AddScoped<ServicioServicio>();
// Participante de la saga (P2): reserva y liberación de cupos por RabbitMQ.
builder.Services.AddScoped<IReservasServicios, ReservasServiciosMySql>();
builder.Services.AddScoped<IOutboxReservas, OutboxReservasMySql>();
builder.Services.AddScoped<ReservaServiciosServicio>();
builder.Services.AddScoped<DespachadorOutboxReservas>();
builder.Services.Configure<OpcionesMensajeria>(builder.Configuration.GetSection("Mensajeria"));
builder.Services.AddSingleton<RabbitMqPublicadorResultadoReserva>();
builder.Services.AddSingleton<IPublicadorResultadoReserva>(sp => sp.GetRequiredService<RabbitMqPublicadorResultadoReserva>());
builder.Services.AddHostedService<RabbitMqConsumidorReservas>();
builder.Services.AddHostedService<DespachadorOutboxReservasHosted>();
builder.Services.AddScoped<IAuditoriaOperaciones, AuditoriaOperaciones>();
var app = builder.Build();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuditoriaOperaciones();
app.UseAuthorization();
app.MapGet("/salud", () => Results.Ok(new { estado = "OK" })).AllowAnonymous();
app.MapearCategoriaServicio();
app.MapearServicio();
app.Run();
string Requerido(string clave) => builder.Configuration[$"Database:{clave}"] ?? throw new InvalidOperationException($"Falta Database:{clave}.");
public partial class Program;
