namespace AutoTallerPro.Servicios.Api.Mensajeria;

public sealed class OpcionesMensajeria
{
    public bool Habilitada { get; set; }
    public bool DeclararTopologia { get; set; } = true;
    public string Host { get; set; } = "127.0.0.1";
    public int Puerto { get; set; } = 5672;
    public string Usuario { get; set; } = "guest";
    public string Contrasena { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public string Exchange { get; set; } = "saga.autotaller";
    public string Cola { get; set; } = "servicios.queue";
    public string RoutingKeyReservar { get; set; } = "cmd.servicios.reservar";
    public string RoutingKeyLiberar { get; set; } = "cmp.servicios.liberar";
    public string RoutingKeyReservado { get; set; } = "evt.servicios.reservado";
    public string RoutingKeyRechazado { get; set; } = "evt.servicios.rechazado";
    public string RoutingKeyLiberado { get; set; } = "evt.servicios.liberado";
}
