using System.Security.Claims;
using AutoTallerPro.Reportes.Domain;

namespace AutoTallerPro.Reportes.Api.Seguridad;

internal static class Actor
{
    internal static ActorReporte? De(ClaimsPrincipal usuario) =>
        usuario.FindFirst("iss")?.Value is { Length: > 0 } emisor
        && usuario.FindFirst("sub")?.Value is { Length: > 0 } sujeto
            ? new ActorReporte(emisor, sujeto, usuario.FindFirst("preferred_username")?.Value)
            : null;
}
