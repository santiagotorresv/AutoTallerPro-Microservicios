using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
namespace AutoTallerPro.Frontend.GrupoUno;

public sealed class MecanicoInput : BitacoraInput
{
    private string ci = "", complemento = "", apellidos = "", nombres = "";
    private string? primerApellido, segundoApellido;
    public string Id { get; set; } = "";
    public string Documento
    {
        get => Ci + (complemento.Length == 0 ? "" : "-" + complemento);
        set { var partes = (value ?? "").Split('-', 2); ci = partes[0]; complemento = partes.Length == 2 ? partes[1] : ""; }
    }
    // Mantiene el contrato agregado que consumen Órdenes y la Saga.
    public string Apellidos
    {
        get => PrimerApellido is null ? apellidos : string.Join(" ", new[] { PrimerApellido, SegundoApellido }.Where(x => !string.IsNullOrEmpty(x)));
        set => apellidos = value ?? "";
    }
    [JsonIgnore, Display(Name = "Número de CI"), Required(ErrorMessage = "El CI es obligatorio.")]
    [RegularExpression("^[0-9]{5,8}$", ErrorMessage = "El CI debe tener entre 5 y 8 dígitos, sin espacios.")]
    public string Ci { get => ci; set => ci = value?.Trim() ?? ""; }
    [JsonIgnore, Display(Name = "Complemento"), DisplayFormat(ConvertEmptyStringToNull = false)]
    [RegularExpression("^[0-9][A-Z]$", ErrorMessage = "El complemento debe tener el formato 1A: un número seguido de una letra.")]
    // Opcional: string? evita que ASP.NET lo marque como obligatorio.
    public string? ComplementoCi { get => complemento; set => complemento = (value ?? "").Trim().ToUpperInvariant(); }
    [Required(ErrorMessage = "Los nombres son obligatorios.")]
    [StringLength(100, ErrorMessage = "Los nombres no pueden superar los 100 caracteres.")]
    [RegularExpression(@"^[\p{L} ]+$", ErrorMessage = "Los nombres solo pueden contener letras y espacios.")]
    public string Nombres { get => nombres; set => nombres = NormalizarNombre(value); }
    [Display(Name = "Primer Apellido"), Required(ErrorMessage = "El primer apellido es obligatorio.")]
    [StringLength(100, ErrorMessage = "El primer apellido no puede superar los 100 caracteres.")]
    [RegularExpression(@"^[\p{L} ]+$", ErrorMessage = "El primer apellido solo puede contener letras y espacios.")]
    public string? PrimerApellido { get => primerApellido; set => primerApellido = value is null ? null : NormalizarNombre(value); }
    [Display(Name = "Segundo Apellido")]
    [StringLength(100, ErrorMessage = "El segundo apellido no puede superar los 100 caracteres.")]
    [RegularExpression(@"^[\p{L} ]+$", ErrorMessage = "El segundo apellido solo puede contener letras y espacios.")]
    public string? SegundoApellido { get => segundoApellido; set => segundoApellido = NormalizarNombre(value); }
    [Display(Name = "Género"), Required(ErrorMessage = "Seleccione un género.")]
    [RegularExpression("^(Femenino|Masculino)$", ErrorMessage = "Seleccione un género válido.")]
    public string? Genero { get; set; }
    [JsonIgnore, Required(ErrorMessage = "El celular es obligatorio.")]
    [RegularExpression("^[5-7][0-9]{7}$", ErrorMessage = "El celular debe tener 8 dígitos y comenzar en 5, 6 o 7.")]
    public string? Celular { get => Telefono; set => Telefono = value?.Trim(); }
    public string? Telefono { get; set; }
    [EmailAddress(ErrorMessage = "El correo electrónico no es válido.")]
    public string? Correo { get; set; }
    [Required(ErrorMessage = "Seleccione una especialidad.")]
    [RegularExpression("^(Carrocería Automotriz|Climatización Automotriz|Electricidad Automotriz|Mecánica Automotriz General|Motores|Sin Especialidad|Mecánica general|Electricidad|Diagnóstico|Carrocería)$", ErrorMessage = "Seleccione una especialidad válida.")]
    public string Especialidad { get; set; } = "";
    public bool Activo { get; set; } = true;
    private static string NormalizarNombre(string? valor) => string.Join(" ", Regex.Replace(valor?.Trim() ?? "", " +", " ")
        .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => char.ToUpperInvariant(x[0]) + x[1..].ToLowerInvariant()));
}
