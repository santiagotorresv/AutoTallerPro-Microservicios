namespace AutoTallerPro.Ordenes.Domain;

// Usuario de la bitácora: emisor y sujeto del access token de Keycloak, y su nombre visible.
public sealed record IdentidadAuditoria(string Emisor, string Sujeto, string? Nombre = null)
{
    public bool EsValida => !string.IsNullOrWhiteSpace(Sujeto) && Sujeto.Length <= 255
        && Emisor?.Length <= 512 && Uri.TryCreate(Emisor, UriKind.Absolute, out var emisor)
        && emisor.Scheme is "http" or "https";
}
