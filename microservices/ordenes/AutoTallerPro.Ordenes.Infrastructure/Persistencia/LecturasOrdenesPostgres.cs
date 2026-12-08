using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
using AutoTallerPro.Ordenes.Domain;
namespace AutoTallerPro.Ordenes.Infrastructure.Persistencia;

// Adapter: traduce las órdenes persistidas a los contratos de lectura de P1 (listado y detalle).
public sealed class LecturasOrdenesPostgres(OrdenesPostgres ordenes) : IListadoOrdenes, IDetalleOrdenes
{
    public async Task<ResultadoConsulta<IReadOnlyList<CabeceraOrden>>> ListarAsync(ContextoConsulta contexto, CancellationToken ct)
    {
        try
        {
            var lista = await ordenes.ListarTodasAsync(ct);
            return ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Exito(lista.Select(Cabecera).ToList());
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or TimeoutException)
        {
            return ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Fallo("ordenes.no_disponible",
                "No se pudo consultar las órdenes.", TipoErrorConsulta.NoDisponible);
        }
    }

    public async Task<ResultadoConsulta<DetalleOrden>> ObtenerAsync(Guid id, ContextoConsulta contexto, CancellationToken ct)
    {
        try
        {
            var orden = await ordenes.ObtenerAsync(id, ct);
            if (orden is null)
                return ResultadoConsulta<DetalleOrden>.Fallo("orden.ausente", "No se encontró la orden.", TipoErrorConsulta.NoEncontrado);
            return ResultadoConsulta<DetalleOrden>.Exito(new(Cabecera(orden), orden.Lineas
                .Select(x => new LineaOrden(x.Id, x.ServicioId, x.Cantidad, x.PrecioUnitario, x.Importe,
                    x.ServicioNombre, x.Categoria)).ToList()));
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or TimeoutException)
        {
            return ResultadoConsulta<DetalleOrden>.Fallo("ordenes.no_disponible", "No se pudo consultar la orden.", TipoErrorConsulta.NoDisponible);
        }
    }

    private static CabeceraOrden Cabecera(OrdenTrabajo orden) => new(orden.Id, orden.ClienteId, orden.VehiculoId, orden.MecanicoId,
        orden.FechaCreacion, orden.Subtotal, orden.Impuesto, orden.Total, (EstadoOrdenLectura)(int)orden.Estado,
        new(orden.Creador.Emisor, orden.Creador.Sujeto, orden.Creador.Nombre), orden.FechaAnulacion,
        orden.Anulador is null ? null : new(orden.Anulador.Emisor, orden.Anulador.Sujeto, orden.Anulador.Nombre),
        orden.ClienteNombre, orden.Placa, orden.MecanicoNombre, orden.Motivo);
}
