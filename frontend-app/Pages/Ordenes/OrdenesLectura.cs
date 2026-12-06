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

    public static DateTimeOffset FechaBolivia(DateTimeOffset fecha) => fecha.ToOffset(TimeSpan.FromHours(-4));
    public static string Importe(decimal importe) => $"Bs. {importe.ToString("N2", CrearModel.Cultura)}";
}

public sealed record ActorOrdenLectura(string Emisor, string Sujeto);

public sealed record CabeceraOrdenLectura(Guid Id, Guid ClienteId, Guid VehiculoId, string? MecanicoId,
    DateTimeOffset FechaCreacion, decimal Subtotal, decimal Impuesto, decimal Total,
    [property: JsonRequired] EstadoOrden Estado, ActorOrdenLectura Creador, DateTimeOffset? FechaAnulacion, ActorOrdenLectura? Anulador);

public sealed record LineaOrdenLectura(Guid Id, Guid ServicioId, int Cantidad, decimal PrecioUnitarioCapturado, decimal ImporteCapturado);

public sealed record DetalleOrdenLectura(CabeceraOrdenLectura Cabecera, IReadOnlyList<LineaOrdenLectura> Lineas);

public sealed record OrdenMostrada(CabeceraOrdenLectura Cabecera, VehiculoCatalogo? Vehiculo, ClienteInput? Cliente, string? Mecanico);

public sealed record DetalleOrdenMostrado(OrdenMostrada Orden, IReadOnlyList<LineaOrdenLectura> Lineas,
    IReadOnlyDictionary<Guid, string> NombresServicios);
