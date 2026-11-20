using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace JobPilot.Infrastructure.Persistence;

public sealed class JobPilotDesignTimeFactory : IDesignTimeDbContextFactory<JobPilotDbContext>
{
    public JobPilotDbContext CreateDbContext(string[] args)
    {
        var provider = ReadArgument(args, "--provider")
            ?? Environment.GetEnvironmentVariable("JOBPILOT_MIGRATIONS_PROVIDER")
            ?? "Sqlite";
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Default");
        var options = new DbContextOptionsBuilder<JobPilotDbContext>();

        if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            connection ??= "Data Source=" + Path.Combine(Path.GetTempPath(), "jobpilot-migrations", "design.db");
            options.UseSqlite(connection, sqlite => sqlite.MigrationsAssembly("JobPilot.Migrations.Sqlite"));
        }
        else if (provider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase))
        {
            connection ??= "Host=localhost;Database=jobpilot;Username=jobpilot;Password=design-time-only";
            options.UseNpgsql(connection, postgres => postgres.MigrationsAssembly("JobPilot.Migrations.PostgreSql"));
        }
        else
        {
            throw new InvalidOperationException("Design-time provider must be Sqlite or PostgreSQL.");
        }

        return new JobPilotDbContext(options.Options);
    }

    private static string? ReadArgument(string[] args, string name)
    {
        var index = Array.FindIndex(args, argument => argument.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
