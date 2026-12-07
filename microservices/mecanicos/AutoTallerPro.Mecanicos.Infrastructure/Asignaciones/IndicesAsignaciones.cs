using MongoDB.Bson;
using MongoDB.Driver;
namespace AutoTallerPro.Mecanicos.Infrastructure.Asignaciones;

public static class IndicesAsignaciones
{
    public static async Task AsegurarAsync(IMongoDatabase baseDatos, CancellationToken ct)
    {
        await baseDatos.GetCollection<BsonDocument>("auditoria_operaciones").Indexes.CreateManyAsync(new[]
        {
            new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("actorSujeto").Descending("inicio"),
                new CreateIndexOptions { Name = "ix_operaciones_actor_fecha" }),
            new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("correlacionId"),
                new CreateIndexOptions { Name = "ix_operaciones_correlacion" }),
            new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("resultado").Ascending("inicio"),
                new CreateIndexOptions { Name = "ix_operaciones_estado_fecha" })
        }, ct);
        await baseDatos.GetCollection<AsignacionMecanicoDocumento>("asignaciones_mecanico").Indexes.CreateManyAsync(new[]
        {
            new CreateIndexModel<AsignacionMecanicoDocumento>(Builders<AsignacionMecanicoDocumento>.IndexKeys.Ascending(x => x.OrdenId),
                new CreateIndexOptions { Unique = true, Name = "ux_asignaciones_orden" }),
            new CreateIndexModel<AsignacionMecanicoDocumento>(Builders<AsignacionMecanicoDocumento>.IndexKeys.Ascending(x => x.MecanicoId),
                new CreateIndexOptions<AsignacionMecanicoDocumento> { Unique = true, Name = "ux_asignaciones_mecanico_activa", PartialFilterExpression = Builders<AsignacionMecanicoDocumento>.Filter.Eq(x => x.Estado, "Asignada") }),
            new CreateIndexModel<AsignacionMecanicoDocumento>(Builders<AsignacionMecanicoDocumento>.IndexKeys.Ascending(x => x.Estado),
                new CreateIndexOptions { Name = "ix_asignaciones_estado" })
        }, ct);
        await baseDatos.GetCollection<MensajeAsignacionDocumento>("mensajes_mecanicos").Indexes.CreateOneAsync(
            new CreateIndexModel<MensajeAsignacionDocumento>(Builders<MensajeAsignacionDocumento>.IndexKeys.Ascending(x => x.OrdenId),
                new CreateIndexOptions { Name = "ix_mensajes_orden" }), cancellationToken: ct);
        await baseDatos.GetCollection<OutboxAsignacionDocumento>("outbox_mecanicos").Indexes.CreateOneAsync(
            new CreateIndexModel<OutboxAsignacionDocumento>(Builders<OutboxAsignacionDocumento>.IndexKeys
                    .Ascending(x => x.PublicadoUtc).Ascending(x => x.DisponibleUtc).Ascending(x => x.CreadoUtc),
                new CreateIndexOptions { Name = "ix_outbox_pendientes" }), cancellationToken: ct);
        await baseDatos.GetCollection<AuditoriaAsignacionDocumento>("auditoria_mecanicos").Indexes.CreateManyAsync(new[]
        {
            new CreateIndexModel<AuditoriaAsignacionDocumento>(Builders<AuditoriaAsignacionDocumento>.IndexKeys
                    .Ascending(x => x.OrdenId).Descending(x => x.FechaUtc),
                new CreateIndexOptions { Name = "ix_auditoria_orden" }),
            new CreateIndexModel<AuditoriaAsignacionDocumento>(Builders<AuditoriaAsignacionDocumento>.IndexKeys.Ascending(x => x.MessageId),
                new CreateIndexOptions { Name = "ix_auditoria_mensaje" })
        }, ct);
    }
}
