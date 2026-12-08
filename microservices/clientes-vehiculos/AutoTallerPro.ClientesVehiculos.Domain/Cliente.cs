using AutoTallerPro.ClientesVehiculos.Domain.Resultados;
namespace AutoTallerPro.ClientesVehiculos.Domain;
public sealed class Cliente
{
    public Guid Id { get; }
    public string Documento { get; }
    public string Nombre { get; }
    public string? Nombres { get; }
    public string? PrimerApellido { get; }
    public string? SegundoApellido { get; }
    public string? Telefono { get; }
    public string? Correo { get; }
    public bool Activo { get; }
    public DateTimeOffset FechaRegistro { get; }
    public DateTimeOffset FechaActualizacion { get; }
    public IdentidadAuditoria? ActorRegistro { get; }
    public IdentidadAuditoria? ActorActualizacion { get; }
    public string? UsuarioRegistro { get; }
    public string? UsuarioActualizacion { get; }
    private Cliente(Guid id, string documento, string nombre, string? telefono, string? correo, bool activo, DateTimeOffset fechaRegistro, DateTimeOffset fechaActualizacion, string? usuarioRegistro, string? usuarioActualizacion, IdentidadAuditoria? actorRegistro, IdentidadAuditoria? actorActualizacion, string? nombres, string? primerApellido, string? segundoApellido) { Nombres = nombres; PrimerApellido = primerApellido; SegundoApellido = segundoApellido; Id = id; Documento = documento; Nombre = nombre; Telefono = telefono; Correo = correo; Activo = activo; FechaRegistro = fechaRegistro; FechaActualizacion = fechaActualizacion; UsuarioRegistro = usuarioRegistro; UsuarioActualizacion = usuarioActualizacion; ActorRegistro = actorRegistro; ActorActualizacion = actorActualizacion; }
    public static Resultado<Cliente> Crear(Guid id, string documento, string nombre, string? telefono, string? correo, bool activo, DateTimeOffset? fechaRegistro = null, DateTimeOffset? fechaActualizacion = null, string? usuarioRegistro = null, string? usuarioActualizacion = null,
        IdentidadAuditoria? actorRegistro = null, IdentidadAuditoria? actorActualizacion = null, string? nombres = null, string? primerApellido = null, string? segundoApellido = null)
    {
        if (id == Guid.Empty) return Resultado<Cliente>.Fallo("cliente.id", "El identificador del cliente no es válido.");
        var ciNit = documento?.Trim().ToUpperInvariant() ?? "";
        var nombreLimpio = nombre?.Trim();
        var identidadSeparada = nombres is not null || primerApellido is not null || segundoApellido is not null;
        if (identidadSeparada)
        {
            nombres = nombres is null ? null : NormalizarNombre(nombres);
            primerApellido = primerApellido is null ? null : NormalizarNombre(primerApellido);
            segundoApellido = segundoApellido is null ? null : NormalizarNombre(segundoApellido);
            foreach (var (campo, valor) in new[] { ("nombres", nombres), ("primer_apellido", primerApellido) })
                if (string.IsNullOrWhiteSpace(valor) || valor.Trim().Length > 100 || !valor.Trim().All(c => char.IsLetter(c) || c == ' '))
                    return Resultado<Cliente>.Fallo("cliente." + campo, "Los nombres y el primer apellido son obligatorios, admiten hasta 100 caracteres y solo pueden contener letras y espacios.");
            // El segundo apellido es opcional: hay personas con un solo apellido.
            if (string.IsNullOrWhiteSpace(segundoApellido)) segundoApellido = null;
            else if (segundoApellido.Trim().Length > 100 || !segundoApellido.Trim().All(c => char.IsLetter(c) || c == ' '))
                return Resultado<Cliente>.Fallo("cliente.segundo_apellido", "El segundo apellido admite hasta 100 caracteres y solo puede contener letras y espacios.");
            nombreLimpio = string.Join(" ", new[] { nombres, primerApellido, segundoApellido }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!System.Text.RegularExpressions.Regex.IsMatch(ciNit, @"^[0-9]{5,8}(-[0-9][A-Z])?$"))
                return Resultado<Cliente>.Fallo("cliente.documento", "El CI debe tener entre 5 y 8 dígitos; el complemento opcional debe tener el formato 1A.");
        }
        var celular = telefono?.Trim() ?? "";
        var correoLimpio = string.IsNullOrWhiteSpace(correo) ? null : correo.Trim();
        if (!Reglas.CiNit(ciNit)) return Resultado<Cliente>.Fallo("cliente.documento", "El CI/NIT debe tener entre 5 y 13 dígitos; el CI puede llevar complemento, por ejemplo 1234567-1A.");
        if (!Reglas.Texto(nombreLimpio, identidadSeparada ? 302 : 150)) return Resultado<Cliente>.Fallo("cliente.nombre", "El nombre o razón social es obligatorio y admite hasta 150 caracteres.");
        if (celular.Length == 0) return Resultado<Cliente>.Fallo("cliente.telefono", "El celular es obligatorio.");
        if (!Reglas.Celular(celular)) return Resultado<Cliente>.Fallo("cliente.telefono", "El celular debe tener 8 dígitos y comenzar en 6 o 7.");
        if (!Reglas.Correo(correoLimpio)) return Resultado<Cliente>.Fallo("cliente.correo", "El correo electrónico no es válido.");
        return Resultado<Cliente>.Exito(new(id, ciNit, nombreLimpio!, celular, correoLimpio, activo, fechaRegistro ?? DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), fechaActualizacion ?? DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), usuarioRegistro, usuarioActualizacion, actorRegistro, actorActualizacion, nombres, primerApellido, segundoApellido));
    }

    // Reconstruye un registro ya guardado; las reglas se aplican al crear o editar.
    public static Cliente Restaurar(Guid id, string documento, string nombre, string? telefono, string? correo, bool activo, DateTimeOffset fechaRegistro, DateTimeOffset fechaActualizacion, string? usuarioRegistro = null, string? usuarioActualizacion = null,
        IdentidadAuditoria? actorRegistro = null, IdentidadAuditoria? actorActualizacion = null, string? nombres = null, string? primerApellido = null, string? segundoApellido = null)
        => new(id, documento, nombre, telefono, correo, activo, fechaRegistro, fechaActualizacion, usuarioRegistro, usuarioActualizacion, actorRegistro, actorActualizacion, nombres, primerApellido, segundoApellido);
    private static string NormalizarNombre(string valor)
    {
        var cultura = System.Globalization.CultureInfo.GetCultureInfo("es-BO");
        var limpio = System.Text.RegularExpressions.Regex.Replace(valor.Trim(), @"\s+", " ");
        return cultura.TextInfo.ToTitleCase(limpio.ToLower(cultura));
    }
}
