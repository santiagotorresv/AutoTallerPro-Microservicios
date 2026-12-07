using System.Security.Cryptography;
using System.Text.Json;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;

namespace AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;

public sealed class ValidarReferenciaSagaServicio(ValidacionReferenciaServicio referencias,
    IValidacionesReferencia mensajes, TimeProvider reloj)
{
    public async Task<Resultado<EventoValidacionReferencia>> ProcesarAsync(SolicitudValidacionReferencia solicitud,
        CancellationToken ct)
    {
        if (solicitud is null || !solicitud.EsValida)
            return Resultado<EventoValidacionReferencia>.Fallo("referencia.contrato", "El comando de validación no es válido.");

        var huella = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(solicitud)));
        var previo = await mensajes.ObtenerAsync(solicitud.MessageId, ct);
        if (previo is not null)
            return previo.Huella == huella ? Resultado<EventoValidacionReferencia>.Exito(previo.Evento)
                : Resultado<EventoValidacionReferencia>.Fallo("mensaje.reutilizado", "El mensaje ya contiene otra solicitud.");

        var validacion = await referencias.ValidarAsync(solicitud.ClienteId, solicitud.VehiculoId, ct);
        var respuesta = new RespuestaValidacionReferencia(validacion.EsExitoso, validacion.EsExitoso ? null
            : new(validacion.Error!.Codigo, validacion.Error.Mensaje));
        var evento = new EventoValidacionReferencia(Guid.NewGuid(), "Validar",
            new(solicitud.OrdenId, solicitud.OrdenId, solicitud.CorrelationId, solicitud.Actor), respuesta, reloj.GetUtcNow());
        return await mensajes.GuardarAsync(solicitud, huella, evento, ct);
    }
}
