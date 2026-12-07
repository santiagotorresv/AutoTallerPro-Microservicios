using AutoTallerPro.Auditoria;
using MongoDB.Bson;
using MongoDB.Driver;
namespace AutoTallerPro.Mecanicos.Infrastructure.Auditoria;

public sealed class AuditoriaOperaciones(IMongoDatabase baseDatos) : IAuditoriaOperaciones
{
    private readonly IMongoCollection<BsonDocument> registros = baseDatos.GetCollection<BsonDocument>("auditoria_operaciones");
    public Task IniciarAsync(RegistroOperacionHttp r, CancellationToken ct)
        => registros.InsertOneAsync(new BsonDocument { ["_id"] = r.Id.ToString(), ["actorEmisor"] = r.Emisor,
            ["actorSujeto"] = r.Sujeto, ["usuario"] = (BsonValue?)r.Usuario ?? BsonNull.Value,
            ["metodo"] = r.Metodo, ["ruta"] = r.Ruta, ["recursoId"] = (BsonValue?)r.RecursoId ?? BsonNull.Value,
            ["correlacionId"] = r.CorrelacionId.ToString(), ["inicio"] = r.Inicio.UtcDateTime,
            ["resultado"] = "EnCurso" }, cancellationToken: ct);
    public async Task CompletarAsync(Guid id, int estadoHttp, DateTimeOffset fin, CancellationToken ct)
    {
        var cambio = Builders<BsonDocument>.Update.Set("estadoHttp", estadoHttp).Set("fin", fin.UtcDateTime)
            .Set("resultado", estadoHttp < 400 ? "Exitoso" : "Fallido");
        var resultado = await registros.UpdateOneAsync(Builders<BsonDocument>.Filter.Eq("_id", id.ToString()), cambio,
            cancellationToken: ct);
        if (resultado.MatchedCount != 1) throw new InvalidOperationException("No existe el inicio de auditoría.");
    }
}
