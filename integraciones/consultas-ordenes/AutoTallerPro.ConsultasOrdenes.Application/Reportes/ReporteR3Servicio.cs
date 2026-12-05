using AutoTallerPro.ConsultasOrdenes.Application.Consultas;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.ConsultasOrdenes.Application.Reportes;

public sealed class ReporteR3Servicio(OrigenReportes origen, ConsultaOrdenes auditoria)
{
    public Task<ResultadoConsulta<ReporteR3>> GenerarAsync(ContextoConsulta contexto, FiltroReporte filtro, CancellationToken ct)
        => auditoria.AuditarAsync("GenerarR3", null, contexto, async () =>
        {
            var datos = await origen.ObtenerAsync(contexto, filtro, true, ct);
            if (!datos.EsExitoso) return ResultadoConsulta<ReporteR3>.Fallo(datos.Error!);
            try
            {
                var categorias = datos.Valor.Ordenes.SelectMany(x => x.Lineas)
                    .GroupBy(x => datos.Valor.Servicios[x.ServicioId].CategoriaId)
                    .Select(g => new CategoriaResumen(g.Key, datos.Valor.Servicios[g.First().ServicioId].Categoria,
                        g.Sum(x => (long)x.Cantidad), g.Sum(x => x.ImporteCapturado)))
                    .OrderBy(x => x.Categoria, StringComparer.Ordinal).ThenBy(x => x.CategoriaId).ToArray();
                var total = categorias.Sum(x => x.Importe);
                if (total != datos.Valor.Ordenes.Sum(x => x.Cabecera.Subtotal))
                    return ResultadoConsulta<ReporteR3>.Fallo("reporte.conciliacion", "El resumen no coincide con los importes de origen.", TipoErrorConsulta.ContratoInvalido);
                return ResultadoConsulta<ReporteR3>.Exito(new(categorias, total, datos.Valor.Ordenes.Count));
            }
            catch (OverflowException)
            {
                return ResultadoConsulta<ReporteR3>.Fallo("reporte.importe", "Los importes del reporte exceden el rango permitido.", TipoErrorConsulta.ContratoInvalido);
            }
        }, ct);
}
