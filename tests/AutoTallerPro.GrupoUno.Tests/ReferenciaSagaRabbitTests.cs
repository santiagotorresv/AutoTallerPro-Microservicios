using System.Text.Json;
using AutoTallerPro.ClientesVehiculos.Application.CasosDeUso;
using AutoTallerPro.ClientesVehiculos.Application.Puertos;
using AutoTallerPro.ClientesVehiculos.Application.Referencias;
using AutoTallerPro.ClientesVehiculos.Infrastructure.Persistencia;
using AutoTallerPro.Ordenes.Application.CasosDeUso;
using AutoTallerPro.Ordenes.Application.Modelos;
using AutoTallerPro.Ordenes.Application.Puertos;
using AutoTallerPro.Ordenes.Domain;
using AutoTallerPro.Ordenes.Domain.Resultados;
using AutoTallerPro.Ordenes.Infrastructure.Mensajeria;
using AutoTallerPro.Ordenes.Infrastructure.Persistencia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using P1Opciones = AutoTallerPro.ClientesVehiculos.Api.Mensajeria.OpcionesMensajeria;
using P1Participante = AutoTallerPro.ClientesVehiculos.Api.Mensajeria.ParticipanteReferenciasRabbitMq;
using P1Conexion = AutoTallerPro.ClientesVehiculos.Infrastructure.Persistencia.Conexion;
using OrdenesConexion = AutoTallerPro.Ordenes.Infrastructure.Persistencia.Conexion;

namespace AutoTallerPro.GrupoUno.Tests;

public sealed class ReferenciaSagaRabbitFactAttribute : FactAttribute
{
    public ReferenciaSagaRabbitFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("P1_SAGA_POSTGRES") is null
            || Environment.GetEnvironmentVariable("P1_SAGA_RABBIT") != "true")
            Skip = "Ejecutar verificar_referencias.py: bases temporales y topología RabbitMQ exclusiva de prueba.";
    }
}

// PostgreSQL y los consumidores AMQP son reales. La prevalidación HTTP es un doble;
// se comprueba que la decisión final depende del catálogo real leído por la Saga.
[Collection("ReferenciaSagaPostgres")]
public sealed class ReferenciaSagaRabbitTests
{
    [ReferenciaSagaRabbitFact] public Task ReferenciaValidaAvanzaPorRabbitHastaLaReserva() => VerificarAsync(true);
    [ReferenciaSagaRabbitFact] public Task VehiculoAjenoSeRechazaSinPublicarReservas() => VerificarAsync(false);

