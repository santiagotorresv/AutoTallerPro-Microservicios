using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
namespace AutoTallerPro.ConsultasOrdenes.Application.Estrategias;

public sealed class OrdenPorFecha : IEstrategiaOrdenR2
{
    public string Criterio => "fecha";
    public IReadOnlyList<FilaReporteR2> Ordenar(IEnumerable<FilaReporteR2> filas, bool descendente)
        => (descendente ? filas.OrderByDescending(x => x.Fecha) : filas.OrderBy(x => x.Fecha))
            .ThenBy(x => x.OrdenId).ToArray();
}
