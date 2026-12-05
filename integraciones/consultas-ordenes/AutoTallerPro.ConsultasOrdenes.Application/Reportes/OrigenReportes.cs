using AutoTallerPro.ConsultasOrdenes.Application.Consultas;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Puertos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.ConsultasOrdenes.Application.Reportes;

public sealed record DatosReporte(IReadOnlyList<DetalleOrden> Ordenes,
    IReadOnlyDictionary<Guid, ServicioReporte> Servicios);

public sealed class OrigenReportes(ConsultaOrdenes consultas, ICatalogoServiciosConsulta catalogo)
{
    public async Task<ResultadoConsulta<DatosReporte>> ObtenerAsync(ContextoConsulta contexto, FiltroReporte filtro,
        bool soloConfirmadas, CancellationToken ct)
    {
        if (filtro is null || !filtro.EsValido)
            return ResultadoConsulta<DatosReporte>.Fallo("reporte.periodo", "La fecha final debe ser posterior a la inicial.");
        var cabeceras = await consultas.ListarAsync(contexto, ct);
        if (!cabeceras.EsExitoso) return ResultadoConsulta<DatosReporte>.Fallo(cabeceras.Error!);
        // Se consulta el catálogo incluso si no hay órdenes: un origen caído no aparenta un reporte vacío correcto.
        var datosCatalogo = await catalogo.ObtenerAsync(contexto, ct);
        if (!datosCatalogo.EsExitoso) return ResultadoConsulta<DatosReporte>.Fallo(datosCatalogo.Error!);
        var datos = datosCatalogo.Valor;
        if (datos is null || datos.Servicios is null || datos.Categorias is null || datos.Servicios.Any(x => x is null) || datos.Categorias.Any(x => x is null) || datos.Servicios.Select(x => x.Id).Distinct().Count() != datos.Servicios.Count
            || datos.Categorias.Select(x => x.Id).Distinct().Count() != datos.Categorias.Count)
            return Invalido();
        var categorias = datos.Categorias.ToDictionary(x => x.Id);
        var servicios = new Dictionary<Guid, ServicioReporte>();
        foreach (var servicio in datos.Servicios)
        {
            if (servicio.Id == Guid.Empty || string.IsNullOrWhiteSpace(servicio.Nombre)
                || !categorias.TryGetValue(servicio.CategoriaServicioId, out var categoria)
                || categoria.Id == Guid.Empty || string.IsNullOrWhiteSpace(categoria.Nombre)) return Invalido();
            servicios.Add(servicio.Id, new(servicio.Id, servicio.Nombre, categoria.Id, categoria.Nombre));
        }
        var ordenes = new List<DetalleOrden>();
        foreach (var cabecera in cabeceras.Valor.Where(x => filtro.Incluye(x.FechaCreacion)
            && (!soloConfirmadas || x.Estado == EstadoOrdenLectura.Confirmada)))
        {
            ct.ThrowIfCancellationRequested();
            var detalle = await consultas.ObtenerAsync(cabecera.Id, contexto, ct);
            if (!detalle.EsExitoso) return ResultadoConsulta<DatosReporte>.Fallo(detalle.Error!);
            // Evita mezclar un encabezado anterior con un detalle cambiado durante la consulta.
            if (detalle.Valor.Cabecera != cabecera)
                return ResultadoConsulta<DatosReporte>.Fallo("reporte.cambio_concurrente", "Las órdenes cambiaron durante la consulta. Actualice el reporte.", TipoErrorConsulta.NoDisponible);
            if (detalle.Valor.Lineas.Any(x => !servicios.ContainsKey(x.ServicioId))) return Invalido();
            ordenes.Add(detalle.Valor);
        }
        return ResultadoConsulta<DatosReporte>.Exito(new(ordenes, servicios));
    }
    private static ResultadoConsulta<DatosReporte> Invalido() => ResultadoConsulta<DatosReporte>.Fallo(
        "reporte.catalogo", "El catálogo no permite identificar todos los servicios y categorías del reporte.", TipoErrorConsulta.ContratoInvalido);
}
