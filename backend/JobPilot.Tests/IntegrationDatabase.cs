using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace JobPilot.Tests;

// Opt-in only. Never consume an application connection string. Clones live only
// in the disposable cluster, which is removed as a unit after the test run.
internal static class IntegrationDatabase
{
    public static bool Postgres => Environment.GetEnvironmentVariable("JOBPILOT_TEST_PG_PASSWORD") != null;
    public static string Provider => Postgres ? "PostgreSQL" : "Sqlite";

    public static async Task<string> Create(string sqlite)
    {
        if (!Postgres) return sqlite;
        var config = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = 15439, Username = "jp9local", Database = "postgres",
            Password = Environment.GetEnvironmentVariable("JOBPILOT_TEST_PG_PASSWORD"),
            Pooling = false, SslMode = SslMode.Disable
        };
        await using var admin = new NpgsqlConnection(config.ConnectionString);
        await admin.OpenAsync();
        var name = $"jp9b_{Guid.NewGuid():N}";
        await using var command = new NpgsqlCommand($"CREATE DATABASE {name} TEMPLATE jp9b_template", admin);
        await command.ExecuteNonQueryAsync();
        config.Database = name;
        config.Pooling = true;
        config.MaxPoolSize = 5;
        config.ConnectionPruningInterval = 1;
        config.ConnectionIdleLifetime = 3;
        await using var db = new JobPilotDbContext(Options(config.ConnectionString));
        await Verify(db, config.ConnectionString);
        return config.ConnectionString;
    }

    public static DbContextOptions<JobPilotDbContext> Options(string cs)
    {
        var builder = new DbContextOptionsBuilder<JobPilotDbContext>();
        return Postgres
            ? builder.UseNpgsql(cs, o => o.MigrationsAssembly("JobPilot.Migrations.PostgreSql")).Options
            : builder.UseSqlite(cs, o => o.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options;
    }

    public static async Task Verify(JobPilotDbContext db, string cs)
    {
        if (!Postgres) return;
        var expected = new NpgsqlConnectionStringBuilder(cs);
        var connection = Assert.IsType<NpgsqlConnection>(db.Database.GetDbConnection());
        var actual = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        Assert.Equal("127.0.0.1", actual.Host);
        Assert.Equal(15439, actual.Port);
        Assert.Equal(expected.Database, actual.Database);
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var query = new NpgsqlCommand("SELECT current_database()", connection);
            Assert.Equal(expected.Database, await query.ExecuteScalarAsync());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
