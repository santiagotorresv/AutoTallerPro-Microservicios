namespace AutoTallerPro.ClientesVehiculos.Application;
public sealed record DatosCliente(string Documento, string Nombre, string? Telefono, string? Correo, bool Activo = true, string? Nombres = null, string? PrimerApellido = null, string? SegundoApellido = null);
public sealed record DatosVehiculo(Guid ClienteId, string Placa, string Marca, string Modelo, int? Anio = null, string? Color = null, bool Activo = true, bool EsPlacaExtranjera = false, int? Kilometraje = null, string? Observaciones = null);
