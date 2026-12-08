namespace AutoTallerPro.Ordenes.Domain;

// Los números coinciden con P3 (anulación) y P1 (lecturas); en HTTP viajan como texto.
public enum EstadoOrden { Pendiente, Confirmada, Rechazada, Anulando, Anulada, Compensando }
public enum PasoSaga { ReservarServicios, AsignarMecanico, Finalizada, LiberarRecursos, ValidarReferencia, ValidarCliente, ValidarVehiculo }
public enum Participante { Servicios, Mecanicos, ClientesVehiculos, Clientes, Vehiculos }
public enum OperacionPaso { Reservar, Asignar, Liberar, Validar }
public enum AccionSaga { AsignarMecanico, LiberarServicios, LiberarMecanico, PublicarConfirmacion, ReservarServicios, ValidarVehiculo }

// Respuesta de un participante, ya traducida desde RabbitMQ.
public sealed record ResultadoPaso(Participante Participante, OperacionPaso Operacion, Guid Referencia,
    bool Exitoso, string? Codigo = null, string? Mensaje = null);

// Cambio que la saga debe persistir junto con los mensajes de las acciones.
public sealed record CambioSaga(EstadoOrden Estado, PasoSaga Paso, bool ServiciosLiberados, bool MecanicoLiberado,
    IReadOnlyList<AccionSaga> Acciones, string Resultado, string? Motivo);
