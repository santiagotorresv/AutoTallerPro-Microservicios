using AutoTallerPro.Mecanicos.Application.Puertos;
using AutoTallerPro.Mecanicos.Domain.Asignaciones;
using AutoTallerPro.Mecanicos.Domain.Resultados;
namespace AutoTallerPro.Mecanicos.Application.CasosDeUso;

public sealed class AsignacionMecanicoServicio(IAsignacionesMecanico asignaciones)
{
    public async Task<Resultado<ComprobanteAsignacion>> AsignarAsync(SolicitudAsignacion solicitud, CancellationToken ct)
    {
        var validacion = solicitud.Validar();
        return validacion.EsExitoso ? await asignaciones.AsignarAsync(solicitud, ct) : Resultado<ComprobanteAsignacion>.Fallo(validacion.Error!);
    }

    public async Task<Resultado<ComprobanteAsignacion>> LiberarAsync(ContextoAsignacion contexto, CancellationToken ct)
    {
        if (contexto is null || !contexto.EsValido)
            return Resultado<ComprobanteAsignacion>.Fallo("asignacion.contexto", "El contexto de la liberación es inválido.");
        return await asignaciones.LiberarAsync(contexto, ct);
    }
}
