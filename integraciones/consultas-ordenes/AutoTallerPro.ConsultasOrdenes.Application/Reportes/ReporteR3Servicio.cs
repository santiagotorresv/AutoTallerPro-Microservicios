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
                var categorias = datos.Valor.SelectMany(x => x.Lineas)
                    .GroupBy(x => x.Servicio.Categoria, StringComparer.Ordinal)
                    .Select(Resumir)
                    .OrderBy(x => x.Categoria, StringComparer.Ordinal).ToArray();
                var total = categorias.Sum(x => x.Importe);
                if (total != datos.Valor.Sum(x => x.Cabecera.Subtotal))
                    return ResultadoConsulta<ReporteR3>.Fallo("reporte.conciliacion", "El resumen no coincide con los importes de origen.", TipoErrorConsulta.ContratoInvalido);
                return ResultadoConsulta<ReporteR3>.Exito(new(categorias, total, datos.Valor.Count));
            }
            catch (OverflowException)
            {
                return ResultadoConsulta<ReporteR3>.Fallo("reporte.importe", "Los importes del reporte exceden el rango permitido.", TipoErrorConsulta.ContratoInvalido);
            }
        }, ct);

    private static CategoriaResumen Resumir(IGrouping<string, LineaReporte> grupo)
    {
        var ids = grupo.Select(x => x.Servicio.CategoriaId).Where(x => x != Guid.Empty).Distinct().Take(2).ToArray();
        return new(ids.Length == 1 ? ids[0] : Guid.Empty, grupo.Key,
            grupo.Sum(x => (long)x.Captura.Cantidad), grupo.Sum(x => x.Captura.ImporteCapturado));
    }
}
