using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
namespace AutoTallerPro.Frontend.GrupoUno;
public sealed class ClienteInput : BitacoraInput
{
    private string ci = string.Empty;
    private string? complementoCi;
    private string nombre = string.Empty;
    private string? telefono;
    private string? correo;
    private string? nombres;
    private string? primerApellido;
    private string? segundoApellido;

    public string Id { get; set; } = string.Empty;
    [Display(Name = "CI/NIT")]
    [Required(ErrorMessage = "CI/NIT: este campo es obligatorio.")]
    [StringLength(20, ErrorMessage = "CI/NIT: admite hasta 20 caracteres.")]
    [RegularExpression(@"^\s*[0-9]{5,13}(-[0-9][A-Za-z])?\s*$", ErrorMessage = "El CI/NIT debe tener entre 5 y 13 dígitos; el CI puede llevar complemento, por ejemplo 1234567-1A.")]
    public string Documento
    {
        get => Ci + (string.IsNullOrEmpty(ComplementoCi) ? "" : "-" + ComplementoCi);
        set
        {
            var partes = (value?.Trim() ?? "").Split('-', 2);
            ci = partes[0];
            complementoCi = partes.Length == 2 ? partes[1] : null;
        }
    }
    [Display(Name = "Nombre o razón social")]
    [Required(ErrorMessage = "Nombre o razón social: este campo es obligatorio.")]
    [StringLength(302, ErrorMessage = "El nombre completo admite hasta 302 caracteres.")]
    public string Nombre { get => Nombres is null && PrimerApellido is null && SegundoApellido is null ? nombre : string.Join(" ", new[] { Nombres, PrimerApellido, SegundoApellido }.Where(x => !string.IsNullOrWhiteSpace(x))); set => nombre = value?.Trim() ?? string.Empty; }
    [JsonIgnore, Display(Name = "Número de CI")]
    [Required(ErrorMessage = "El CI es obligatorio.")]
    [RegularExpression("^[0-9]{5,8}$", ErrorMessage = "El CI debe tener entre 5 y 8 dígitos, sin espacios.")]
    public string Ci
    {
        get => ci;
        set => ci = (value ?? "").Trim();
    }
    [JsonIgnore, Display(Name = "Complemento")]
    [RegularExpression("^[0-9][A-Z]$", ErrorMessage = "El complemento debe tener el formato 1A: un número seguido de una letra.")]
    public string? ComplementoCi
    {
        get => complementoCi;
        set => complementoCi = string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();
    }
    [Display(Name = "Nombres"), Required(ErrorMessage = "Los nombres son obligatorios.")]
    [StringLength(100, ErrorMessage = "Los nombres no pueden superar los 100 caracteres.")]
    [RegularExpression(@"^[\p{L} ]+$", ErrorMessage = "Los nombres solo pueden contener letras y espacios.")]
    public string? Nombres { get => nombres; set => nombres = value is null ? null : System.Text.RegularExpressions.Regex.Replace(value.Trim(), @"\s+", " "); }
    [Display(Name = "Primer apellido"), Required(ErrorMessage = "El primer apellido es obligatorio.")]
    [StringLength(100, ErrorMessage = "El primer apellido no puede superar los 100 caracteres.")]
    [RegularExpression(@"^[\p{L} ]+$", ErrorMessage = "El primer apellido solo puede contener letras y espacios.")]
    public string? PrimerApellido { get => primerApellido; set => primerApellido = value is null ? null : System.Text.RegularExpressions.Regex.Replace(value.Trim(), @"\s+", " "); }
    [Display(Name = "Segundo apellido"), Required(ErrorMessage = "El segundo apellido es obligatorio.")]
    [StringLength(100, ErrorMessage = "El segundo apellido no puede superar los 100 caracteres.")]
    [RegularExpression(@"^[\p{L} ]+$", ErrorMessage = "El segundo apellido solo puede contener letras y espacios.")]
    public string? SegundoApellido { get => segundoApellido; set => segundoApellido = value is null ? null : System.Text.RegularExpressions.Regex.Replace(value.Trim(), @"\s+", " "); }
    public DateTimeOffset? FechaRegistro { get; set; }
    [Display(Name = "Celular")]
    [Required(ErrorMessage = "Celular: este campo es obligatorio.")]
    [RegularExpression(@"^\s*[67][0-9]{7}\s*$", ErrorMessage = "El celular debe tener 8 dígitos y comenzar en 6 o 7.")]
    public string? Telefono { get => telefono; set => telefono = value?.Trim(); }
    [Display(Name = "Correo electrónico")]
    [StringLength(254, ErrorMessage = "El correo electrónico admite hasta 254 caracteres.")]
    [EmailAddress(ErrorMessage = "El correo electrónico no es válido.")]
    public string? Correo { get => correo; set => correo = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); }
    [Display(Name = "Activo")]

    public bool Activo { get; set; } = true;
}
