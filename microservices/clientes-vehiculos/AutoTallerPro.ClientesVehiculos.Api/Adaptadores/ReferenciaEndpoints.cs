using System.Data.Common;
using System.Security.Claims;
using AutoTallerPro.ClientesVehiculos.Api.Seguridad;
using AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;

namespace AutoTallerPro.ClientesVehiculos.Api.Adaptadores;

internal static class ReferenciaEndpoints
{
    internal static void MapearReferencias(this WebApplication app)
    {
        app.MapGet("/referencias/validar", async (Guid clienteId, Guid vehiculoId, HttpContext contexto,
            ClaimsPrincipal usuario, ValidacionReferenciaServicio servicio,
            ILogger<ValidacionReferenciaServicio> logger, CancellationToken ct) =>
        {
            var actor = Actor.De(usuario);
            if (actor is null) return Results.Unauthorized();
            var cabecera = contexto.Request.Headers["X-Correlation-Id"].ToString();
            if (cabecera.Length > 0 && (!Guid.TryParse(cabecera, out var recibido) || recibido == Guid.Empty))
                return Respuestas.Http(Resultado<ReferenciaClienteVehiculo>.Fallo("referencia.correlacion", "El identificador de correlación debe ser un UUID válido."));
            var correlacion = cabecera.Length == 0 ? Guid.NewGuid() : Guid.Parse(cabecera);
            contexto.Response.Headers["X-Correlation-Id"] = correlacion.ToString();
            try
            {
                var resultado = await servicio.ValidarAsync(clienteId, vehiculoId, ct);
                logger.LogInformation("Auditoria {Operacion} Cliente {ClienteId} Vehiculo {VehiculoId} Actor {ActorId} Emisor {Emisor} CorrelationId {CorrelationId} Resultado {Resultado} FechaUtc {FechaUtc}",
                    "ValidarReferencia", clienteId, vehiculoId, actor.Sujeto, actor.Emisor, correlacion,
                    resultado.EsExitoso ? "Exitoso" : resultado.Error!.Codigo, DateTimeOffset.UtcNow);
                return Respuestas.Http(resultado);
            }
            catch (Exception ex) when (ex is DbException or TimeoutException or IOException)
            {
                logger.LogWarning("Auditoria {Operacion} Cliente {ClienteId} Vehiculo {VehiculoId} Actor {ActorId} Emisor {Emisor} CorrelationId {CorrelationId} Resultado {Resultado} FechaUtc {FechaUtc}",
                    "ValidarReferencia", clienteId, vehiculoId, actor.Sujeto, actor.Emisor, correlacion,
                    "dependencia.no_disponible", DateTimeOffset.UtcNow);
                return Results.Problem(statusCode: 503, title: "No se pudo consultar la referencia. Intente nuevamente.",
                    extensions: new Dictionary<string, object?> { ["codigo"] = "referencia.no_disponible" });
            }
        }).RequireAuthorization("PersonalAutorizado");
    }
}
