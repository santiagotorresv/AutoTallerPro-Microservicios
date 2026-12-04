using System.ComponentModel.DataAnnotations;
namespace AutoTallerPro.Frontend.GrupoUno;
public sealed class CategoriaServicioInput : BitacoraInput
{
    public string Id { get; set; } = string.Empty;
    [Display(Name = "Nombre")]
    [Required(ErrorMessage = "Nombre: este campo es obligatorio.")]
    [StringLength(100, ErrorMessage = "Nombre: admite hasta 100 caracteres.")]
    public string Nombre { get; set; } = string.Empty;
    [Display(Name = "Descripción")]
    [StringLength(500, ErrorMessage = "La descripción admite hasta 500 caracteres.")]
    public string? Descripcion { get; set; }
    [Display(Name = "Activo")]

    public bool Activo { get; set; } = true;
}
