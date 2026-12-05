using AutoTallerPro.Servicios.Domain.Resultados;
namespace AutoTallerPro.Servicios.Domain.Reservas;

// Contratos internos del participante: el adaptador P6 debe construirlos desde mensajes autenticados.
public sealed record ContextoReserva(Guid MessageId, Guid OrdenId, Guid ReservaId, Guid OperacionId,
    Guid CorrelationId, IdentidadAuditoria Actor, int Version = 1)
{
    public bool EsValido => MessageId != Guid.Empty && OrdenId != Guid.Empty && ReservaId != Guid.Empty
        && OperacionId != Guid.Empty && CorrelationId != Guid.Empty && Version == 1 && Actor is not null
        && !string.IsNullOrWhiteSpace(Actor.Sujeto) && Actor.Sujeto.Length <= 255
        && Actor.Emisor?.Length <= 512 && Uri.TryCreate(Actor.Emisor, UriKind.Absolute, out var emisor)
        && emisor.Scheme is "http" or "https";
}
public sealed record LineaSolicitudReserva(Guid ServicioId, int Cantidad);
public sealed record SolicitudReserva(ContextoReserva Contexto, IReadOnlyList<LineaSolicitudReserva> Servicios)
{
    public Resultado<bool> Validar()
    {
        if (Contexto is null || !Contexto.EsValido)
            return Resultado<bool>.Fallo("reserva.contexto", "La operación requiere identidad, versión e identificadores válidos.");
        if (Servicios is null || Servicios.Count == 0 || Servicios.Any(x => x is null || x.ServicioId == Guid.Empty || x.Cantidad <= 0))
            return Resultado<bool>.Fallo("reserva.cantidad", "Cada servicio debe tener identificador y cantidad positiva.");
        if (Servicios.Select(x => x.ServicioId).Distinct().Count() != Servicios.Count)
            return Resultado<bool>.Fallo("reserva.servicio_repetido", "Cada servicio debe aparecer una sola vez en la solicitud.");
        return Resultado<bool>.Exito(true);
    }
}
public enum EstadoReserva { Reservada, Liberada }
public sealed record CupoReservado(Guid ServicioId, int Cantidad);
public sealed record ComprobanteReserva(Guid OrdenId, Guid ReservaId, EstadoReserva Estado, IReadOnlyList<CupoReservado> Servicios);
public sealed record RespuestaReservaPersistida(bool EsExitoso, ComprobanteReserva? Valor, Error? Error)
{
    public static RespuestaReservaPersistida De(Resultado<ComprobanteReserva> resultado)
        => new(resultado.EsExitoso, resultado.EsExitoso ? resultado.Valor : null, resultado.Error);
    public Resultado<ComprobanteReserva> ComoResultado() => EsExitoso
        ? Resultado<ComprobanteReserva>.Exito(Valor!) : Resultado<ComprobanteReserva>.Fallo(Error!);
}
public sealed record ResultadoMensajeReserva(Guid EventoId, string Operacion, ContextoReserva Contexto,
    RespuestaReservaPersistida Resultado, DateTimeOffset FechaUtc);
