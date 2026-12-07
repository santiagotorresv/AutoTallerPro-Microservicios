using AutoTallerPro.Reportes.Application.Modelos;
using AutoTallerPro.Reportes.Domain;

namespace AutoTallerPro.Reportes.Application.Puertos;

public interface IComprobantes
{
    Task<ComprobanteOrden?> ObtenerAsync(Guid ordenId, CancellationToken ct);
    Task GuardarPendienteAsync(Guid ordenId, ActorReporte actor, Guid correlacion, CancellationToken ct);
    Task GuardarGeneradoAsync(ComprobanteOrden comprobante, CancellationToken ct);
    Task MarcarFallidoAsync(Guid ordenId, string error, CancellationToken ct);
}

public interface IGeneradorComprobante
{
    byte[] Generar(DatosComprobante datos);
}

public interface IBitacoraReportes
{
    Task RegistrarAsync(RegistroAuditoriaReporte registro, CancellationToken ct);
}

public enum ResultadoInbox
{
    Nuevo,
    Duplicado,
    Conflicto,
    Ocupado
}

public interface IInboxEventos
{
    Task<ResultadoInbox> RegistrarAsync(Guid messageId, string huella, Guid ordenId, CancellationToken ct);
    Task MarcarProcesadoAsync(Guid messageId, CancellationToken ct);
    Task MarcarFallidoAsync(Guid messageId, string error, CancellationToken ct);
}

public interface IProcesadorConfirmacion
{
    Task ProcesarAsync(EventoConfirmacionOrden evento, CancellationToken ct);
}
