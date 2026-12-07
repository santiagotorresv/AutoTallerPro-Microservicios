namespace AutoTallerPro.Mecanicos.Api.Mensajeria;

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
    public string Cola { get; set; } = "mecanicos.queue";
    public string RoutingKeyAsignar { get; set; } = "cmd.mecanicos.asignar";
    public string RoutingKeyLiberar { get; set; } = "cmp.mecanicos.liberar";
    public string RoutingKeyAsignado { get; set; } = "evt.mecanicos.asignado";
    public string RoutingKeyRechazado { get; set; } = "evt.mecanicos.rechazado";
    public string RoutingKeyLiberado { get; set; } = "evt.mecanicos.liberado";
}