    private static async Task VerificarAsync(bool propietarioCorrecto)
    {
        var clientesCadena = ReferenciaSagaEntorno.Cadena("P1_SAGA_POSTGRES");
        var ordenesCadena = ReferenciaSagaEntorno.Cadena("P1_SAGA_ORDENES");
        await ReferenciaSagaEntorno.PrepararClientesAsync(clientesCadena);
        var esquemas = Path.Combine(ReferenciaSagaEntorno.Raiz(), "microservices/ordenes/AutoTallerPro.Ordenes.Infrastructure/Esquema");
        foreach (var archivo in new[] { "001_ordenes.sql", "002_validacion_referencia.sql", "004_referencias_separadas.sql" })
            await ReferenciaSagaEntorno.EjecutarArchivoAsync(ordenesCadena, Path.Combine(esquemas, archivo));

        var p1Conexion = new P1Conexion(clientesCadena);
        var clientes = new ClienteRepositorio(p1Conexion);
        var vehiculos = new VehiculoRepositorio(p1Conexion);
        var parteNombre = new string('A', 100);
        var cliente = AutoTallerPro.ClientesVehiculos.Domain.Cliente.Crear(Guid.NewGuid(),
            Random.Shared.Next(1000000, 9999999).ToString(), "Prueba", "71234567", null, true,
            nombres: parteNombre, primerApellido: parteNombre, segundoApellido: parteNombre).Valor;
        Assert.True((await clientes.GuardarAsync(cliente, true, default)).EsExitoso);
        var propietario = cliente.Id;
        if (!propietarioCorrecto)
        {
            var otro = AutoTallerPro.ClientesVehiculos.Domain.Cliente.Crear(Guid.NewGuid(),
                Random.Shared.Next(1000000, 9999999).ToString(), "Otro Propietario", "71234567", null, true).Valor;
            Assert.True((await clientes.GuardarAsync(otro, true, default)).EsExitoso);
            propietario = otro.Id;
        }
        var vehiculo = AutoTallerPro.ClientesVehiculos.Domain.Vehiculo.Crear(Guid.NewGuid(), propietario,
            Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(), "Toyota", "Yaris", null, null, true, esPlacaExtranjera: true).Valor;
        Assert.True((await vehiculos.GuardarAsync(vehiculo, true, default)).EsExitoso);

        var fabrica = new ConnectionFactory
        {
            HostName = "127.0.0.1", Port = int.Parse(Environment.GetEnvironmentVariable("P1_SAGA_RABBIT_PUERTO") ?? "5672"),
            UserName = Environment.GetEnvironmentVariable("P1_SAGA_RABBIT_USUARIO")!,
            Password = Environment.GetEnvironmentVariable("P1_SAGA_RABBIT_CLAVE")!, AutomaticRecoveryEnabled = false
        };
        var prefijo = "test.referencias." + Guid.NewGuid().ToString("N");
        var intercambio = prefijo + ".exchange";
        var colaClientes = prefijo + ".clientes";
        var colaVehiculos = prefijo + ".vehiculos";
        var colaOrdenes = prefijo + ".ordenes";
        var colaServicios = prefijo + ".servicios-observados";
        await using var conexion = await fabrica.CreateConnectionAsync();
        await using var canal = await conexion.CreateChannelAsync(new CreateChannelOptions(true, true));
        await canal.ExchangeDeclareAsync(intercambio, ExchangeType.Topic, durable: true);
        foreach (var cola in new[] { colaClientes, colaVehiculos, colaOrdenes, colaServicios })
            await canal.QueueDeclareAsync(cola, durable: true, exclusive: false, autoDelete: false);
        await canal.QueueBindAsync(colaServicios, intercambio, FabricaMensajes.ReservarServicios);

        var p1Opciones = new P1Opciones
        {
            Habilitada = true, Host = fabrica.HostName, Puerto = fabrica.Port, Usuario = fabrica.UserName,
            Contrasena = fabrica.Password, Exchange = intercambio, ColaClientes = colaClientes, ColaVehiculos = colaVehiculos
        };
        var oOpciones = new OpcionesMensajeria
        {
            Habilitada = true, Host = fabrica.HostName, Puerto = fabrica.Port, Usuario = fabrica.UserName,
            Contrasena = fabrica.Password, Exchange = intercambio, Cola = colaOrdenes
        };
        var ordenConexion = new OrdenesConexion(ordenesCadena);
        var repositorio = new OrdenesPostgres(ordenConexion);
        var auditoria = new BitacoraOrdenesPostgres(ordenConexion);
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AddSingleton(TimeProvider.System);
        servicios.AddSingleton<IOptions<P1Opciones>>(Options.Create(p1Opciones));
        servicios.AddSingleton<IOptions<OpcionesMensajeria>>(Options.Create(oOpciones));
        servicios.AddScoped<IClienteRepositorio>(_ => new ClienteRepositorio(p1Conexion));
        servicios.AddScoped<IVehiculoRepositorio>(_ => new VehiculoRepositorio(p1Conexion));
        servicios.AddScoped<IValidacionesReferencia>(_ => new ValidacionesReferenciaPostgres(p1Conexion));
        servicios.AddScoped<ValidacionReferenciaServicio>();
        servicios.AddScoped<ValidarReferenciaSagaServicio>();
        servicios.AddSingleton<IRepositorioOrdenes>(repositorio);
        servicios.AddSingleton<IBitacoraOrdenes>(auditoria);
        servicios.AddScoped<OrquestadorSaga>();
        servicios.AddSingleton<P1Participante>();
        servicios.AddSingleton<ConsumidorResultadosHosted>();
        await using var proveedor = servicios.BuildServiceProvider();
        var participante = proveedor.GetRequiredService<P1Participante>();
        var consumidor = proveedor.GetRequiredService<ConsumidorResultadosHosted>();
        await using var publicador = new PublicadorRabbitMq(Options.Create(oOpciones),
            proveedor.GetRequiredService<ILogger<PublicadorRabbitMq>>());
        try
        {
            await participante.StartAsync(default);
            await consumidor.StartAsync(default);
            await EsperarAsync(async () => (await canal.QueueDeclarePassiveAsync(colaClientes)).ConsumerCount == 1
                && (await canal.QueueDeclarePassiveAsync(colaVehiculos)).ConsumerCount == 1
                && (await canal.QueueDeclarePassiveAsync(colaOrdenes)).ConsumerCount == 1);
            var catalogo = new Prevalidacion(cliente.Nombre, vehiculo.Placa);
            var alta = new CrearOrdenServicio(repositorio, catalogo, auditoria, TimeProvider.System);
            var solicitud = new SolicitudAltaOrden(cliente.Id, vehiculo.Id, "65a1b2c3d4e5f60718293a4b", [new(Guid.NewGuid(), 2)]);
            var creada = await alta.CrearAsync(solicitud, new("https://id-prueba", "usuario-rabbit"), Guid.NewGuid(), default);
            Assert.True(creada.EsExitoso);
            var id = creada.Valor.OrdenId;
            var outbox = new OutboxOrdenesPostgres(ordenConexion);
            var comando = Assert.Single(await outbox.PendientesAsync(50, default), x => OrdenId(x) == id);
            Assert.Equal(FabricaMensajes.ValidarCliente, comando.RoutingKey);
            await publicador.PublicarAsync(comando, default);
            await outbox.MarcarPublicadoAsync(comando.Id, default);

            await EsperarAsync(async () => (await repositorio.ObtenerAsync(id, default))?.Paso == PasoSaga.ValidarVehiculo);
            Assert.Equal(0u, (await canal.QueueDeclarePassiveAsync(colaServicios)).MessageCount);
            var validarVehiculo = Assert.Single(await outbox.PendientesAsync(50, default), x => OrdenId(x) == id);
            Assert.Equal(FabricaMensajes.ValidarVehiculo, validarVehiculo.RoutingKey);
            Assert.Equal(comando.CorrelationId, validarVehiculo.CorrelationId);
            await publicador.PublicarAsync(validarVehiculo, default);
            await outbox.MarcarPublicadoAsync(validarVehiculo.Id, default);

            await EsperarAsync(async () => (await repositorio.ObtenerAsync(id, default)) is { } o
                && (propietarioCorrecto ? o.Paso == PasoSaga.ReservarServicios : o.Estado == EstadoOrden.Rechazada));
            var guardada = (await repositorio.ObtenerAsync(id, default))!;
            Assert.Equal(302, guardada.ClienteNombre.Length);
            var siguientes = (await outbox.PendientesAsync(50, default)).Where(x => OrdenId(x) == id).ToArray();
            if (propietarioCorrecto)
            {
                var reserva = Assert.Single(siguientes);
                Assert.Equal(FabricaMensajes.ReservarServicios, reserva.RoutingKey);
                await publicador.PublicarAsync(reserva, default);
                await outbox.MarcarPublicadoAsync(reserva.Id, default);
                await EsperarAsync(async () => (await canal.QueueDeclarePassiveAsync(colaServicios)).MessageCount == 1);
                Assert.NotNull(await canal.BasicGetAsync(colaServicios, autoAck: true));
            }
            else
            {
                Assert.Equal("referencia.propietario", guardada.Motivo);
                Assert.Empty(siguientes);
                Assert.Equal(0u, (await canal.QueueDeclarePassiveAsync(colaServicios)).MessageCount);
            }
            await EsperarAsync(async () => await ReferenciaSagaEntorno.ContarPublicadosAsync(clientesCadena, validarVehiculo.MessageId) == 1);
            await publicador.PublicarAsync(validarVehiculo, default);
            await Task.Delay(300);
            foreach (var mensaje in new[] { comando, validarVehiculo })
            {
                Assert.Equal(1, await ReferenciaSagaEntorno.ContarAsync(clientesCadena, "auditoria_referencia", "message_id", mensaje.MessageId));
                Assert.Equal(1, await ReferenciaSagaEntorno.ContarAsync(clientesCadena, "validaciones_referencia", "message_id", mensaje.MessageId));
            }
            Assert.True(await ReferenciaSagaEntorno.ContarAsync(ordenesCadena, "auditoria_orden", "entidad_id", id) >= 3);
        }
        finally
        {
            using var cierre = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await participante.StopAsync(cierre.Token);
            await consumidor.StopAsync(cierre.Token);
            foreach (var cola in new[] { colaClientes, colaVehiculos, colaOrdenes, colaServicios })
                await canal.QueueDeleteAsync(cola, ifUnused: true, ifEmpty: true);
            await canal.ExchangeDeleteAsync(intercambio, ifUnused: false);
        }
    }

