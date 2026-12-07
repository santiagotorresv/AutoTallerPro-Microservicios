using System.Text.Json;
using AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AutoTallerPro.ClientesVehiculos.Api.Mensajeria;

public sealed class ParticipanteReferenciasRabbitMq(IOptions<OpcionesMensajeria> opciones,
    IServiceScopeFactory alcances, TimeProvider reloj, ILogger<ParticipanteReferenciasRabbitMq> registro) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly OpcionesMensajeria configuracion = opciones.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuracion.Habilitada) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var fabrica = new ConnectionFactory
                {
                    HostName = configuracion.Host, Port = configuracion.Puerto, UserName = configuracion.Usuario,
                    Password = configuracion.Contrasena, VirtualHost = configuracion.VirtualHost,
                    ClientProvidedName = "clientes-vehiculos-saga", AutomaticRecoveryEnabled = true
                };
                await using var conexion = await fabrica.CreateConnectionAsync(stoppingToken);
                await using var consumo = await conexion.CreateChannelAsync(cancellationToken: stoppingToken);
                await using var publicacion = await conexion.CreateChannelAsync(new CreateChannelOptions(true, true), stoppingToken);
                await consumo.ExchangeDeclareAsync(configuracion.Exchange, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
                await consumo.QueueDeclareAsync(configuracion.Cola, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
                await consumo.QueueBindAsync(configuracion.Cola, configuracion.Exchange, configuracion.RutaValidar, cancellationToken: stoppingToken);
                await consumo.BasicQosAsync(0, 1, false, stoppingToken);
                var consumidor = new AsyncEventingBasicConsumer(consumo);
                consumidor.ReceivedAsync += (_, entrega) => ProcesarAsync(consumo, entrega, stoppingToken);
                await consumo.BasicConsumeAsync(configuracion.Cola, autoAck: false, consumer: consumidor, cancellationToken: stoppingToken);
                registro.LogInformation("Clientes/Vehículos escucha validaciones de Saga en {Cola}.", configuracion.Cola);
                await DespacharAsync(publicacion, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                registro.LogError(ex, "No se pudo mantener el participante Clientes/Vehículos; se reintentará.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ProcesarAsync(IChannel canal, BasicDeliverEventArgs entrega, CancellationToken ct)
    {
        SolicitudValidacionReferencia? solicitud;
        try { solicitud = JsonSerializer.Deserialize<SolicitudValidacionReferencia>(entrega.Body.Span, Json); }
        catch (JsonException) { solicitud = null; }
        if (entrega.RoutingKey != configuracion.RutaValidar || solicitud is null || !solicitud.EsValida)
        {
            registro.LogWarning("Se rechazó un comando de validación de referencia inválido.");
            await canal.BasicNackAsync(entrega.DeliveryTag, false, false, ct);
            return;
        }
        try
        {
            await using var alcance = alcances.CreateAsyncScope();
            var servicio = alcance.ServiceProvider.GetRequiredService<ValidarReferenciaSagaServicio>();
            var respuesta = await servicio.ProcesarAsync(solicitud, ct);
            if (!respuesta.EsExitoso)
            {
                registro.LogWarning("Comando {MessageId} rechazado: {Codigo}.", solicitud.MessageId, respuesta.Error!.Codigo);
                await canal.BasicNackAsync(entrega.DeliveryTag, false, false, ct);
                return;
            }
            // El inbox, la auditoría y la respuesta outbox ya están confirmados en PostgreSQL.
            await canal.BasicAckAsync(entrega.DeliveryTag, false, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            registro.LogError(ex, "Fallo técnico al validar la orden {OrdenId}; se reencola.", solicitud.OrdenId);
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            await canal.BasicNackAsync(entrega.DeliveryTag, false, true, ct);
        }
    }

    private async Task DespacharAsync(IChannel canal, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await using var alcance = alcances.CreateAsyncScope();
            var mensajes = alcance.ServiceProvider.GetRequiredService<IValidacionesReferencia>();
            foreach (var publicacion in await mensajes.ReclamarAsync(reloj.GetUtcNow(), ct))
            {
                try
                {
                    using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    limite.CancelAfter(TimeSpan.FromSeconds(10));
                    await PublicarAsync(canal, publicacion.Evento, limite.Token);
                    await mensajes.ConfirmarAsync(publicacion, reloj.GetUtcNow(), ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    registro.LogError(ex, "Respuesta de la orden {OrdenId} pendiente; el outbox la reintentará.", publicacion.Evento.Contexto.OrdenId);
                    await mensajes.ReintentarAsync(publicacion, reloj.GetUtcNow(), ct);
                }
            }
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        }
    }

    private async Task PublicarAsync(IChannel canal, EventoValidacionReferencia evento, CancellationToken ct)
    {
        var propiedades = new BasicProperties
        {
            Persistent = true, ContentType = "application/json", MessageId = evento.EventoId.ToString("D"),
            CorrelationId = evento.Contexto.CorrelationId.ToString("D"), Type = evento.Ruta
        };
        var devuelto = 0;
        Task AlDevolver(object _, BasicReturnEventArgs retorno)
        {
            if (retorno.BasicProperties.MessageId == propiedades.MessageId) Interlocked.Exchange(ref devuelto, 1);
            return Task.CompletedTask;
        }
        canal.BasicReturnAsync += AlDevolver;
        try
        {
            await canal.BasicPublishAsync(configuracion.Exchange, evento.Ruta, mandatory: true, propiedades,
                JsonSerializer.SerializeToUtf8Bytes(evento, Json), ct);
            if (Volatile.Read(ref devuelto) != 0) throw new InvalidOperationException("La respuesta no tiene una cola de destino.");
        }
        finally { canal.BasicReturnAsync -= AlDevolver; }
    }
}
