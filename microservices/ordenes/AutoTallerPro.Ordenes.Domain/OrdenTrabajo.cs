using System.Text.RegularExpressions;
using AutoTallerPro.Ordenes.Domain.Resultados;
namespace AutoTallerPro.Ordenes.Domain;

// Línea de la relación muchos a muchos Orden–Servicio, con el precio capturado al crear la orden.
public sealed record DetalleOrdenTrabajo(Guid Id, Guid ServicioId, string ServicioNombre, string? Categoria,
    int Cantidad, decimal PrecioUnitario, decimal? ImporteCapturado = null)
{
    public decimal Importe => ImporteCapturado ?? PrecioUnitario * Cantidad;
}

public sealed record TotalesOrdenTrabajo(decimal Subtotal, decimal Impuesto, decimal Total);

public sealed class OrdenTrabajo
{
    public const int MaximoLineas = 20;
    public const int MaximaCantidad = 10;

    public Guid Id { get; }
    public Guid SolicitudId { get; }
    public Guid ClienteId { get; }
    public string ClienteNombre { get; }
    public Guid VehiculoId { get; }
    public string Placa { get; }
    public string MecanicoId { get; }
    public string MecanicoNombre { get; }
    public IReadOnlyList<DetalleOrdenTrabajo> Lineas { get; }
    private readonly TotalesOrdenTrabajo? totalesCapturados;
    public decimal Subtotal => totalesCapturados?.Subtotal ?? Lineas.Sum(x => x.Importe);
    public decimal Impuesto => totalesCapturados?.Impuesto ?? 0m;
    public decimal Total => totalesCapturados?.Total ?? Subtotal + Impuesto;
    public EstadoOrden Estado { get; }
    public PasoSaga Paso { get; }
    public string? Motivo { get; }
    public Guid ReservaId { get; }
    public Guid AsignacionId { get; }
    public bool ServiciosLiberados { get; }
    public bool MecanicoLiberado { get; }
    public Guid CorrelationId { get; }
    public IdentidadAuditoria Creador { get; }
    public DateTimeOffset FechaCreacion { get; }
    public DateTimeOffset FechaActualizacion { get; }
    public IdentidadAuditoria? Anulador { get; }
    public DateTimeOffset? FechaAnulacion { get; }
    public int Reintentos { get; }

    private OrdenTrabajo(Guid id, Guid solicitudId, Guid clienteId, string clienteNombre, Guid vehiculoId, string placa,
        string mecanicoId, string mecanicoNombre, IReadOnlyList<DetalleOrdenTrabajo> lineas, EstadoOrden estado, PasoSaga paso,
        string? motivo, Guid reservaId, Guid asignacionId, bool serviciosLiberados, bool mecanicoLiberado, Guid correlationId,
        IdentidadAuditoria creador, DateTimeOffset fechaCreacion, DateTimeOffset fechaActualizacion,
        IdentidadAuditoria? anulador, DateTimeOffset? fechaAnulacion, int reintentos, TotalesOrdenTrabajo? totalesCapturados = null)
    {
        Id = id; SolicitudId = solicitudId; ClienteId = clienteId; ClienteNombre = clienteNombre; VehiculoId = vehiculoId;
        Placa = placa; MecanicoId = mecanicoId; MecanicoNombre = mecanicoNombre; Lineas = lineas; Estado = estado; Paso = paso;
        Motivo = motivo; ReservaId = reservaId; AsignacionId = asignacionId; ServiciosLiberados = serviciosLiberados;
        MecanicoLiberado = mecanicoLiberado; CorrelationId = correlationId; Creador = creador; FechaCreacion = fechaCreacion;
        FechaActualizacion = fechaActualizacion; Anulador = anulador; FechaAnulacion = fechaAnulacion; Reintentos = reintentos;
        this.totalesCapturados = totalesCapturados;
    }

    public static bool MecanicoIdValido(string? id) => id is not null && Regex.IsMatch(id, "^[a-fA-F0-9]{24}$");

