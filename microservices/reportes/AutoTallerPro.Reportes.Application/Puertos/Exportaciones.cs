using AutoTallerPro.ConsultasOrdenes.Application.Modelos;

namespace AutoTallerPro.Reportes.Application.Puertos;

public enum FormatoReporte { Pdf, Xlsx }

public sealed record DatosExportacion(FiltroReporte Filtro, string GeneradoPor, FormatoReporte Formato);

public interface IExportadorReportes
{
    byte[] Ordenes(IReadOnlyList<FilaReporteR2> filas, string criterio, bool descendente, DatosExportacion datos);
    byte[] Servicios(ReporteR3 reporte, DatosExportacion datos);
}
