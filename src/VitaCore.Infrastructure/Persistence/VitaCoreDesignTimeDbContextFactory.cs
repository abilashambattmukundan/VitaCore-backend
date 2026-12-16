using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace VitaCore.Infrastructure.Persistence;

/// <summary>
/// Supplies the configured PostgreSQL connection to EF tooling without booting the API host.
/// Authentication remains mandatory when the API itself starts outside the Testing environment.
/// </summary>
public sealed class VitaCoreDesignTimeDbContextFactory : IDesignTimeDbContextFactory<VitaCoreDbContext>
{
    public VitaCoreDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__VitaCore");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set ConnectionStrings__VitaCore before running EF Core design-time commands.");

        var options = new DbContextOptionsBuilder<VitaCoreDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new VitaCoreDbContext(options);
    }
}
