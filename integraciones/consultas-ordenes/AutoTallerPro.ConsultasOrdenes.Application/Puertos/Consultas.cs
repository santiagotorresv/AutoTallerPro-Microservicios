using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.ConsultasOrdenes.Application.Puertos;

public interface IListadoOrdenes
{
    Task<ResultadoConsulta<IReadOnlyList<CabeceraOrden>>> ListarAsync(ContextoConsulta contexto, CancellationToken ct);
}
public interface IDetalleOrdenes
{
    Task<ResultadoConsulta<DetalleOrden>> ObtenerAsync(Guid id, ContextoConsulta contexto, CancellationToken ct);
}
public interface ICatalogoServiciosConsulta
{
    Task<ResultadoConsulta<CatalogoServicios>> ObtenerAsync(ContextoConsulta contexto, CancellationToken ct);
}
public interface IBitacoraConsultas
{
    Task RegistrarAsync(RegistroConsulta registro, CancellationToken ct);
}
public interface ITokenAccesoConsulta
{
    Task<string?> ObtenerAsync(CancellationToken ct);
}
