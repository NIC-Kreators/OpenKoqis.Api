using MongoDB.Driver;
using OpenKoqis.Domain.Models;

namespace OpenKoqis.Server.Services;

public class MongoDbService
{
    private const string BinsCollectionName = "Bins";

    public IMongoCollection<Bin> Bins { get; }

    public MongoDbService(IMongoDatabase database)
    {
        Bins = database.GetCollection<Bin>(BinsCollectionName);
    }
}
