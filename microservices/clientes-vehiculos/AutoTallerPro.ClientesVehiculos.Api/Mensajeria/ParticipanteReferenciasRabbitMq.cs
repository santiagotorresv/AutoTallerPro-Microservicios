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
                await using var clientes = await conexion.CreateChannelAsync(cancellationToken: stoppingToken);
                await using var vehiculos = await conexion.CreateChannelAsync(cancellationToken: stoppingToken);
                await using var publicacion = await conexion.CreateChannelAsync(new CreateChannelOptions(true, true), stoppingToken);
                await clientes.ExchangeDeclareAsync(configuracion.Exchange, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
                await SuscribirAsync(clientes, configuracion.ColaClientes, "validar-clientes",
                    new Dictionary<string, OperacionValidacion> { [OpcionesMensajeria.RutaCliente] = OperacionValidacion.ValidarCliente }, stoppingToken);
                await SuscribirAsync(vehiculos, configuracion.ColaVehiculos, "validar-vehiculos",
                    new Dictionary<string, OperacionValidacion>
                    {
                        [OpcionesMensajeria.RutaVehiculo] = OperacionValidacion.ValidarVehiculo,
                        [OpcionesMensajeria.RutaLegada] = OperacionValidacion.Validar
                    }, stoppingToken);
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

    private async Task SuscribirAsync(IChannel canal, string cola, string etiqueta,
        IReadOnlyDictionary<string, OperacionValidacion> rutas, CancellationToken ct)
    {
        await canal.QueueDeclareAsync(cola, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        foreach (var ruta in rutas.Keys)
            await canal.QueueBindAsync(cola, configuracion.Exchange, ruta, cancellationToken: ct);
        await canal.BasicQosAsync(0, 1, false, ct);
        var consumidor = new AsyncEventingBasicConsumer(canal);
        consumidor.ReceivedAsync += (_, entrega) => ProcesarAsync(canal, entrega, rutas, ct);
        await canal.BasicConsumeAsync(cola, false, etiqueta, false, false, null, consumidor, ct);
        registro.LogInformation("Consumidor de Saga {Consumidor} en {Cola}.", etiqueta, cola);
    }

    private async Task ProcesarAsync(IChannel canal, BasicDeliverEventArgs entrega,
        IReadOnlyDictionary<string, OperacionValidacion> rutas, CancellationToken ct)
    {
        SolicitudValidacionReferencia? solicitud;
        try { solicitud = JsonSerializer.Deserialize<SolicitudValidacionReferencia>(entrega.Body.Span, Json); }
        catch (JsonException) { solicitud = null; }
        if (!rutas.TryGetValue(entrega.RoutingKey, out var operacion) || solicitud is null || !solicitud.EsValida)
        {
            registro.LogWarning("Se rechazó un comando de validación de referencia inválido.");
            await canal.BasicNackAsync(entrega.DeliveryTag, false, false, ct);
            return;
        }
        try
        {
            await using var alcance = alcances.CreateAsyncScope();
            var servicio = alcance.ServiceProvider.GetRequiredService<ValidarReferenciaSagaServicio>();
            var respuesta = await servicio.ProcesarAsync(solicitud, ct, operacion);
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
