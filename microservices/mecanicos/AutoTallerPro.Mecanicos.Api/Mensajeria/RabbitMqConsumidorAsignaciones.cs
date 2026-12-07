using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using AutoTallerPro.Mecanicos.Application.CasosDeUso;
using AutoTallerPro.Mecanicos.Domain;
using AutoTallerPro.Mecanicos.Domain.Asignaciones;
namespace AutoTallerPro.Mecanicos.Api.Mensajeria;

public sealed class RabbitMqConsumidorAsignaciones(IOptions<OpcionesMensajeria> opciones, IServiceScopeFactory alcances,
    ILogger<RabbitMqConsumidorAsignaciones> registro) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly OpcionesMensajeria configuracion = opciones.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuracion.Habilitada)
        {
            registro.LogInformation("Consumo de asignaciones deshabilitado por configuración.");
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
                    ClientProvidedName = "mecanicos-consumidor", AutomaticRecoveryEnabled = true
                };
                await using var conexion = await fabrica.CreateConnectionAsync(stoppingToken);
                await using var canal = await conexion.CreateChannelAsync(new CreateChannelOptions(
                    publisherConfirmationsEnabled: false, publisherConfirmationTrackingEnabled: false,
                    outstandingPublisherConfirmationsRateLimiter: null, consumerDispatchConcurrency: 1), stoppingToken);
                if (configuracion.DeclararTopologia)
                {
                    await canal.ExchangeDeclareAsync(configuracion.Exchange, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
                    await canal.QueueDeclareAsync(configuracion.Cola, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
                    await canal.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RoutingKeyAsignar, cancellationToken: stoppingToken);
                    await canal.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RoutingKeyLiberar, cancellationToken: stoppingToken);
                }
                else await canal.QueueDeclarePassiveAsync(configuracion.Cola, stoppingToken);
                var consumidor = new AsyncEventingBasicConsumer(canal);
                consumidor.ReceivedAsync += (_, entrega) => ProcesarAsync(canal, entrega, stoppingToken);
                await canal.BasicConsumeAsync(configuracion.Cola, autoAck: false, consumer: consumidor, cancellationToken: stoppingToken);
                registro.LogInformation("Consumidor de asignaciones escuchando en {Cola}.", configuracion.Cola);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                registro.LogError(ex, "No se pudo mantener el consumidor de asignaciones; reintentando.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ProcesarAsync(IChannel canal, BasicDeliverEventArgs entrega, CancellationToken ct)
    {
        MensajeEntrante? mensaje;
        try { mensaje = JsonSerializer.Deserialize<MensajeEntrante>(entrega.Body.Span, Json); }
        catch (JsonException) { mensaje = null; }
        if (mensaje is null || mensaje.Actor is null)
        {
            registro.LogWarning("Mensaje de asignación inválido en {Ruta}.", entrega.RoutingKey);
            await canal.BasicNackAsync(entrega.DeliveryTag, multiple: false, requeue: false, ct);
            return;
        }
        var contexto = new ContextoAsignacion(mensaje.MessageId, mensaje.OrdenId, mensaje.AsignacionId, mensaje.OperacionId,
            mensaje.CorrelationId, new IdentidadAuditoria(mensaje.Actor.Emisor, mensaje.Actor.Sujeto), mensaje.MecanicoId, mensaje.Version);
        try
        {
            using var alcance = alcances.CreateScope();
            var servicio = alcance.ServiceProvider.GetRequiredService<AsignacionMecanicoServicio>();
            _ = entrega.RoutingKey == configuracion.RoutingKeyAsignar
                ? await servicio.AsignarAsync(new SolicitudAsignacion(contexto), ct)
                : await servicio.LiberarAsync(contexto, ct);
            await canal.BasicAckAsync(entrega.DeliveryTag, multiple: false, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            registro.LogError(ex, "Fallo técnico al procesar {Ruta}; se reencola.", entrega.RoutingKey);
            await canal.BasicNackAsync(entrega.DeliveryTag, multiple: false, requeue: true, ct);
        }
    }

    private sealed record ActorEntrante(string Emisor, string Sujeto);
    private sealed record MensajeEntrante(Guid MessageId, Guid OrdenId, Guid AsignacionId, Guid OperacionId,
        Guid CorrelationId, ActorEntrante? Actor, string? MecanicoId, int Version = 1);
}
