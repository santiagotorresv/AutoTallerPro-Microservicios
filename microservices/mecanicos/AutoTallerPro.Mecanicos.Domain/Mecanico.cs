using AutoTallerPro.Mecanicos.Domain.Resultados;
namespace AutoTallerPro.Mecanicos.Domain;
public sealed class Mecanico
{
    public static IReadOnlyList<string> Especialidades { get; } = Array.AsReadOnly(new[] { "Carrocería Automotriz", "Climatización Automotriz", "Electricidad Automotriz", "Mecánica Automotriz General", "Motores", "Sin Especialidad", "Mecánica general", "Electricidad", "Diagnóstico", "Carrocería" });
    public static bool IdValido(string? id) => id is not null && System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-fA-F0-9]{24}$");

    public string Id { get; }
    public string Nombres { get; }
    public string Apellidos { get; }
    public string? PrimerApellido { get; }
    public string? SegundoApellido { get; }
    public string? Genero { get; }
    public string Documento { get; }
    public string? Telefono { get; }
    public string? Correo { get; }
    public string Especialidad { get; }
    public bool Activo { get; }
    public DateTimeOffset FechaRegistro { get; }
    public DateTimeOffset FechaActualizacion { get; }
    public IdentidadAuditoria? ActorRegistro { get; }
    public IdentidadAuditoria? ActorActualizacion { get; }
    public string? UsuarioRegistro { get; }
    public string? UsuarioActualizacion { get; }
    private Mecanico(string id, string nombres, string apellidos, string documento, string? telefono, string? correo, string especialidad, bool activo, DateTimeOffset fechaRegistro, DateTimeOffset fechaActualizacion, string? usuarioRegistro, string? usuarioActualizacion, IdentidadAuditoria? actorRegistro, IdentidadAuditoria? actorActualizacion, string? primerApellido, string? segundoApellido, string? genero) { PrimerApellido = primerApellido; SegundoApellido = segundoApellido; Genero = genero; Id = id; Nombres = nombres; Apellidos = apellidos; Documento = documento; Telefono = telefono; Correo = correo; Especialidad = especialidad; Activo = activo; FechaRegistro = fechaRegistro; FechaActualizacion = fechaActualizacion; UsuarioRegistro = usuarioRegistro; UsuarioActualizacion = usuarioActualizacion; ActorRegistro = actorRegistro; ActorActualizacion = actorActualizacion; }
    public static Resultado<Mecanico> Crear(string id, string nombres, string apellidos, string documento, string? telefono, string? correo, string especialidad, bool activo, DateTimeOffset? fechaRegistro = null, DateTimeOffset? fechaActualizacion = null, string? usuarioRegistro = null, string? usuarioActualizacion = null,
        IdentidadAuditoria? actorRegistro = null, IdentidadAuditoria? actorActualizacion = null, string? primerApellido = null, string? segundoApellido = null, string? genero = null)
    {
        if (!IdValido(id)) return Resultado<Mecanico>.Fallo("mecanico.id", "El identificador del mecánico debe tener 24 caracteres hexadecimales.");
        var estructurado = primerApellido is not null || segundoApellido is not null || genero is not null;
        if (estructurado)
        {
            primerApellido = Reglas.NormalizarNombre(primerApellido);
            segundoApellido = Reglas.NormalizarNombre(segundoApellido);
            genero = genero?.Trim();
            if (primerApellido.Length == 0 || !Reglas.SoloLetras(primerApellido, 100))
                return Resultado<Mecanico>.Fallo("mecanico.primerApellido", "El primer apellido es obligatorio y solo admite letras y espacios, hasta 100 caracteres.");
            if (segundoApellido.Length > 0 && !Reglas.SoloLetras(segundoApellido, 100))
                return Resultado<Mecanico>.Fallo("mecanico.segundoApellido", "El segundo apellido solo admite letras y espacios, hasta 100 caracteres.");
            if (genero is not ("Femenino" or "Masculino"))
                return Resultado<Mecanico>.Fallo("mecanico.genero", "Seleccione un género válido: Femenino o Masculino.");
            apellidos = string.Join(" ", new[] { primerApellido, segundoApellido }.Where(x => x.Length > 0));
        }
        var nombresLimpios = estructurado ? Reglas.NormalizarNombre(nombres) : Reglas.UnEspacio(nombres);
        var apellidosLimpios = Reglas.UnEspacio(apellidos);
        if (nombresLimpios.Length == 0 || apellidosLimpios.Length == 0) return Resultado<Mecanico>.Fallo("mecanico.nombre", "Los nombres y apellidos son obligatorios.");
        if (!Reglas.SoloLetras(nombresLimpios, 100) || !Reglas.SoloLetras(apellidosLimpios, estructurado ? 201 : 100)) return Resultado<Mecanico>.Fallo("mecanico.nombre", "Los nombres y apellidos solo admiten letras y espacios, hasta 100 caracteres cada uno.");
        var ci = (documento ?? "").Trim().ToUpperInvariant();
        if (!Reglas.Ci(ci)) return Resultado<Mecanico>.Fallo("mecanico.documento", "El CI debe tener entre 5 y 8 dígitos y puede llevar complemento, por ejemplo 1234567-1A.");
        var celular = telefono?.Trim() ?? "";
        if (celular.Length == 0) return Resultado<Mecanico>.Fallo("mecanico.telefono", "El celular es obligatorio.");
        if (!Reglas.Celular(celular)) return Resultado<Mecanico>.Fallo("mecanico.telefono", "El celular debe tener 8 dígitos y comenzar en 5, 6 o 7.");
        if (!Reglas.Correo(correo)) return Resultado<Mecanico>.Fallo("mecanico.correo", "El correo electrónico no es válido.");
        if (!Especialidades.Contains(especialidad?.Trim() ?? "", StringComparer.Ordinal)) return Resultado<Mecanico>.Fallo("mecanico.especialidad", "Seleccione una especialidad válida.");
        return Resultado<Mecanico>.Exito(new(id.Trim().ToLowerInvariant(), nombresLimpios, apellidosLimpios, ci, celular, string.IsNullOrWhiteSpace(correo) ? null : correo.Trim(), especialidad!.Trim(), activo, fechaRegistro ?? DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), fechaActualizacion ?? DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), usuarioRegistro, usuarioActualizacion, actorRegistro, actorActualizacion, primerApellido, segundoApellido, genero));
    }

    // Reconstruye un registro ya guardado; las reglas se aplican al crear o editar.
    public static Mecanico Restaurar(string id, string nombres, string apellidos, string documento, string? telefono, string? correo, string especialidad, bool activo, DateTimeOffset fechaRegistro, DateTimeOffset fechaActualizacion, string? usuarioRegistro = null, string? usuarioActualizacion = null,
        IdentidadAuditoria? actorRegistro = null, IdentidadAuditoria? actorActualizacion = null, string? primerApellido = null, string? segundoApellido = null, string? genero = null)
        => new(id, nombres, apellidos, documento, telefono, correo, especialidad, activo, fechaRegistro, fechaActualizacion, usuarioRegistro, usuarioActualizacion, actorRegistro, actorActualizacion, primerApellido, segundoApellido, genero);
}
