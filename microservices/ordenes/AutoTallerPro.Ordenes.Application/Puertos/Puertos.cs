using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Domain;
using AutoTallerPro.Ordenes.Domain.Resultados;
namespace AutoTallerPro.Ordenes.Application.Puertos;

public interface IRepositorioOrdenes
{
    Task<OrdenTrabajo?> ObtenerAsync(Guid id, CancellationToken ct);
    Task<OrdenTrabajo?> ObtenerPorSolicitudAsync(Guid solicitudId, IdentidadAuditoria creador, CancellationToken ct);
    // Guarda la orden, su detalle, el primer comando y la bitácora en una sola transacción.
    Task<bool> CrearAsync(OrdenTrabajo orden, MensajeSaliente mensaje, RegistroBitacora registro, CancellationToken ct);
    Task<bool> MensajeProcesadoAsync(Guid eventoId, CancellationToken ct);
    // Aplica un cambio de la saga solo si la orden sigue como se leyó; registra el evento, los mensajes y la bitácora.
    Task<bool> GuardarCambioAsync(Guid eventoId, OrdenTrabajo orden, CambioSaga cambio, IReadOnlyList<MensajeSaliente> mensajes,
        RegistroBitacora registro, CancellationToken ct);
    // Reenvía comandos (reintentos y liberaciones de la anulación) y cuenta el intento.
    Task EncolarAsync(Guid ordenId, IReadOnlyList<MensajeSaliente> mensajes, RegistroBitacora registro, CancellationToken ct);
    Task<IReadOnlyList<OrdenTrabajo>> ListarEnCursoAsync(DateTimeOffset sinCambiosDesde, CancellationToken ct);
}

public interface ICatalogosOrden
{
    Task<Resultado<ReferenciaCliente>> ValidarReferenciaAsync(Guid clienteId, Guid vehiculoId, Guid correlacion, CancellationToken ct);
    Task<Resultado<ServicioCatalogo>> ObtenerServicioAsync(Guid servicioId, Guid correlacion, CancellationToken ct);
    Task<Resultado<MecanicoCatalogo>> ObtenerMecanicoAsync(string mecanicoId, Guid correlacion, CancellationToken ct);
}

public interface IBitacoraOrdenes
{
    Task RegistrarAsync(RegistroBitacora registro, CancellationToken ct);
}
