namespace AutoTallerPro.ConsultasOrdenes.Application.Modelos;

// Proyecciones locales de integración. P6 adapta su contrato de Órdenes; no son DTO compartidos definitivos.
public sealed record ActorConsulta(string Emisor, string Sujeto, string? Nombre = null);
public sealed record ContextoConsulta(ActorConsulta Actor, Guid CorrelationId)
{
    public bool EsValido => Actor is not null && !string.IsNullOrWhiteSpace(Actor.Sujeto)
        && Uri.TryCreate(Actor.Emisor, UriKind.Absolute, out var emisor)
        && emisor.Scheme is "http" or "https" && CorrelationId != Guid.Empty;
}
public enum EstadoOrdenLectura { Pendiente, Confirmada, Rechazada, Anulando, Anulada, Compensando }
public sealed record CabeceraOrden(Guid Id, Guid ClienteId, Guid VehiculoId, string? MecanicoId,
    DateTimeOffset FechaCreacion, decimal Subtotal, decimal Impuesto, decimal Total,
    EstadoOrdenLectura Estado, ActorConsulta Creador, DateTimeOffset? FechaAnulacion = null, ActorConsulta? Anulador = null,
    string? ClienteNombre = null, string? Placa = null, string? MecanicoNombre = null, string? Motivo = null);
public sealed record LineaOrden(Guid Id, Guid ServicioId, int Cantidad, decimal PrecioUnitarioCapturado, decimal ImporteCapturado,
    string? ServicioNombreCapturado = null, string? CategoriaCapturada = null);
public sealed record DetalleOrden(CabeceraOrden Cabecera, IReadOnlyList<LineaOrden> Lineas);
public sealed record ServicioCatalogo(Guid Id, Guid CategoriaServicioId, string Nombre);
public sealed record CategoriaCatalogo(Guid Id, string Nombre);
public sealed record CatalogoServicios(IReadOnlyList<ServicioCatalogo> Servicios, IReadOnlyList<CategoriaCatalogo> Categorias);
public sealed record ServicioReporte(Guid ServicioId, string Nombre, Guid CategoriaId, string Categoria);
public sealed record FilaReporteR2(Guid OrdenId, Guid ClienteId, Guid VehiculoId, DateTimeOffset Fecha,
    decimal Total, EstadoOrdenLectura Estado, IReadOnlyList<ServicioReporte> Servicios, string? ClienteNombre = null, string? Placa = null);
public sealed record FiltroReporte(DateTimeOffset Desde, DateTimeOffset HastaExclusiva)
{
    public bool EsValido => Desde < HastaExclusiva;
    public bool Incluye(DateTimeOffset fecha) => fecha >= Desde && fecha < HastaExclusiva;
}
public sealed record CategoriaResumen(Guid CategoriaId, string Categoria, long Cantidad, decimal Importe);
public sealed record ReporteR3(IReadOnlyList<CategoriaResumen> Categorias, decimal TotalSinImpuestos, int OrdenesConfirmadas);
public sealed record RegistroConsulta(ActorConsulta Actor, Guid CorrelationId, string Operacion,
    Guid? OrdenId, string Resultado, DateTimeOffset FechaUtc);
