using JobPilot.Infrastructure.Persistence;
using JobPilot.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace JobPilot.Tests;

public sealed class FoundationTests
{
    [Fact]
    public void InvitationCodeVerifierIsRequiredAndUnique()
    {
        var options = new DbContextOptionsBuilder<JobPilotDbContext>().UseSqlite("Data Source=:memory:").Options;
        using var db = new JobPilotDbContext(options);
        var index = db.Model.FindEntityType(typeof(Invitation))!.GetIndexes()
            .Single(candidate => candidate.Properties.Select(property => property.Name).SequenceEqual([nameof(Invitation.CodeHash)]));
        Assert.True(index.IsUnique);
    }

    [Theory]
    [InlineData("Sqlite", "Microsoft.EntityFrameworkCore.Sqlite", "JobPilot.Migrations.Sqlite")]
    [InlineData("PostgreSQL", "Npgsql.EntityFrameworkCore.PostgreSQL", "JobPilot.Migrations.PostgreSql")]
    public void ProviderConfigurationSelectsMatchingProviderAndMigrationsAssembly(string provider, string expectedProvider, string expectedAssembly)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider,
            ["ConnectionStrings:Default"] = provider == "Sqlite" ? "Data Source=:memory:" : "Host=localhost;Database=test;Username=test;Password=test"
        }).Build();
        var services = new ServiceCollection();
        services.AddJobPilotInfrastructure(configuration, isDevelopment: true);
        using var serviceProvider = services.BuildServiceProvider();
        using var db = serviceProvider.GetRequiredService<JobPilotDbContext>();

        Assert.Equal(expectedProvider, db.Database.ProviderName);
        var relationalOptions = db.GetService<IDbContextOptions>().Extensions.OfType<RelationalOptionsExtension>().Single();
        Assert.Equal(expectedAssembly, relationalOptions.MigrationsAssembly);
    }

    [Fact]
    public void ApiStartupDoesNotCreateSchemaOrApplyMigrations()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"jobpilot-no-auto-migrate-{Guid.NewGuid():N}.db");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["ConnectionStrings:Default"] = $"Data Source={databasePath}"
            })));

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        using var connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
        Assert.Equal(0L, command.ExecuteScalar());
    }

    [Fact]
    public async Task SqliteMigrationCreatesIdentityInvitationAndHistoryTables()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"jobpilot-sqlite-migration-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "verification.db");
        var options = new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False", sqlite => sqlite.MigrationsAssembly("JobPilot.Migrations.Sqlite"))
            .Options;

        await using (var db = new JobPilotDbContext(options))
        {
            await db.Database.MigrateAsync();
        }

        var names = new List<string>();
        await using (var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) names.Add(reader.GetString(0));
        }

        Assert.Contains("AspNetUsers", names);
        Assert.Contains("AspNetRoles", names);
        Assert.Contains("AspNetUserRoles", names);
        Assert.Contains("Invitations", names);
        Assert.Contains("__EFMigrationsHistory", names);
        Directory.Delete(directory, recursive: true);
    }
}