    // La validación asíncrona de la referencia precede al consumo de recursos.
    public static Resultado<OrdenTrabajo> Crear(Guid solicitudId, Guid clienteId, string clienteNombre, Guid vehiculoId, string placa,
        string mecanicoId, string mecanicoNombre, IReadOnlyList<DetalleOrdenTrabajo> lineas, IdentidadAuditoria creador, DateTimeOffset fecha)
    {
        if (solicitudId == Guid.Empty || clienteId == Guid.Empty || vehiculoId == Guid.Empty)
            return Resultado<OrdenTrabajo>.Fallo("orden.referencia", "El cliente y el vehículo son obligatorios.");
        if (!MecanicoIdValido(mecanicoId))
            return Resultado<OrdenTrabajo>.Fallo("orden.mecanico", "Seleccione un mecánico válido.");
        if (creador is null || !creador.EsValida)
            return Resultado<OrdenTrabajo>.Fallo("orden.identidad", "Se requiere una identidad autenticada.");
        var validacion = ValidarLineas(lineas);
        if (!validacion.EsExitoso) return Resultado<OrdenTrabajo>.Fallo(validacion.Error!);
        if (lineas.Any(x => x.PrecioUnitario <= 0))
            return Resultado<OrdenTrabajo>.Fallo("orden.precio", "Todos los servicios deben tener un precio mayor a cero.");
        return Resultado<OrdenTrabajo>.Exito(new(Guid.NewGuid(), solicitudId, clienteId, clienteNombre.Trim(), vehiculoId, placa.Trim(),
            mecanicoId.Trim().ToLowerInvariant(), mecanicoNombre.Trim(), lineas, EstadoOrden.Pendiente, PasoSaga.ValidarCliente,
            null, Guid.NewGuid(), Guid.NewGuid(), false, false, solicitudId, creador, fecha, fecha, null, null, 0));
    }

    public static Resultado<bool> ValidarLineas(IReadOnlyList<(Guid ServicioId, int Cantidad)> lineas)
    {
        if (lineas is null || lineas.Count == 0)
            return Resultado<bool>.Fallo("orden.lineas", "Agregue al menos un servicio a la orden.");
        if (lineas.Count > MaximoLineas)
            return Resultado<bool>.Fallo("orden.lineas", $"La orden admite hasta {MaximoLineas} servicios.");
        if (lineas.Any(x => x.ServicioId == Guid.Empty))
            return Resultado<bool>.Fallo("orden.servicio", "Todos los servicios deben tener un identificador válido.");
        if (lineas.Any(x => x.Cantidad < 1 || x.Cantidad > MaximaCantidad))
            return Resultado<bool>.Fallo("orden.cantidad", $"La cantidad de cada servicio debe estar entre 1 y {MaximaCantidad}.");
        if (lineas.Select(x => x.ServicioId).Distinct().Count() != lineas.Count)
            return Resultado<bool>.Fallo("orden.servicio_repetido", "Cada servicio debe aparecer una sola vez en la orden.");
        return Resultado<bool>.Exito(true);
    }

    private static Resultado<bool> ValidarLineas(IReadOnlyList<DetalleOrdenTrabajo> lineas)
        => ValidarLineas(lineas?.Select(x => (x.ServicioId, x.Cantidad)).ToList() ?? []);

    // Reconstruye una orden guardada; las reglas se aplican al crearla.
    public static OrdenTrabajo Restaurar(Guid id, Guid solicitudId, Guid clienteId, string clienteNombre, Guid vehiculoId, string placa,
        string mecanicoId, string mecanicoNombre, IReadOnlyList<DetalleOrdenTrabajo> lineas, EstadoOrden estado, PasoSaga paso,
        string? motivo, Guid reservaId, Guid asignacionId, bool serviciosLiberados, bool mecanicoLiberado, Guid correlationId,
        IdentidadAuditoria creador, DateTimeOffset fechaCreacion, DateTimeOffset fechaActualizacion,
        IdentidadAuditoria? anulador = null, DateTimeOffset? fechaAnulacion = null, int reintentos = 0,
        TotalesOrdenTrabajo? totalesCapturados = null)
        => new(id, solicitudId, clienteId, clienteNombre, vehiculoId, placa, mecanicoId, mecanicoNombre, lineas, estado, paso, motivo,
            reservaId, asignacionId, serviciosLiberados, mecanicoLiberado, correlationId, creador, fechaCreacion, fechaActualizacion,
            anulador, fechaAnulacion, reintentos, totalesCapturados);

    // Máquina de estados de la saga. Devuelve null cuando la respuesta no corresponde al paso actual
    // (duplicada, tardía o de otra reserva) y debe ignorarse sin cambiar la orden.
    public CambioSaga? Aplicar(ResultadoPaso paso)
    {
        var referencia = paso.Participante switch
        {
            Participante.ClientesVehiculos or Participante.Clientes or Participante.Vehiculos => Id,
            Participante.Servicios => ReservaId,
            _ => AsignacionId
        };
        if (paso.Referencia != referencia) return null;

        return (paso.Participante, paso.Operacion) switch
        {
            (Participante.Clientes or Participante.Vehiculos or Participante.ClientesVehiculos, OperacionPaso.Validar) => ValidarReferencia(paso),
            (Participante.Servicios, OperacionPaso.Reservar) => ServiciosReservados(paso),
            (Participante.Mecanicos, OperacionPaso.Asignar) => MecanicoAsignado(paso),
            (Participante.Servicios or Participante.Mecanicos, OperacionPaso.Liberar) => RecursoLiberado(paso),
            _ => null
        };
    }

