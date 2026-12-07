using System.Security.Cryptography;
using System.Text.Json;
using AutoTallerPro.Reportes.Application.Modelos;
using AutoTallerPro.Reportes.Application.Puertos;
using AutoTallerPro.Reportes.Domain;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AutoTallerPro.Reportes.Infrastructure.Mensajeria;

public sealed class ConsumidorConfirmacionRabbitMq(
    IServiceScopeFactory alcances,
    IConfiguration configuracion,
    ILogger<ConsumidorConfirmacionRabbitMq> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuracion.GetValue<bool>("RabbitMq:Habilitado"))
        {
            logger.LogInformation("Consumidor de confirmaciones deshabilitado.");
            return;
        }

        var fabrica = new ConnectionFactory
        {
            HostName = configuracion["RabbitMq:Host"] ?? "127.0.0.1",
            Port = configuracion.GetValue("RabbitMq:Port", 5672),
            UserName = configuracion["RabbitMq:User"] ?? "guest",
            Password = configuracion["RabbitMq:Password"] ?? "guest"
        };

        IConnection? conexion = null;
        for (var intento = 1; intento <= 10 && conexion is null && !stoppingToken.IsCancellationRequested; intento++)
        {
            try
            {
                conexion = await fabrica.CreateConnectionAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "No se pudo conectar a RabbitMQ (intento {Intento}/10).", intento);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        if (conexion is null)
        {
            logger.LogError("No se pudo establecer la conexión con RabbitMQ; el consumidor no se inició.");
            return;
        }

        await using (conexion)
        {
            var canal = await conexion.CreateChannelAsync(cancellationToken: stoppingToken);
            await using (canal)
            {
                var intercambio = configuracion["RabbitMq:Exchange"] ?? "autotaller.eventos";
                var cola = configuracion["RabbitMq:ColaConfirmacion"] ?? "reportes.ot.confirmada";
                var enrutamiento = configuracion["RabbitMq:RoutingConfirmacion"] ?? "evt.ot.confirmada";

                await canal.ExchangeDeclareAsync(intercambio, ExchangeType.Topic, durable: true, autoDelete: false,
                    arguments: null, cancellationToken: stoppingToken);
                await canal.QueueDeclareAsync(cola, durable: true, exclusive: false, autoDelete: false,
                    arguments: null, cancellationToken: stoppingToken);
                await canal.QueueBindAsync(cola, intercambio, enrutamiento, arguments: null,
                    cancellationToken: stoppingToken);
                await canal.BasicQosAsync(0, 1, false, stoppingToken);

                var consumidor = new AsyncEventingBasicConsumer(canal);
                consumidor.ReceivedAsync += async (_, entrega) => await ProcesarAsync(canal, entrega, stoppingToken);
                await canal.BasicConsumeAsync(cola, autoAck: false, consumer: consumidor,
                    cancellationToken: stoppingToken);

                logger.LogInformation("Consumidor de confirmaciones escuchando en {Cola}.", cola);
                try
                {
                    await Task.Delay(Timeout.Infinite, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    // Apagado normal.
                }
            }
        }
    }

    private async Task ProcesarAsync(IChannel canal, BasicDeliverEventArgs entrega, CancellationToken ct)
    {
        try
        {
            var sobre = JsonSerializer.Deserialize<Sobre>(entrega.Body.Span, Opciones);
            if (sobre is null)
            {
                await canal.BasicNackAsync(entrega.DeliveryTag, false, false, ct);
                return;
            }

            var huella = Convert.ToHexString(SHA256.HashData(entrega.Body.Span)).ToLowerInvariant();
            var evento = new EventoConfirmacionOrden(sobre.MessageId, sobre.Tipo, sobre.Version, sobre.OcurridoEn,
                huella, sobre.CorrelationId, sobre.OrdenId, sobre.Actor, sobre.Datos);

            await using var alcance = alcances.CreateAsyncScope();
            var procesador = alcance.ServiceProvider.GetRequiredService<IProcesadorConfirmacion>();
            await procesador.ProcesarAsync(evento, ct);
            await canal.BasicAckAsync(entrega.DeliveryTag, false, ct);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Mensaje de confirmación con JSON inválido; se descarta.");
            await canal.BasicNackAsync(entrega.DeliveryTag, false, false, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo procesar la confirmación; se reintentará.");
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            await canal.BasicNackAsync(entrega.DeliveryTag, false, true, ct);
        }
    }

    private sealed record Sobre(Guid MessageId, string Tipo, int Version, DateTimeOffset OcurridoEn,
        Guid CorrelationId, Guid OrdenId, ActorReporte Actor, DatosOrdenConfirmada Datos);
}
