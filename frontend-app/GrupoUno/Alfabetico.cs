using System.Globalization;
namespace AutoTallerPro.Frontend.GrupoUno;

// Orden alfabético en español para listas y desplegables: ignora mayúsculas y ubica "Á" junto a "A".
public static class Alfabetico
{
    public static StringComparer Comparador { get; } = StringComparer.Create(CultureInfo.GetCultureInfo("es-BO"), ignoreCase: true);
}
