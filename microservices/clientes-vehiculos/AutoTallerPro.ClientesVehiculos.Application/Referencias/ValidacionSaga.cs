using AutoTallerPro.ClientesVehiculos.Domain;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;

namespace AutoTallerPro.ClientesVehiculos.Application.Referencias;

public enum OperacionValidacion { Validar, ValidarCliente, ValidarVehiculo }

public sealed record SolicitudValidacionReferencia(Guid MessageId, Guid OrdenId, Guid ClienteId, Guid VehiculoId,
    Guid CorrelationId, IdentidadAuditoria Actor, int Version = 1)
{
    public bool EsValida => MessageId != Guid.Empty && OrdenId != Guid.Empty && ClienteId != Guid.Empty
        && VehiculoId != Guid.Empty && CorrelationId != Guid.Empty && Version == 1
        && Actor is { Emisor.Length: > 0 and <= 512, Sujeto.Length: > 0 and <= 255 }
        && !string.IsNullOrWhiteSpace(Actor.Emisor) && !string.IsNullOrWhiteSpace(Actor.Sujeto);
}

public sealed record ContextoValidacionReferencia(Guid OrdenId, Guid ValidacionId, Guid CorrelationId,
    IdentidadAuditoria Actor);
public sealed record ErrorValidacionReferencia(string Codigo, string Mensaje);
public sealed record RespuestaValidacionReferencia(bool EsExitoso, ErrorValidacionReferencia? Error);
public sealed record EventoValidacionReferencia(Guid EventoId, string Operacion, ContextoValidacionReferencia Contexto,
    RespuestaValidacionReferencia Resultado, DateTimeOffset OcurridoEn, int Version = 1)
{
    public string Ruta
    {
        get
        {
            var participante = Operacion switch
            {
                nameof(OperacionValidacion.ValidarCliente) => "clientes",
                nameof(OperacionValidacion.ValidarVehiculo) => "vehiculos",
                _ => "clientes-vehiculos"
            };
            return $"evt.{participante}.{(Resultado.EsExitoso ? "validado" : "rechazado")}";
        }
    }
}

public sealed record ValidacionReferenciaPersistida(string Huella, EventoValidacionReferencia Evento);
public sealed record PublicacionReferencia(Guid MessageId, Guid Arrendamiento, EventoValidacionReferencia Evento);

public interface IValidacionesReferencia
{
    Task<ValidacionReferenciaPersistida?> ObtenerAsync(Guid messageId, CancellationToken ct);
    Task<Resultado<EventoValidacionReferencia>> GuardarAsync(SolicitudValidacionReferencia solicitud, string huella,
        EventoValidacionReferencia evento, CancellationToken ct);
    Task<IReadOnlyList<PublicacionReferencia>> ReclamarAsync(DateTimeOffset ahora, CancellationToken ct);
    Task ConfirmarAsync(PublicacionReferencia publicacion, DateTimeOffset ahora, CancellationToken ct);
    Task ReintentarAsync(PublicacionReferencia publicacion, DateTimeOffset ahora, CancellationToken ct);
}
