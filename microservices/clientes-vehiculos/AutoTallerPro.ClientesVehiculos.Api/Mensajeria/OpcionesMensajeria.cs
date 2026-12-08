namespace AutoTallerPro.ClientesVehiculos.Api.Mensajeria;

public sealed class OpcionesMensajeria
{
    public bool Habilitada { get; set; }
    public string Host { get; set; } = "127.0.0.1";
    public int Puerto { get; set; } = 5672;
    public string Usuario { get; set; } = "guest";
    public string Contrasena { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public string Exchange { get; set; } = "saga.autotaller";
    public string ColaClientes { get; set; } = "clientes.queue";
    public string ColaVehiculos { get; set; } = "clientes-vehiculos.queue";
    public const string RutaCliente = "cmd.clientes.validar";
    public const string RutaVehiculo = "cmd.vehiculos.validar";
    public const string RutaLegada = "cmd.clientes-vehiculos.validar";
}
