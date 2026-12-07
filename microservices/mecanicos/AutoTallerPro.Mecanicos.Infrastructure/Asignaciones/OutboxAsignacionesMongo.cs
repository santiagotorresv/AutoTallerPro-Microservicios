using System.Text.Json;
using MongoDB.Driver;
using AutoTallerPro.Mecanicos.Application.Puertos;
using AutoTallerPro.Mecanicos.Domain.Asignaciones;
namespace AutoTallerPro.Mecanicos.Infrastructure.Asignaciones;

public sealed class OutboxAsignacionesMongo(IMongoDatabase baseDatos) : IOutboxAsignaciones
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly IMongoCollection<OutboxAsignacionDocumento> coleccion = baseDatos.GetCollection<OutboxAsignacionDocumento>("outbox_mecanicos");

    public async Task<EntregaOutboxAsignacion?> TomarAsync(CancellationToken ct)
    {
        var ahora = DateTime.UtcNow;
        var filtro = Builders<OutboxAsignacionDocumento>.Filter.And(
            Builders<OutboxAsignacionDocumento>.Filter.Eq(x => x.PublicadoUtc, null),
            Builders<OutboxAsignacionDocumento>.Filter.Lte(x => x.DisponibleUtc, ahora));
        var cambios = Builders<OutboxAsignacionDocumento>.Update
            .Set(x => x.Arrendamiento, Guid.NewGuid())
            .Inc(x => x.Intentos, 1)
            .Set(x => x.DisponibleUtc, ahora.AddSeconds(30));
        var documento = await coleccion.FindOneAndUpdateAsync(filtro, cambios,
            new FindOneAndUpdateOptions<OutboxAsignacionDocumento>
            {
                Sort = Builders<OutboxAsignacionDocumento>.Sort.Ascending(x => x.CreadoUtc),
                ReturnDocument = ReturnDocument.After
            }, ct);
        if (documento is null) return null;
        var mensaje = JsonSerializer.Deserialize<ResultadoMensajeAsignacion>(documento.Evento, Json)!;
        return new(mensaje, documento.Arrendamiento!.Value);
    }

    public async Task<bool> ConfirmarAsync(EntregaOutboxAsignacion entrega, CancellationToken ct)
    {
        var cambios = Builders<OutboxAsignacionDocumento>.Update
            .Set(x => x.PublicadoUtc, DateTime.UtcNow)
            .Set(x => x.Arrendamiento, null);
        var resultado = await coleccion.UpdateOneAsync(
            x => x.Id == Clave(entrega) && x.Arrendamiento == entrega.Arrendamiento && x.PublicadoUtc == null, cambios, cancellationToken: ct);
        return resultado.ModifiedCount == 1;
    }

    public async Task PosponerAsync(EntregaOutboxAsignacion entrega, CancellationToken ct)
    {
        var cambios = Builders<OutboxAsignacionDocumento>.Update
            .Set(x => x.Arrendamiento, null)
            .Set(x => x.DisponibleUtc, DateTime.UtcNow.AddSeconds(5));
        await coleccion.UpdateOneAsync(
            x => x.Id == Clave(entrega) && x.Arrendamiento == entrega.Arrendamiento && x.PublicadoUtc == null, cambios, cancellationToken: ct);
    }

    private static string Clave(EntregaOutboxAsignacion entrega)
        => AsignacionMecanicoRepositorio.ClaveOutbox(entrega.Mensaje.EventoId);
}
