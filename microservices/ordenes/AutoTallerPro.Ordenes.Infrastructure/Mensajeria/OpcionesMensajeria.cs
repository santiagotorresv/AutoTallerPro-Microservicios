namespace AutoTallerPro.Ordenes.Infrastructure.Mensajeria;

public sealed class OpcionesMensajeria
{
    public bool Habilitada { get; set; }
    public string Host { get; set; } = "127.0.0.1";
    public int Puerto { get; set; } = 5672;
    public string Usuario { get; set; } = "guest";
    public string Contrasena { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public string Exchange { get; set; } = "saga.autotaller";
    public string Cola { get; set; } = "ordenes.queue";
    public string RoutingKeyClientesVehiculos { get; set; } = "evt.clientes-vehiculos.*";
    public string RoutingKeyClientes { get; set; } = "evt.clientes.*";
    public string RoutingKeyVehiculos { get; set; } = "evt.vehiculos.*";
    public string RoutingKeyServicios { get; set; } = "evt.servicios.*";
    public string RoutingKeyMecanicos { get; set; } = "evt.mecanicos.*";
}
