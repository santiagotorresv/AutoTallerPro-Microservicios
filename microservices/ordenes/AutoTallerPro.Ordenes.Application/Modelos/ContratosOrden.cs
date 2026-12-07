using AutoTallerPro.Ordenes.Domain;
namespace AutoTallerPro.Ordenes.Application.Modelos;

// Cuerpo de POST /api/ordenes-trabajo que envía el Frontend (P5).
public sealed record LineaAltaOrden(Guid ServicioId, int Cantidad);
public sealed record SolicitudAltaOrden(Guid ClienteId, Guid VehiculoId, string? MecanicoId, IReadOnlyList<LineaAltaOrden>? Lineas);
public sealed record RespuestaAltaOrden(Guid OrdenId, EstadoOrden Estado, bool EsNueva);

// Datos leídos de los catálogos de otros microservicios mediante el Gateway.
public sealed record ReferenciaCliente(string NombreCliente, string Placa);
public sealed record ServicioCatalogo(Guid Id, string Nombre, string? Categoria, decimal Precio, bool Activo);
public sealed record MecanicoCatalogo(string Id, string Nombre, bool Activo);

// Mensaje que se guarda en el outbox y se publica después en RabbitMQ.
public sealed record MensajeSaliente(Guid MessageId, string RoutingKey, Guid CorrelationId, string Cuerpo);

public sealed record RegistroBitacora(IdentidadAuditoria Actor, string Operacion, string Entidad, Guid? EntidadId,
    string Resultado, string? Codigo, string CorrelationId, DateTimeOffset Fecha);