    private CambioSaga? ValidarReferencia(ResultadoPaso paso)
    {
        if (Estado != EstadoOrden.Pendiente) return null;
        return (Paso, paso.Participante, paso.Exitoso) switch
        {
            (PasoSaga.ValidarCliente, Participante.Clientes, true)
                => Cambio(EstadoOrden.Pendiente, PasoSaga.ValidarVehiculo, [AccionSaga.ValidarVehiculo], "ClienteValidado"),
            (PasoSaga.ValidarVehiculo, Participante.Vehiculos, true)
                => Cambio(EstadoOrden.Pendiente, PasoSaga.ReservarServicios, [AccionSaga.ReservarServicios], "VehiculoValidado"),
            (PasoSaga.ValidarReferencia, Participante.ClientesVehiculos, true)
                => Cambio(EstadoOrden.Pendiente, PasoSaga.ReservarServicios, [AccionSaga.ReservarServicios], "ReferenciaValidada"),
            (PasoSaga.ValidarCliente, Participante.Clientes, false)
                or (PasoSaga.ValidarVehiculo, Participante.Vehiculos, false)
                or (PasoSaga.ValidarReferencia, Participante.ClientesVehiculos, false)
                => Cambio(EstadoOrden.Rechazada, PasoSaga.Finalizada, [], "ReferenciaRechazada", MotivoDe(paso)),
            _ => null
        };
    }

    private CambioSaga? ServiciosReservados(ResultadoPaso paso)
    {
        if (Estado != EstadoOrden.Pendiente || Paso != PasoSaga.ReservarServicios) return null;
        return paso.Exitoso
            ? Cambio(EstadoOrden.Pendiente, PasoSaga.AsignarMecanico, [AccionSaga.AsignarMecanico], "ServiciosReservados")
            : Cambio(EstadoOrden.Rechazada, PasoSaga.Finalizada, [], "ServiciosRechazados", MotivoDe(paso));
    }

    private CambioSaga? MecanicoAsignado(ResultadoPaso paso)
    {
        if (Estado != EstadoOrden.Pendiente || Paso != PasoSaga.AsignarMecanico) return null;
        return paso.Exitoso
            ? Cambio(EstadoOrden.Confirmada, PasoSaga.Finalizada, [AccionSaga.PublicarConfirmacion], "MecanicoAsignado")
            : Cambio(EstadoOrden.Compensando, PasoSaga.LiberarRecursos, [AccionSaga.LiberarServicios, AccionSaga.LiberarMecanico],
                "MecanicoRechazado", MotivoDe(paso));
    }

    // Compensación del alta o anulación: la orden se cierra cuando los dos participantes confirman la liberación.
    private CambioSaga? RecursoLiberado(ResultadoPaso paso)
    {
        if (Estado is not (EstadoOrden.Compensando or EstadoOrden.Anulando) || !paso.Exitoso) return null;
        var servicios = ServiciosLiberados || paso.Participante == Participante.Servicios;
        var mecanico = MecanicoLiberado || paso.Participante == Participante.Mecanicos;
        if (servicios == ServiciosLiberados && mecanico == MecanicoLiberado) return null;
        var final = Estado == EstadoOrden.Compensando ? EstadoOrden.Rechazada : EstadoOrden.Anulada;
        var estado = servicios && mecanico ? final : Estado;
        var resultado = paso.Participante == Participante.Servicios ? "ServiciosLiberados" : "MecanicoLiberado";
        return new(estado, estado == final ? PasoSaga.Finalizada : PasoSaga.LiberarRecursos, servicios, mecanico, [],
            estado == final ? $"{resultado}:{estado}" : resultado, Motivo);
    }

    // Timeout de la saga: si un participante no responde tras varios reintentos, se compensa lo que pudo aplicarse.
    public CambioSaga? AgotarTiempo() => Estado != EstadoOrden.Pendiente ? null
        : Paso is PasoSaga.ValidarReferencia or PasoSaga.ValidarCliente or PasoSaga.ValidarVehiculo
            ? Cambio(EstadoOrden.Rechazada, PasoSaga.Finalizada, [], "TiempoAgotado", "saga.tiempo_agotado")
            : Cambio(EstadoOrden.Compensando, PasoSaga.LiberarRecursos, [AccionSaga.LiberarServicios, AccionSaga.LiberarMecanico],
                "TiempoAgotado", "saga.tiempo_agotado");

    private CambioSaga Cambio(EstadoOrden estado, PasoSaga paso, IReadOnlyList<AccionSaga> acciones, string resultado, string? motivo = null)
        => new(estado, paso, ServiciosLiberados, MecanicoLiberado, acciones, resultado, motivo ?? Motivo);

    private static string MotivoDe(ResultadoPaso paso) => paso.Codigo ?? "participante.rechazo";
}
