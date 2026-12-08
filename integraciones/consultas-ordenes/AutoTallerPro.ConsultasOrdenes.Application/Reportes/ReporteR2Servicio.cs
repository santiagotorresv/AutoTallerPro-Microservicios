using AutoTallerPro.ConsultasOrdenes.Application.Consultas;
using AutoTallerPro.ConsultasOrdenes.Application.Estrategias;
using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.ConsultasOrdenes.Application.Reportes;

public sealed class ReporteR2Servicio(OrigenReportes origen, OrdenadorReporteR2 ordenador, ConsultaOrdenes auditoria)
{
    public Task<ResultadoConsulta<IReadOnlyList<FilaReporteR2>>> GenerarAsync(ContextoConsulta contexto,
        FiltroReporte filtro, string ordenar, bool descendente, CancellationToken ct)
        => auditoria.AuditarAsync("GenerarR2", null, contexto, async () =>
        {
            var criterio = ordenador.Ordenar([], ordenar, descendente);
            if (!criterio.EsExitoso) return criterio;
            var datos = await origen.ObtenerAsync(contexto, filtro, false, ct);
            if (!datos.EsExitoso) return ResultadoConsulta<IReadOnlyList<FilaReporteR2>>.Fallo(datos.Error!);
            var filas = datos.Valor.Select(x => new FilaReporteR2(x.Cabecera.Id, x.Cabecera.ClienteId,
                x.Cabecera.VehiculoId, x.Cabecera.FechaCreacion, x.Cabecera.Total, x.Cabecera.Estado,
                x.Lineas.Select(l => l.Servicio).Distinct().OrderBy(s => s.ServicioId).ToArray(), x.Cabecera.ClienteNombre, x.Cabecera.Placa));
            return ordenador.Ordenar(filas, ordenar, descendente);
        }, ct);
}
