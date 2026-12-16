using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OpenKoqis.Demo.Persistence;

internal sealed class DemoDbContextFactory : IDesignTimeDbContextFactory<DemoDbContext>
{
    private const string DesignTimeConnectionString = "Host=localhost;Database=openkoqis;Username=postgres";

    public DemoDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<DemoDbContext>();
        DemoModule.ConfigureDatabase(options, DesignTimeConnectionString);

        return new DemoDbContext(options.Options);
    }
}
