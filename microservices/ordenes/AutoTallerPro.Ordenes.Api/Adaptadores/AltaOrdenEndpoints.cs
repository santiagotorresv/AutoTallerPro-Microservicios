using AutoTallerPro.Ordenes.Application.CasosDeUso;
using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Domain;
using AutoTallerPro.Ordenes.Domain.Resultados;
namespace AutoTallerPro.Ordenes.Api.Adaptadores;

// Adapter HTTP del alta. El X-Correlation-Id que envía el Frontend identifica el intento:
// repetir el POST con el mismo valor devuelve la misma orden (idempotencia del alta).
internal static class AltaOrdenEndpoints
{
    internal static void MapearAltaOrden(this RouteGroupBuilder grupo)
    {
        grupo.MapPost("", async (SolicitudAltaOrden solicitud, HttpContext http, CrearOrdenServicio servicio, CancellationToken ct) =>
        {
            var actor = http.User.FindFirst("iss")?.Value is { Length: > 0 } emisor && http.User.FindFirst("sub")?.Value is { Length: > 0 } sujeto
                ? new IdentidadAuditoria(emisor, sujeto, http.User.FindFirst("preferred_username")?.Value) : null;
            if (actor is null) return Problema(401, "orden.identidad", "Se requiere una identidad autenticada.");

            var cabecera = http.Request.Headers["X-Correlation-Id"].ToString();
            var correlacion = Guid.NewGuid();
            if (cabecera.Length > 0 && (!Guid.TryParse(cabecera, out correlacion) || correlacion == Guid.Empty))
                return Problema(400, "orden.correlacion", "La correlación debe ser un UUID válido.");
            http.Response.Headers["X-Correlation-Id"] = correlacion.ToString();

            var resultado = await servicio.CrearAsync(solicitud, actor, correlacion, ct);
            if (!resultado.EsExitoso)
            {
                var error = resultado.Error!;
                var estado = error.Tipo switch { TipoError.NoEncontrado => 404, TipoError.Conflicto => 409, TipoError.NoDisponible => 503, _ => 400 };
                return Problema(estado, error.Codigo, error.Mensaje);
            }

            var respuesta = new { ordenId = resultado.Valor.OrdenId, estado = resultado.Valor.Estado };
            var ubicacion = $"/api/ordenes-trabajo/{resultado.Valor.OrdenId:D}";
            return resultado.Valor.Estado is EstadoOrden.Pendiente or EstadoOrden.Compensando
                ? Results.Accepted(ubicacion, respuesta)
                : Results.Ok(respuesta);
        });
    }

    private static IResult Problema(int estado, string codigo, string mensaje)
        => Results.Problem(statusCode: estado, title: mensaje, extensions: new Dictionary<string, object?> { ["codigo"] = codigo });
}
