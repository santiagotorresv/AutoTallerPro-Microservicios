using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using AutoTallerPro.Mecanicos.Application.Puertos;
using AutoTallerPro.Mecanicos.Domain.Asignaciones;
namespace AutoTallerPro.Mecanicos.Api.Mensajeria;

public sealed class RabbitMqPublicadorResultadoAsignacion(IOptions<OpcionesMensajeria> opciones, ILogger<RabbitMqPublicadorResultadoAsignacion> registro)
    : IPublicadorResultadoAsignacion, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim candado = new(1, 1);
    private readonly OpcionesMensajeria configuracion = opciones.Value;
    private IConnection? conexion;
    private IChannel? canal;

    public async Task PublicarConfirmadoAsync(ResultadoMensajeAsignacion mensaje, CancellationToken ct)
    {
        await candado.WaitAsync(ct);
        try
        {
            var actual = await CanalAsync(ct);
            var propiedades = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                MessageId = mensaje.EventoId.ToString("D"),
                CorrelationId = mensaje.Contexto.CorrelationId.ToString("D"),
                Type = mensaje.Operacion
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
                await actual.BasicPublishAsync(configuracion.Exchange, Ruta(mensaje), mandatory: true, propiedades, JsonSerializer.SerializeToUtf8Bytes(mensaje, Json), ct);
                if (devuelto) throw new InvalidOperationException("El broker devolvió el resultado porque no tiene ruta.");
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
            ClientProvidedName = "mecanicos-publicador", AutomaticRecoveryEnabled = true
        };
        conexion = await fabrica.CreateConnectionAsync(ct);
        canal = await conexion.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        if (configuracion.DeclararTopologia)
            await canal.ExchangeDeclareAsync(configuracion.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        registro.LogInformation("Publicador de resultados de mecánicos conectado a RabbitMQ.");
        return canal;
    }

    private string Ruta(ResultadoMensajeAsignacion mensaje) => mensaje.Resultado.EsExitoso
        ? mensaje.Operacion == "Asignar" ? configuracion.RoutingKeyAsignado : configuracion.RoutingKeyLiberado
        : configuracion.RoutingKeyRechazado;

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
