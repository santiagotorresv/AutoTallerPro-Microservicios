using AutoTallerPro.ClientesVehiculos.Domain.Resultados;
namespace AutoTallerPro.ClientesVehiculos.Domain;
public sealed class Cliente
{
    public Guid Id { get; }
    public string Documento { get; }
    public string Nombre { get; }
    public string? Telefono { get; }
    public string? Correo { get; }
    public bool Activo { get; }
    public DateTimeOffset FechaRegistro { get; }
    public DateTimeOffset FechaActualizacion { get; }
    public IdentidadAuditoria? ActorRegistro { get; }
    public IdentidadAuditoria? ActorActualizacion { get; }
    public string? UsuarioRegistro { get; }
    public string? UsuarioActualizacion { get; }
    private Cliente(Guid id, string documento, string nombre, string? telefono, string? correo, bool activo, DateTimeOffset fechaRegistro, DateTimeOffset fechaActualizacion, string? usuarioRegistro, string? usuarioActualizacion, IdentidadAuditoria? actorRegistro, IdentidadAuditoria? actorActualizacion) { Id = id; Documento = documento; Nombre = nombre; Telefono = telefono; Correo = correo; Activo = activo; FechaRegistro = fechaRegistro; FechaActualizacion = fechaActualizacion; UsuarioRegistro = usuarioRegistro; UsuarioActualizacion = usuarioActualizacion; ActorRegistro = actorRegistro; ActorActualizacion = actorActualizacion; }
    public static Resultado<Cliente> Crear(Guid id, string documento, string nombre, string? telefono, string? correo, bool activo, DateTimeOffset? fechaRegistro = null, DateTimeOffset? fechaActualizacion = null, string? usuarioRegistro = null, string? usuarioActualizacion = null,
        IdentidadAuditoria? actorRegistro = null, IdentidadAuditoria? actorActualizacion = null)
    {
        if (id == Guid.Empty) return Resultado<Cliente>.Fallo("cliente.id", "El identificador del cliente no es válido.");
        var ciNit = documento?.Trim().ToUpperInvariant() ?? "";
        var nombreLimpio = nombre?.Trim();
        var celular = telefono?.Trim() ?? "";
        var correoLimpio = string.IsNullOrWhiteSpace(correo) ? null : correo.Trim();
        if (!Reglas.CiNit(ciNit)) return Resultado<Cliente>.Fallo("cliente.documento", "El CI/NIT debe tener entre 5 y 13 dígitos; el CI puede llevar complemento, por ejemplo 1234567-1A.");
        if (!Reglas.Texto(nombreLimpio, 150)) return Resultado<Cliente>.Fallo("cliente.nombre", "El nombre o razón social es obligatorio y admite hasta 150 caracteres.");
        if (celular.Length == 0) return Resultado<Cliente>.Fallo("cliente.telefono", "El celular es obligatorio.");
        if (!Reglas.Celular(celular)) return Resultado<Cliente>.Fallo("cliente.telefono", "El celular debe tener 8 dígitos y comenzar en 6 o 7.");
        if (!Reglas.Correo(correoLimpio)) return Resultado<Cliente>.Fallo("cliente.correo", "El correo electrónico no es válido.");
        return Resultado<Cliente>.Exito(new(id, ciNit, nombreLimpio!, celular, correoLimpio, activo, fechaRegistro ?? DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), fechaActualizacion ?? DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), usuarioRegistro, usuarioActualizacion, actorRegistro, actorActualizacion));
    }

    // Reconstruye un registro ya guardado; las reglas se aplican al crear o editar.
    public static Cliente Restaurar(Guid id, string documento, string nombre, string? telefono, string? correo, bool activo, DateTimeOffset fechaRegistro, DateTimeOffset fechaActualizacion, string? usuarioRegistro = null, string? usuarioActualizacion = null,
        IdentidadAuditoria? actorRegistro = null, IdentidadAuditoria? actorActualizacion = null)
        => new(id, documento, nombre, telefono, correo, activo, fechaRegistro, fechaActualizacion, usuarioRegistro, usuarioActualizacion, actorRegistro, actorActualizacion);
}