    private static Guid OrdenId(MensajeOutbox mensaje)
    {
        using var json = JsonDocument.Parse(mensaje.Cuerpo);
        return json.RootElement.GetProperty("ordenId").GetGuid();
    }

    private static async Task EsperarAsync(Func<Task<bool>> condicion)
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        while (!await condicion()) await Task.Delay(100, limite.Token);
    }

    private sealed class Prevalidacion(string nombre, string placa) : ICatalogosOrden
    {
        public Task<Resultado<ReferenciaCliente>> ValidarReferenciaAsync(Guid c, Guid v, Guid correlacion, CancellationToken ct)
            => Task.FromResult(Resultado<ReferenciaCliente>.Exito(new(nombre, placa)));
        public Task<Resultado<ServicioCatalogo>> ObtenerServicioAsync(Guid id, Guid correlacion, CancellationToken ct)
            => Task.FromResult(Resultado<ServicioCatalogo>.Exito(new(id, "Servicio de prueba", "Prueba", 100m, true)));
        public Task<Resultado<MecanicoCatalogo>> ObtenerMecanicoAsync(string id, Guid correlacion, CancellationToken ct)
            => Task.FromResult(Resultado<MecanicoCatalogo>.Exito(new(id, "Mecánico de prueba", true)));
    }
}
