using System.Text.Json.Serialization;
using AutoTallerPro.Frontend.Pages.Ordenes;

namespace AutoTallerPro.Frontend.Pages.Reportes;

public sealed record ServicioReporte(Guid ServicioId, string Nombre, Guid CategoriaId, string Categoria);
public sealed record FilaReporteR2(Guid OrdenId, Guid ClienteId, Guid VehiculoId, DateTimeOffset Fecha, decimal Total,
    [property: JsonRequired] EstadoOrden Estado, [property: JsonRequired] IReadOnlyList<ServicioReporte> Servicios,
    string? ClienteNombre = null, string? Placa = null);
public sealed record CategoriaResumen(Guid CategoriaId, string Categoria, long Cantidad, decimal Importe);
public sealed record ReporteR3([property: JsonRequired] IReadOnlyList<CategoriaResumen> Categorias,
    [property: JsonRequired] decimal TotalSinImpuestos, [property: JsonRequired] int OrdenesConfirmadas);
