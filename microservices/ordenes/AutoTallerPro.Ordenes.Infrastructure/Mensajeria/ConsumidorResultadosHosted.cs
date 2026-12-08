using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using AutoTallerPro.Ordenes.Application.CasosDeUso;
using AutoTallerPro.Ordenes.Domain;
namespace AutoTallerPro.Ordenes.Infrastructure.Mensajeria;

// Recibe las respuestas de Servicios y Mecánicos. El ACK se envía después de guardar el cambio de la orden.
public sealed class ConsumidorResultadosHosted(IOptions<OpcionesMensajeria> opciones, IServiceScopeFactory alcances,
    ILogger<ConsumidorResultadosHosted> registro) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly OpcionesMensajeria configuracion = opciones.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuracion.Habilitada)
        {
            registro.LogInformation("Consumo de resultados de la saga deshabilitado por configuración.");
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var fabrica = new ConnectionFactory
                {
                    HostName = configuracion.Host, Port = configuracion.Puerto, UserName = configuracion.Usuario,
                    Password = configuracion.Contrasena, VirtualHost = configuracion.VirtualHost,
                    ClientProvidedName = "ordenes-consumidor", AutomaticRecoveryEnabled = true
                };
                await using var conexion = await fabrica.CreateConnectionAsync(stoppingToken);
                await using var canal = await conexion.CreateChannelAsync(cancellationToken: stoppingToken);
                await canal.ExchangeDeclareAsync(configuracion.Exchange, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
                await canal.QueueDeclareAsync(configuracion.Cola, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
                await canal.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RoutingKeyServicios, cancellationToken: stoppingToken);
                await canal.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RoutingKeyMecanicos, cancellationToken: stoppingToken);
                await canal.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RoutingKeyClientesVehiculos, cancellationToken: stoppingToken);
                await canal.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RoutingKeyClientes, cancellationToken: stoppingToken);
                await canal.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RoutingKeyVehiculos, cancellationToken: stoppingToken);
                await canal.BasicQosAsync(0, 1, false, stoppingToken);
                var consumidor = new AsyncEventingBasicConsumer(canal);
                consumidor.ReceivedAsync += (_, entrega) => ProcesarAsync(canal, entrega, stoppingToken);
                await canal.BasicConsumeAsync(configuracion.Cola, autoAck: false, consumer: consumidor, cancellationToken: stoppingToken);
                registro.LogInformation("Orquestador de Órdenes escuchando en {Cola}.", configuracion.Cola);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                registro.LogError(ex, "No se pudo mantener el consumidor de la saga; reintentando.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ProcesarAsync(IChannel canal, BasicDeliverEventArgs entrega, CancellationToken ct)
    {
        var evento = Leer(entrega);
        if (evento is null)
        {
            registro.LogWarning("Respuesta de participante inválida en {Ruta}; se descarta.", entrega.RoutingKey);
            await canal.BasicNackAsync(entrega.DeliveryTag, multiple: false, requeue: false, ct);
            return;
        }
        try
        {
            using var alcance = alcances.CreateScope();
            var orquestador = alcance.ServiceProvider.GetRequiredService<OrquestadorSaga>();
            var resultado = await orquestador.ProcesarAsync(evento.Value.EventoId, evento.Value.OrdenId, evento.Value.Correlacion, evento.Value.Paso, ct);
            registro.LogInformation("Saga {OrdenId}: {Ruta} -> {Resultado}.", evento.Value.OrdenId, entrega.RoutingKey, resultado);
            await canal.BasicAckAsync(entrega.DeliveryTag, multiple: false, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            registro.LogError(ex, "Fallo técnico al procesar {Ruta}; se reencola.", entrega.RoutingKey);
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            await canal.BasicNackAsync(entrega.DeliveryTag, multiple: false, requeue: true, ct);
        }
    }

    // Traduce el ResultadoMensaje de P2/P3 (camelCase) a un ResultadoPaso del dominio.
    private static (Guid EventoId, Guid OrdenId, Guid Correlacion, ResultadoPaso Paso)? Leer(BasicDeliverEventArgs entrega)
    {
        EventoParticipante? evento;
        try { evento = JsonSerializer.Deserialize<EventoParticipante>(entrega.Body.Span, Json); }
        catch (JsonException) { return null; }
        if (evento?.Contexto is null || evento.Resultado is null || evento.EventoId == Guid.Empty || evento.Contexto.OrdenId == Guid.Empty
            || evento.Version != 1 || evento.Contexto.CorrelationId == Guid.Empty)
            return null;

        Participante participante;
        OperacionPaso operacion;
        if (Referencia(entrega.RoutingKey, evento) is { } referenciaValidada)
        {
            participante = referenciaValidada;
            operacion = OperacionPaso.Validar;
        }
        else
        {
            if (entrega.RoutingKey.StartsWith("evt.servicios.", StringComparison.Ordinal)) participante = Participante.Servicios;
            else if (entrega.RoutingKey.StartsWith("evt.mecanicos.", StringComparison.Ordinal)) participante = Participante.Mecanicos;
            else return null;
            if (!Enum.TryParse(evento.Operacion, out operacion)) return null;
        }

        var referencia = participante switch
        {
            Participante.ClientesVehiculos or Participante.Clientes or Participante.Vehiculos => evento.Contexto.ValidacionId,
            Participante.Servicios => evento.Contexto.ReservaId,
            _ => evento.Contexto.AsignacionId
        };
        var paso = new ResultadoPaso(participante, operacion, referencia, evento.Resultado.EsExitoso,
            evento.Resultado.Error?.Codigo, evento.Resultado.Error?.Mensaje);
        return (evento.EventoId, evento.Contexto.OrdenId, evento.Contexto.CorrelationId, paso);
    }

    private static Participante? Referencia(string ruta, EventoParticipante evento)
    {
        if (evento.Contexto!.ValidacionId != evento.Contexto.OrdenId) return null;
        var sufijo = evento.Resultado!.EsExitoso ? "validado" : "rechazado";
        return evento.Operacion switch
        {
            "Validar" when ruta == $"evt.clientes-vehiculos.{sufijo}" => Participante.ClientesVehiculos,
            "ValidarCliente" when ruta == $"evt.clientes.{sufijo}" => Participante.Clientes,
            "ValidarVehiculo" when ruta == $"evt.vehiculos.{sufijo}" => Participante.Vehiculos,
            _ => null
        };
    }

    private sealed record ErrorEvento(string? Codigo, string? Mensaje);
    private sealed record RespuestaEvento(bool EsExitoso, ErrorEvento? Error);
    private sealed record ContextoEvento(Guid OrdenId, Guid ReservaId, Guid AsignacionId, Guid CorrelationId, Guid ValidacionId = default);
    private sealed record EventoParticipante(Guid EventoId, string? Operacion, ContextoEvento? Contexto, RespuestaEvento? Resultado, int Version = 1);
}
