using System.Security.Cryptography;
using System.Text.Json;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Domain.Resultados;

namespace AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;

public sealed class ValidarReferenciaSagaServicio(ValidacionReferenciaServicio referencias,
    IValidacionesReferencia mensajes, TimeProvider reloj)
{
    public async Task<Resultado<EventoValidacionReferencia>> ProcesarAsync(SolicitudValidacionReferencia solicitud,
        CancellationToken ct, OperacionValidacion operacion = OperacionValidacion.Validar)
    {
        if (solicitud is null || !solicitud.EsValida)
            return Resultado<EventoValidacionReferencia>.Fallo("referencia.contrato", "El comando de validación no es válido.");

        var cuerpo = operacion == OperacionValidacion.Validar
            ? JsonSerializer.SerializeToUtf8Bytes(solicitud)
            : JsonSerializer.SerializeToUtf8Bytes(new { operacion, solicitud });
        var huella = Convert.ToHexString(SHA256.HashData(cuerpo));
        var previo = await mensajes.ObtenerAsync(solicitud.MessageId, ct);
        if (previo is not null)
            return previo.Huella == huella ? Resultado<EventoValidacionReferencia>.Exito(previo.Evento)
                : Resultado<EventoValidacionReferencia>.Fallo("mensaje.reutilizado", "El mensaje ya contiene otra solicitud.");

        var error = operacion switch
        {
            OperacionValidacion.ValidarCliente => await referencias.ValidarClienteAsync(solicitud.ClienteId, ct),
            OperacionValidacion.ValidarVehiculo => await referencias.ValidarVehiculoAsync(solicitud.ClienteId, solicitud.VehiculoId, ct),
            _ => (await referencias.ValidarAsync(solicitud.ClienteId, solicitud.VehiculoId, ct)).Error
        };
        var respuesta = new RespuestaValidacionReferencia(error is null, error is null ? null : new(error.Codigo, error.Mensaje));
        var evento = new EventoValidacionReferencia(Guid.NewGuid(), operacion.ToString(),
            new(solicitud.OrdenId, solicitud.OrdenId, solicitud.CorrelationId, solicitud.Actor), respuesta, reloj.GetUtcNow());
        return await mensajes.GuardarAsync(solicitud, huella, evento, ct);
    }
}
