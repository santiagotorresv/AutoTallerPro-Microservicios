using AutoTallerPro.AnulacionOrdenes.Application.Resultados;
namespace AutoTallerPro.AnulacionOrdenes.Application.Modelos;

public enum EstadoOrden { Pendiente, Confirmada, Rechazada, Anulando, Anulada, Compensando }

public sealed record ActorAnulacion(string Emisor, string Sujeto)
{
    public bool EsValido => !string.IsNullOrWhiteSpace(Sujeto) && Sujeto.Length <= 255
        && Emisor?.Length <= 512 && Uri.TryCreate(Emisor, UriKind.Absolute, out var emisor) && emisor.Scheme is "http" or "https";
}

public sealed record OrdenAnulacion(Guid OrdenId, EstadoOrden Estado, string? CorrelationId = null, Guid? ReservaId = null, Guid? AsignacionId = null);

public sealed record SolicitudAnulacion(Guid OrdenId, ActorAnulacion Actor, string CorrelationId)
{
    public ResultadoAnulacion<bool> Validar()
    {
        if (OrdenId == Guid.Empty) return ResultadoAnulacion<bool>.Fallo("orden.id", "El identificador de la orden es obligatorio.");
        if (Actor is null || !Actor.EsValido) return ResultadoAnulacion<bool>.Fallo("orden.identidad", "Se requiere una identidad autenticada.", TipoErrorAnulacion.NoAutorizado);
        if (!Guid.TryParse(CorrelationId, out var correlacion) || correlacion == Guid.Empty)
            return ResultadoAnulacion<bool>.Fallo("orden.correlacion", "La correlación debe ser un UUID válido.");
        return ResultadoAnulacion<bool>.Exito(true);
    }
}

public sealed record SolicitudCompensacionAlta(Guid OrdenId, Guid? ReservaId, Guid? AsignacionId, ActorAnulacion Actor, string CorrelationId)
{
    public ResultadoAnulacion<bool> Validar()
    {
        if (OrdenId == Guid.Empty) return ResultadoAnulacion<bool>.Fallo("orden.id", "El identificador de la orden es obligatorio.");
        if (Actor is null || !Actor.EsValido) return ResultadoAnulacion<bool>.Fallo("orden.identidad", "Se requiere una identidad autenticada.", TipoErrorAnulacion.NoAutorizado);
        if (!Guid.TryParse(CorrelationId, out var correlacion) || correlacion == Guid.Empty)
            return ResultadoAnulacion<bool>.Fallo("orden.correlacion", "La correlación debe ser un UUID válido.");
        if (ReservaId == Guid.Empty || AsignacionId == Guid.Empty)
            return ResultadoAnulacion<bool>.Fallo("orden.compensacion", "Los identificadores de recursos deben ser UUID no vacíos.");
        return ResultadoAnulacion<bool>.Exito(true);
    }
}

public sealed record ResultadoAnulacionOrden(Guid OrdenId, EstadoOrden Estado, string CorrelationId, DateTimeOffset FechaUtc);
