using System.Security.Claims;
using AutoTallerPro.ClientesVehiculos.Domain;
namespace AutoTallerPro.ClientesVehiculos.Api.Seguridad;

// Usuario de la bitácora: el username del access token de Keycloak.
internal static class Actor
{
    internal static IdentidadAuditoria? De(ClaimsPrincipal usuario) =>
        usuario.FindFirst("iss")?.Value is { Length: > 0 } emisor &&
        usuario.FindFirst("sub")?.Value is { Length: > 0 } sujeto ? new(emisor, sujeto) : null;
}
