namespace AutoTallerPro.Frontend.Pages.Ordenes;

public sealed class OrdenFormViewModel
{
    public Guid? VehiculoId { get; set; }
    public string? MecanicoId { get; set; }
    public Guid? ServicioPendienteId { get; set; }
    public List<LineaOrdenFormViewModel> Lineas { get; set; } = [];
}

public sealed record LineaOrdenFormViewModel
{
    public Guid ServicioId { get; init; }
    public int? Cantidad { get; init; }
}

public sealed record LineaServicioMostrada(Guid Id, int Cantidad, string Nombre, decimal? PrecioUnitario, string Categoria)
{
    public decimal? Importe => Cantidad > 0 ? PrecioUnitario * Cantidad : null;
}
