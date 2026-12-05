using AutoTallerPro.ConsultasOrdenes.Application.Modelos;
namespace AutoTallerPro.ConsultasOrdenes.Application.Estrategias;

public interface IEstrategiaOrdenR2
{
    string Criterio { get; }
    IReadOnlyList<FilaReporteR2> Ordenar(IEnumerable<FilaReporteR2> filas, bool descendente);
}
