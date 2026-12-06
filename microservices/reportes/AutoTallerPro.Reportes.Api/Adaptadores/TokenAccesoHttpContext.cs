using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;

namespace AutoTallerPro.Reportes.Api.Adaptadores;

public sealed class TokenAccesoHttpContext(IHttpContextAccessor acceso) : ITokenAccesoConsulta
{
    public async Task<string?> ObtenerAsync(CancellationToken ct)
    {
        if (acceso.HttpContext is not { } contexto) return null;
        return await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions
            .GetTokenAsync(contexto, "access_token");
    }
}
