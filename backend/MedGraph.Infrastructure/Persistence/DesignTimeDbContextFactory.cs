using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MedGraph.Infrastructure.Persistence;

/// <summary>Used only by the EF Core tools to build migrations; it never opens a connection for that.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MedGraphDbContext>
{
    public MedGraphDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<MedGraphDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__Database") ?? "Host=localhost;Database=medgraph")
        .UseSnakeCaseNamingConvention()
        .Options);
}
