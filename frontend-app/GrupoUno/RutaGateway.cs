namespace AutoTallerPro.Frontend.GrupoUno;

internal static class RutaGateway
{
    internal static bool EsValida(string ruta) => ruta.StartsWith("api/", StringComparison.Ordinal) &&
        ruta[4..].Split('/').All(segmento => segmento.Length > 0 &&
            segmento.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
}
