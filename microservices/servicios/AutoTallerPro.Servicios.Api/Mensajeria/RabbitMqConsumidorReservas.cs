using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using AutoTallerPro.Servicios.Application.CasosDeUso;
using AutoTallerPro.Servicios.Domain;
using AutoTallerPro.Servicios.Domain.Reservas;
namespace AutoTallerPro.Servicios.Api.Mensajeria;

// Adapter AMQP del participante Servicios: traduce cmd.servicios.reservar y cmp.servicios.liberar
// a los casos de uso de P2. El ACK se envía después del commit local (efecto + inbox + auditoría + outbox).
public sealed class RabbitMqConsumidorReservas(IOptions<OpcionesMensajeria> opciones, IServiceScopeFactory alcances,
    ILogger<RabbitMqConsumidorReservas> registro) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly OpcionesMensajeria configuracion = opciones.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuracion.Habilitada)
        {
            registro.LogInformation("Consumo de reservas deshabilitado por configuración.");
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
                    ClientProvidedName = "servicios-consumidor", AutomaticRecoveryEnabled = true
                };
                await using var conexion = await fabrica.CreateConnectionAsync(stoppingToken);
                await using var canal = await conexion.CreateChannelAsync(new CreateChannelOptions(
                    publisherConfirmationsEnabled: false, publisherConfirmationTrackingEnabled: false,
                    outstandingPublisherConfirmationsRateLimiter: null, consumerDispatchConcurrency: 1), stoppingToken);
                if (configuracion.DeclararTopologia)
                {
                    await canal.ExchangeDeclareAsync(configuracion.Exchange, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
                    await canal.QueueDeclareAsync(configuracion.Cola, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
                    await canal.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RoutingKeyReservar, cancellationToken: stoppingToken);
                    await canal.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RoutingKeyLiberar, cancellationToken: stoppingToken);
                }
                else await canal.QueueDeclarePassiveAsync(configuracion.Cola, stoppingToken);
                var consumidor = new AsyncEventingBasicConsumer(canal);
                consumidor.ReceivedAsync += (_, entrega) => ProcesarAsync(canal, entrega, stoppingToken);
                await canal.BasicConsumeAsync(configuracion.Cola, autoAck: false, consumer: consumidor, cancellationToken: stoppingToken);
                registro.LogInformation("Consumidor de reservas escuchando en {Cola}.", configuracion.Cola);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                registro.LogError(ex, "No se pudo mantener el consumidor de reservas; reintentando.");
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
            registro.LogWarning("Mensaje de reserva inválido en {Ruta}.", entrega.RoutingKey);
            await canal.BasicNackAsync(entrega.DeliveryTag, multiple: false, requeue: false, ct);
            return;
        }
        var contexto = new ContextoReserva(mensaje.MessageId, mensaje.OrdenId, mensaje.ReservaId, mensaje.OperacionId,
            mensaje.CorrelationId, new IdentidadAuditoria(mensaje.Actor.Emisor, mensaje.Actor.Sujeto), mensaje.Version);
        try
        {
            using var alcance = alcances.CreateScope();
            var servicio = alcance.ServiceProvider.GetRequiredService<ReservaServiciosServicio>();
            var resultado = entrega.RoutingKey == configuracion.RoutingKeyReservar
                ? await servicio.ReservarAsync(new SolicitudReserva(contexto,
                    (mensaje.Servicios ?? []).Select(x => new LineaSolicitudReserva(x.ServicioId, x.Cantidad)).ToList()), ct)
                : await servicio.LiberarAsync(contexto, ct);
            if (!resultado.EsExitoso)
                registro.LogInformation("Reserva de la orden {OrdenId} rechazada: {Codigo}.", mensaje.OrdenId, resultado.Error!.Codigo);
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

    private sealed record ActorEntrante(string Emisor, string Sujeto);
    private sealed record LineaEntrante(Guid ServicioId, int Cantidad);
    private sealed record MensajeEntrante(Guid MessageId, Guid OrdenId, Guid ReservaId, Guid OperacionId,
        Guid CorrelationId, ActorEntrante? Actor, IReadOnlyList<LineaEntrante>? Servicios, int Version = 1);
}
