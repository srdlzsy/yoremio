using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Infrastructure.Persistence;

// Design-time tooling must never start the API or load its production .env.local.
public sealed class YoremioContextFactory : IDesignTimeDbContextFactory<YoremioContext>
{
    public YoremioContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("YOREMIO_DESIGN_CONNECTION")
            ?? "Host=127.0.0.1;Port=55439;Database=yoremio_design;Username=postgres";
        return new YoremioContext(new DbContextOptionsBuilder<YoremioContext>().UseNpgsql(connection).Options);
    }
}
