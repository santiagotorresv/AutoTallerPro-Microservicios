using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
using AutoTallerPro.ConsultasOrdenes.Application.Resultados;
namespace AutoTallerPro.ConsultasOrdenes.Application.Estrategias;

public sealed class OrdenadorReporteR2(IEnumerable<IEstrategiaOrdenR2> estrategias)
{
    private readonly IReadOnlyDictionary<string, IEstrategiaOrdenR2> disponibles =
        estrategias.ToDictionary(x => x.Criterio, StringComparer.OrdinalIgnoreCase);

    public ResultadoConsulta<IReadOnlyList<FilaReporteR2>> Ordenar(IEnumerable<FilaReporteR2> filas, string criterio, bool descendente)
        => criterio is not null && disponibles.TryGetValue(criterio, out var estrategia)
            ? ResultadoConsulta<IReadOnlyList<FilaReporteR2>>.Exito(estrategia.Ordenar(filas, descendente))
            : ResultadoConsulta<IReadOnlyList<FilaReporteR2>>.Fallo("reporte.orden", "El criterio de ordenación no está disponible.");
}
