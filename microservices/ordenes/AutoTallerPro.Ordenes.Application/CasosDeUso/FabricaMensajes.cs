using System.Text.Json;
using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Domain;
namespace AutoTallerPro.Ordenes.Application.CasosDeUso;

// Arma los comandos y eventos de la saga con el formato que esperan Servicios (P2), Mecánicos (P3) y Reportes (P4).
public static class FabricaMensajes
{
    public const string ValidarClienteVehiculo = "cmd.clientes-vehiculos.validar";
    public const string ValidarCliente = "cmd.clientes.validar";
    public const string ValidarVehiculo = "cmd.vehiculos.validar";
    public const string ReservarServicios = "cmd.servicios.reservar";
    public const string LiberarServicios = "cmp.servicios.liberar";
    public const string AsignarMecanico = "cmd.mecanicos.asignar";
    public const string LiberarMecanico = "cmp.mecanicos.liberar";
    public const string OrdenConfirmada = "evt.ot.confirmada";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static MensajeSaliente Crear(AccionSaga accion, OrdenTrabajo orden, Guid correlacion, DateTimeOffset fecha) => accion switch
    {
        AccionSaga.ReservarServicios => Reservar(orden, correlacion),
        AccionSaga.ValidarVehiculo => ValidarReferencia(ValidarVehiculo, orden, correlacion),
        AccionSaga.AsignarMecanico => Mecanico(AsignarMecanico, orden, correlacion),
        AccionSaga.LiberarServicios => Servicios(LiberarServicios, orden, correlacion, incluirLineas: false),
        AccionSaga.LiberarMecanico => Mecanico(LiberarMecanico, orden, correlacion),
        _ => Confirmacion(orden, correlacion, fecha)
    };

    public static MensajeSaliente Reservar(OrdenTrabajo orden, Guid correlacion)
        => Servicios(ReservarServicios, orden, correlacion, incluirLineas: true);

    public static MensajeSaliente ValidarReferencia(string ruta, OrdenTrabajo orden, Guid correlacion)
    {
        var id = Guid.NewGuid();
        var actor = ActorDe(orden);
        return new(id, ruta, correlacion, JsonSerializer.Serialize(new
        {
            messageId = id, ordenId = orden.Id, clienteId = orden.ClienteId, vehiculoId = orden.VehiculoId,
            correlationId = correlacion, actor = new { emisor = actor.Emisor, sujeto = actor.Sujeto }, version = 1
        }, Json));
    }

    public static IdentidadAuditoria ActorDe(OrdenTrabajo orden)
        => orden.Estado == EstadoOrden.Anulando && orden.Anulador is not null ? orden.Anulador : orden.Creador;

    private static MensajeSaliente Servicios(string ruta, OrdenTrabajo orden, Guid correlacion, bool incluirLineas)
    {
        var id = Guid.NewGuid();
        var actor = ActorDe(orden);
        return new(id, ruta, correlacion, JsonSerializer.Serialize(new
        {
            messageId = id, ordenId = orden.Id, reservaId = orden.ReservaId, operacionId = Guid.NewGuid(),
            correlationId = correlacion, actor = new { emisor = actor.Emisor, sujeto = actor.Sujeto }, version = 1,
            servicios = incluirLineas ? orden.Lineas.Select(x => new { servicioId = x.ServicioId, cantidad = x.Cantidad }).ToArray() : []
        }, Json));
    }

    private static MensajeSaliente Mecanico(string ruta, OrdenTrabajo orden, Guid correlacion)
    {
        var id = Guid.NewGuid();
        var actor = ActorDe(orden);
        return new(id, ruta, correlacion, JsonSerializer.Serialize(new
        {
            messageId = id, ordenId = orden.Id, asignacionId = orden.AsignacionId, operacionId = Guid.NewGuid(),
            correlationId = correlacion, actor = new { emisor = actor.Emisor, sujeto = actor.Sujeto },
            mecanicoId = orden.MecanicoId, version = 1
        }, Json));
    }

    // Evento evt.ot.confirmada v1 del contrato de Reportes: con él se genera el comprobante R1.
    private static MensajeSaliente Confirmacion(OrdenTrabajo orden, Guid correlacion, DateTimeOffset fecha)
    {
        var id = Guid.NewGuid();
        return new(id, OrdenConfirmada, correlacion, JsonSerializer.Serialize(new
        {
            messageId = id, tipo = OrdenConfirmada, version = 1, ocurridoEn = fecha, correlationId = correlacion, ordenId = orden.Id,
            actor = new { emisor = orden.Creador.Emisor, sujeto = orden.Creador.Sujeto, nombre = orden.Creador.Nombre },
            datos = new
            {
                clienteNombre = orden.ClienteNombre, placa = orden.Placa, mecanicoNombre = orden.MecanicoNombre,
                fechaCreacion = orden.FechaCreacion, subtotal = orden.Subtotal, impuesto = orden.Impuesto, total = orden.Total,
                lineas = orden.Lineas.Select(x => new
                {
                    servicioId = x.ServicioId, nombre = x.ServicioNombre, categoria = x.Categoria, cantidad = x.Cantidad,
                    precioUnitario = x.PrecioUnitario, importe = x.Importe
                }).ToArray()
            }
        }, Json));
    }
}
