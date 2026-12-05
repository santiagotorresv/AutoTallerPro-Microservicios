using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
namespace AutoTallerPro.ConsultasOrdenes.Application.Estrategias;

public sealed class OrdenPorTotal : IEstrategiaOrdenR2
{
    public string Criterio => "total";
    public IReadOnlyList<FilaReporteR2> Ordenar(IEnumerable<FilaReporteR2> filas, bool descendente)
        => (descendente ? filas.OrderByDescending(x => x.Total) : filas.OrderBy(x => x.Total))
            .ThenBy(x => x.OrdenId).ToArray();
}
