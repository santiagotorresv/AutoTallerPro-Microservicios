using System.Text.Json;
using System.Text.Json.Serialization;
using AutoTallerPro.Frontend.GrupoUno;

namespace AutoTallerPro.Frontend.Pages.Ordenes;

[JsonConverter(typeof(EstadoOrdenJson))]
public enum EstadoOrden
{
    Pendiente, Confirmada, Rechazada, Anulando, Anulada, Compensando, Desconocido
}

internal sealed class EstadoOrdenJson : JsonConverter<EstadoOrden>
{
    public override EstadoOrden Read(ref Utf8JsonReader lector, Type tipo, JsonSerializerOptions opciones)
    {
        if (lector.TokenType == JsonTokenType.String)
        {
            var nombre = lector.GetString();
            return Enum.GetNames<EstadoOrden>().Contains(nombre, StringComparer.OrdinalIgnoreCase)
                ? Enum.Parse<EstadoOrden>(nombre!, ignoreCase: true) : EstadoOrden.Desconocido;
        }

        if (lector.TokenType == JsonTokenType.Number && lector.TryGetInt32(out var numero) && numero is >= 0 and <= 4)
            return (EstadoOrden)numero;

        lector.Skip();
        return EstadoOrden.Desconocido;
    }

    public override void Write(Utf8JsonWriter escritor, EstadoOrden valor, JsonSerializerOptions opciones)
        => escritor.WriteStringValue(valor.ToString());
}

public static class PresentacionOrden
{
    public static (string Texto, string Clase) Estado(EstadoOrden estado) => estado switch
    {
        EstadoOrden.Pendiente => ("Pendiente", "ordenes-estado-pendiente"),
        EstadoOrden.Confirmada => ("Confirmada", "ordenes-estado-activa"),
        EstadoOrden.Compensando => ("Compensando", "ordenes-estado-pendiente"),
        EstadoOrden.Rechazada => ("Rechazada", "ordenes-estado-anulada"),
        EstadoOrden.Anulando => ("Anulando", "ordenes-estado-pendiente"),
        EstadoOrden.Anulada => ("Anulada", "ordenes-estado-anulada"),
        _ => ("Estado no reconocido", "")
    };

    // Explica al usuario por qué la Saga rechazó la orden.
    public static string? MotivoRechazo(string? codigo) => codigo switch
    {
        null or "" => null,
        "mecanico.ocupado" => "El mecánico elegido ya tiene otra orden activa. Registra la orden nuevamente con otro mecánico.",
        "reserva.sin_cupo" => "No hay cupos suficientes para alguno de los servicios elegidos.",
        "saga.tiempo_agotado" => "Un servicio participante no respondió a tiempo. Los recursos reservados se liberaron.",
        _ when codigo.StartsWith("mecanico.") => "El mecánico elegido no está disponible.",
        _ when codigo.StartsWith("reserva.") => "No se pudieron reservar los servicios elegidos.",
        _ when codigo.StartsWith("cliente.") || codigo.StartsWith("vehiculo.") || codigo.StartsWith("referencia.")
            => "El cliente o el vehículo no están activos o no se relacionan entre sí.",
        _ => "Uno de los servicios participantes rechazó la orden."
    };

    public static DateTimeOffset FechaBolivia(DateTimeOffset fecha) => fecha.ToOffset(TimeSpan.FromHours(-4));
    public static string Importe(decimal importe) => $"Bs. {importe.ToString("N2", CrearModel.Cultura)}";
}

public sealed record ActorOrdenLectura(string Emisor, string Sujeto, string? Nombre = null);

public sealed record CabeceraOrdenLectura(Guid Id, Guid ClienteId, Guid VehiculoId, string? MecanicoId,
    DateTimeOffset FechaCreacion, decimal Subtotal, decimal Impuesto, decimal Total,
    [property: JsonRequired] EstadoOrden Estado, ActorOrdenLectura Creador, DateTimeOffset? FechaAnulacion, ActorOrdenLectura? Anulador,
    string? ClienteNombre = null, string? Placa = null, string? MecanicoNombre = null, string? Motivo = null);

public sealed record LineaOrdenLectura(Guid Id, Guid ServicioId, int Cantidad, decimal PrecioUnitarioCapturado, decimal ImporteCapturado);

public sealed record DetalleOrdenLectura(CabeceraOrdenLectura Cabecera, IReadOnlyList<LineaOrdenLectura> Lineas);

public sealed record OrdenMostrada(CabeceraOrdenLectura Cabecera, VehiculoCatalogo? Vehiculo, ClienteInput? Cliente, string? Mecanico);

public sealed record DetalleOrdenMostrado(OrdenMostrada Orden, IReadOnlyList<LineaOrdenLectura> Lineas,
    IReadOnlyDictionary<Guid, string> NombresServicios);
