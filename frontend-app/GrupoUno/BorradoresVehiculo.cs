using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace AutoTallerPro.Frontend.GrupoUno;

public sealed class BorradoresVehiculo(IMemoryCache memoria)
{
    private sealed record Entrada(string Emisor, string Sujeto, string Datos, Guid? OrdenId);
    private static string? Emisor(ClaimsPrincipal usuario) => usuario.FindFirstValue("iss");
    private static string? Sujeto(ClaimsPrincipal usuario) => usuario.FindFirstValue("sub");
    public Guid? Guardar(ClaimsPrincipal usuario, VehiculoInput datos, Guid? ordenId = null)
    {
        if (usuario.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(Emisor(usuario)) || string.IsNullOrEmpty(Sujeto(usuario))) return null;
        var id = Guid.NewGuid();
        memoria.Set((nameof(BorradoresVehiculo), id), new Entrada(Emisor(usuario)!, Sujeto(usuario)!, JsonSerializer.Serialize(datos), ordenId), TimeSpan.FromMinutes(45));
        return id;
    }
    public BorradorVehiculo? Obtener(ClaimsPrincipal usuario, Guid id)
    {
        if (usuario.Identity?.IsAuthenticated != true || !memoria.TryGetValue<Entrada>((nameof(BorradoresVehiculo), id), out var entrada)
            || entrada is null || entrada.Emisor != Emisor(usuario) || entrada.Sujeto != Sujeto(usuario)) return null;
        return new(JsonSerializer.Deserialize<VehiculoInput>(entrada.Datos)!, entrada.OrdenId);
    }
    public bool AsignarCliente(ClaimsPrincipal usuario, Guid id, string clienteId)
    {
        if (Obtener(usuario, id) is not { } borrador) return false;
        borrador.Datos.ClienteId = clienteId;
        memoria.Set((nameof(BorradoresVehiculo), id), new Entrada(Emisor(usuario)!, Sujeto(usuario)!, JsonSerializer.Serialize(borrador.Datos), borrador.OrdenId), TimeSpan.FromMinutes(45));
        return true;
    }
}
public sealed record BorradorVehiculo(VehiculoInput Datos, Guid? OrdenId);
