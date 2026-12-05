using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.ConsultasOrdenes.Application.Consultas;

public sealed class ConsultaOrdenes(IListadoOrdenes listado, IDetalleOrdenes detalles, IBitacoraConsultas bitacora, TimeProvider reloj)
{
    public Task<ResultadoConsulta<IReadOnlyList<CabeceraOrden>>> ListarAsync(ContextoConsulta contexto, CancellationToken ct)
        => AuditarAsync("ListarOrdenes", null, contexto, async () =>
        {
            var respuesta = await listado.ListarAsync(contexto, ct);
            if (!respuesta.EsExitoso) return respuesta;
            if (respuesta.Valor is null || respuesta.Valor.Any(x => x is null || !CabeceraValida(x)))
                return Invalido<IReadOnlyList<CabeceraOrden>>();
            var grupos = respuesta.Valor.GroupBy(x => x.Id).ToArray();
            if (grupos.Any(x => x.Distinct().Count() != 1)) return Invalido<IReadOnlyList<CabeceraOrden>>();
            return ResultadoConsulta<IReadOnlyList<CabeceraOrden>>.Exito(grupos.Select(x => x.First())
                .OrderByDescending(x => x.FechaCreacion).ThenBy(x => x.Id).ToArray());
        }, ct);

    public Task<ResultadoConsulta<DetalleOrden>> ObtenerAsync(Guid id, ContextoConsulta contexto, CancellationToken ct)
        => AuditarAsync("ObtenerDetalleOrden", id, contexto, async () =>
        {
            if (id == Guid.Empty) return ResultadoConsulta<DetalleOrden>.Fallo("orden.id", "El identificador de la orden es obligatorio.");
            var respuesta = await detalles.ObtenerAsync(id, contexto, ct);
            if (!respuesta.EsExitoso) return respuesta;
            var detalle = respuesta.Valor;
            if (detalle is null || detalle.Cabecera is null || detalle.Cabecera.Id != id || !CabeceraValida(detalle.Cabecera) || detalle.Lineas is null
                || detalle.Lineas.Any(x => x is null) || detalle.Lineas.Select(x => x.Id).Distinct().Count() != detalle.Lineas.Count
                || detalle.Lineas.Any(x => x is null || x.Id == Guid.Empty || x.ServicioId == Guid.Empty || x.Cantidad <= 0
                    || x.PrecioUnitarioCapturado < 0 || x.ImporteCapturado < 0)) return Invalido<DetalleOrden>();
            try
            {
                if (detalle.Lineas.Sum(x => x.ImporteCapturado) != detalle.Cabecera.Subtotal) return Invalido<DetalleOrden>();
            }
            catch (OverflowException) { return Invalido<DetalleOrden>(); }
            return respuesta;
        }, ct);

    internal async Task<ResultadoConsulta<T>> AuditarAsync<T>(string operacion, Guid? id, ContextoConsulta contexto,
        Func<Task<ResultadoConsulta<T>>> ejecutar, CancellationToken ct)
    {
        if (contexto is null || !contexto.EsValido)
            return ResultadoConsulta<T>.Fallo("consulta.identidad", "La consulta requiere una identidad autenticada y correlación válida.", TipoErrorConsulta.NoAutorizado);
        var resultado = "interrumpida";
        try
        {
            var respuesta = await ejecutar();
            resultado = respuesta.EsExitoso ? "Exitoso" : respuesta.Error!.Codigo;
            return respuesta;
        }
        finally
        {
            // La bitácora registra también fallos; nunca contiene access tokens ni datos de conexión.
            await bitacora.RegistrarAsync(new(contexto.Actor, contexto.CorrelationId, operacion, id, resultado, reloj.GetUtcNow()), CancellationToken.None);
        }
    }

    private static bool CabeceraValida(CabeceraOrden cabecera)
    {
        if (cabecera.Id == Guid.Empty || cabecera.ClienteId == Guid.Empty || cabecera.VehiculoId == Guid.Empty
            || cabecera.Total < 0 || cabecera.Subtotal < 0 || cabecera.Impuesto < 0
            || cabecera.Creador is null || string.IsNullOrWhiteSpace(cabecera.Creador.Sujeto)
            || string.IsNullOrWhiteSpace(cabecera.Creador.Emisor) || !Enum.IsDefined(cabecera.Estado)) return false;
        try { return cabecera.Total == checked(cabecera.Subtotal + cabecera.Impuesto); }
        catch (OverflowException) { return false; }
    }
    private static ResultadoConsulta<T> Invalido<T>() => ResultadoConsulta<T>.Fallo("orden.contrato",
        "El origen de órdenes devolvió datos inconsistentes.", TipoErrorConsulta.ContratoInvalido);
}
