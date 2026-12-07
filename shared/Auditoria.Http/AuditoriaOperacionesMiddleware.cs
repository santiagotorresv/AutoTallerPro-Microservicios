using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace AutoTallerPro.Auditoria.Http;

// Registra el intento antes de ejecutar: una caída o un DELETE nunca borra la evidencia del actor.
public sealed class AuditoriaOperacionesMiddleware(RequestDelegate siguiente,
    ILogger<AuditoriaOperacionesMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext contexto)
    {
        var emisor = contexto.User.FindFirst("iss")?.Value;
        var sujeto = contexto.User.FindFirst("sub")?.Value;
        var ruta = (contexto.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        if (contexto.User.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(emisor)
            || string.IsNullOrEmpty(sujeto) || ruta is null || ruta == "/salud")
        {
            await siguiente(contexto);
            return;
        }

        var auditoria = contexto.RequestServices.GetRequiredService<IAuditoriaOperaciones>();
        var id = Guid.NewGuid();
        var correlacion = Guid.TryParse(contexto.Request.Headers["X-Correlation-ID"].FirstOrDefault(), out var recibido)
            && recibido != Guid.Empty ? recibido : id;
        var registro = new RegistroOperacionHttp(id, emisor, sujeto,
            contexto.User.FindFirst("preferred_username")?.Value, contexto.Request.Method, ruta,
            contexto.Request.RouteValues.TryGetValue("id", out var recurso) ? recurso?.ToString() : null,
            correlacion, DateTimeOffset.UtcNow);
        try
        {
            using var inicio = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await auditoria.IniciarAsync(registro, inicio.Token);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo registrar el inicio de la operación {OperacionId}.", id);
            contexto.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await contexto.Response.WriteAsJsonAsync(new { codigo = "auditoria.no_disponible",
                mensaje = "No se pudo completar la operación. Intente nuevamente." }, contexto.RequestAborted);
            return;
        }

        var estado = StatusCodes.Status500InternalServerError;
        try
        {
            contexto.RequestAborted.ThrowIfCancellationRequested();
            await siguiente(contexto);
            estado = contexto.Response.StatusCode;
        }
        catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
        {
            estado = 499;
            throw;
        }
        finally
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await auditoria.CompletarAsync(id, estado, DateTimeOffset.UtcNow, limite.Token);
            }
            catch (Exception ex)
            {
                // La fila inicial queda EnCurso: no se inventa éxito ni se repite una mutación ya ejecutada.
                logger.LogError(ex, "La operación {OperacionId} conserva su inicio, pero no su cierre de auditoría.", id);
            }
        }
    }
}

public static class AuditoriaOperacionesExtensions
{
    public static IApplicationBuilder UseAuditoriaOperaciones(this IApplicationBuilder app)
        => app.UseMiddleware<AuditoriaOperacionesMiddleware>();
}
