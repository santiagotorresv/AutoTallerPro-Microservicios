using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using AutoTallerPro.Ordenes.Infrastructure.Persistencia;
namespace AutoTallerPro.Ordenes.Infrastructure.Mensajeria;

// Publica los mensajes del outbox con confirmación del broker (publisher confirms) y mandatory:
// si ninguna cola recibe el mensaje, se considera fallido y el outbox lo reintenta.
public sealed class PublicadorRabbitMq(IOptions<OpcionesMensajeria> opciones, ILogger<PublicadorRabbitMq> registro) : IAsyncDisposable
{
    private readonly SemaphoreSlim candado = new(1, 1);
    private readonly OpcionesMensajeria configuracion = opciones.Value;
    private IConnection? conexion;
    private IChannel? canal;

    public async Task PublicarAsync(MensajeOutbox mensaje, CancellationToken ct)
    {
        await candado.WaitAsync(ct);
        try
        {
            var actual = await CanalAsync(ct);
            var propiedades = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                MessageId = mensaje.MessageId.ToString("D"),
                CorrelationId = mensaje.CorrelationId.ToString("D"),
                Type = mensaje.RoutingKey
            };
            var devuelto = false;
            Task AlDevolver(object _, BasicReturnEventArgs evento)
            {
                if (evento.BasicProperties.MessageId == propiedades.MessageId) devuelto = true;
                return Task.CompletedTask;
            }
            actual.BasicReturnAsync += AlDevolver;
            try
            {
                await actual.BasicPublishAsync(configuracion.Exchange, mensaje.RoutingKey, mandatory: true, propiedades,
                    Encoding.UTF8.GetBytes(mensaje.Cuerpo), ct);
                if (devuelto) throw new InvalidOperationException($"Ninguna cola recibió {mensaje.RoutingKey}.");
            }
            finally { actual.BasicReturnAsync -= AlDevolver; }
        }
        finally { candado.Release(); }
    }

    private async Task<IChannel> CanalAsync(CancellationToken ct)
    {
        if (canal is { IsOpen: true }) return canal;
        await CerrarAsync();
        var fabrica = new ConnectionFactory
        {
            HostName = configuracion.Host, Port = configuracion.Puerto, UserName = configuracion.Usuario,
            Password = configuracion.Contrasena, VirtualHost = configuracion.VirtualHost,
            ClientProvidedName = "ordenes-publicador", AutomaticRecoveryEnabled = true
        };
        conexion = await fabrica.CreateConnectionAsync(ct);
        canal = await conexion.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        await canal.ExchangeDeclareAsync(configuracion.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        registro.LogInformation("Publicador de Órdenes conectado a RabbitMQ.");
        return canal;
    }

    private async Task CerrarAsync()
    {
        if (canal is not null) { await canal.DisposeAsync(); canal = null; }
        if (conexion is not null) { await conexion.DisposeAsync(); conexion = null; }
    }

    public async ValueTask DisposeAsync()
    {
        await CerrarAsync();
        candado.Dispose();
    }
}
