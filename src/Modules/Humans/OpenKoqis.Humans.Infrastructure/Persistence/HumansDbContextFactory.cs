using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// Creates <see cref="HumansDbContext"/> for <c>dotnet ef</c>; generating migrations needs no live database.
/// </summary>
internal sealed class HumansDbContextFactory : IDesignTimeDbContextFactory<HumansDbContext>
{
    private const string DesignTimeConnectionString = "Host=localhost;Database=openkoqis;Username=postgres";

    public HumansDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<HumansDbContext>();
        HumansInfrastructureExtensions.ConfigureDatabase(options, DesignTimeConnectionString);

        return new HumansDbContext(options.Options);
    }
}
