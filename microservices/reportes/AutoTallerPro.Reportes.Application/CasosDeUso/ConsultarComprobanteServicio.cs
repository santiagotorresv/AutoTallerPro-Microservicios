using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Domain;

namespace AutoTallerPro.Reportes.Application.CasosDeUso;

public enum EstadoConsultaComprobante
{
    Generado,
    Pendiente,
    Inexistente
}

public sealed record ResultadoComprobante(EstadoConsultaComprobante Estado, byte[]? Pdf);

public sealed class ConsultarComprobanteServicio(IComprobantes comprobantes, IBitacoraReportes bitacora, TimeProvider reloj)
{
    public async Task<ResultadoComprobante> ObtenerAsync(Guid ordenId, ActorReporte actor, Guid correlacion,
        CancellationToken ct)
    {
        var comprobante = await comprobantes.ObtenerAsync(ordenId, ct);
        var estado = comprobante switch
        {
            null => EstadoConsultaComprobante.Inexistente,
            { Estado: EstadoComprobante.Generado, Pdf: { Length: > 0 } } => EstadoConsultaComprobante.Generado,
            _ => EstadoConsultaComprobante.Pendiente
        };

        await bitacora.RegistrarAsync(new RegistroAuditoriaReporte(actor, "ConsultarR1", "ComprobanteOrden",
            ordenId, reloj.GetUtcNow(), estado.ToString(), null, correlacion), ct);

        return new ResultadoComprobante(estado, estado == EstadoConsultaComprobante.Generado ? comprobante!.Pdf : null);
    }
}
