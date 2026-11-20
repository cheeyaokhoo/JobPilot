using System.Globalization;
using JobPilot.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace JobPilot.Tests;

/// <summary>
/// DB-001: SQLite stores invitation timestamps as UTC ticks (INTEGER); PostgreSQL keeps timestamp with time zone.
/// </summary>
public sealed class InvitationTimestampStorageTests : IDisposable
{
    private const string InitialMigration = "20261117033936_InitialIdentityAndInvitations";
    private const string EfSqliteTextFormat = "yyyy-MM-dd HH:mm:ss.FFFFFFFzzz";
    private static readonly string[] TimestampColumns = ["CreatedAt", "ExpiresAt", "RedeemedAt", "RevokedAt"];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"jobpilot-timestamps-{Guid.NewGuid():N}");
    private readonly string _connectionString;

    public InvitationTimestampStorageTests()
    {
        Directory.CreateDirectory(_directory);
        _connectionString = $"Data Source={Path.Combine(_directory, "timestamps.db")};Pooling=False";
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    private JobPilotDbContext NewSqliteContext() => new(new DbContextOptionsBuilder<JobPilotDbContext>()
        .UseSqlite(_connectionString, sqlite => sqlite.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options);

    [Fact]
    public void SqliteMapsInvitationTimestampsToIntegerUtcTicksAndPostgreSqlKeepsNativeTimestamps()
    {
        using var sqlite = NewSqliteContext();
        using var postgres = new JobPilotDbContext(new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseNpgsql("Host=localhost;Database=model-only;Username=test;Password=test").Options);
        var sqliteEntity = sqlite.Model.FindEntityType(typeof(Invitation))!;
        var postgresEntity = postgres.Model.FindEntityType(typeof(Invitation))!;

        foreach (var column in TimestampColumns)
        {
            var sqliteProperty = sqliteEntity.FindProperty(column)!;
            Assert.Equal("INTEGER", sqliteProperty.GetColumnType());
            Assert.Equal(typeof(long), sqliteProperty.GetValueConverter()!.ProviderClrType);

            var postgresProperty = postgresEntity.FindProperty(column)!;
            Assert.Null(postgresProperty.GetValueConverter());
            Assert.Equal("timestamp with time zone", postgresProperty.GetColumnType());
        }
    }

    [Fact]
    public async Task TimestampsRoundTripAsUtcTicksWithFullPrecisionAndNulls()
    {
        var userId = await MigrateAndCreateUserAsync();
        var created = new DateTimeOffset(2026, 11, 19, 16, 30, 45, TimeSpan.FromHours(8)).AddTicks(1_234_567);
        var revoked = new DateTimeOffset(2026, 11, 19, 3, 0, 0, TimeSpan.FromHours(-5)).AddTicks(1);

        long id;
        await using (var db = NewSqliteContext())
        {
            var invitation = new Invitation { CodeHash = "round-trip", CreatedByUserId = userId, CreatedAt = created, ExpiresAt = created.AddDays(7), IsRevoked = true, RevokedAt = revoked };
            db.Invitations.Add(invitation);
            await db.SaveChangesAsync();
            id = invitation.Id;
        }

        await using (var db = NewSqliteContext())
        {
            var stored = await db.Invitations.AsNoTracking().SingleAsync(item => item.Id == id);
            Assert.Equal(created.UtcTicks, stored.CreatedAt.UtcTicks);
            Assert.Equal(TimeSpan.Zero, stored.CreatedAt.Offset);
            Assert.Equal(created, stored.CreatedAt); // DateTimeOffset equality compares instants.
            Assert.Equal(created.AddDays(7).UtcTicks, stored.ExpiresAt.UtcTicks);
            Assert.Null(stored.RedeemedAt);
            Assert.Equal(revoked.UtcTicks, stored.RevokedAt!.Value.UtcTicks);
        }

        var raw = await ReadRawAsync(id);
        Assert.Equal(("integer", (object)created.UtcTicks), raw["CreatedAt"]);
        Assert.Equal(("null", (object)DBNull.Value), raw["RedeemedAt"]);
        Assert.Equal(("integer", (object)revoked.UtcTicks), raw["RevokedAt"]);
    }

    [Fact]
    public async Task OrderingRangeEqualityAndBulkUpdateTranslateToSql()
    {
        var userId = await MigrateAndCreateUserAsync();
        var baseline = new DateTimeOffset(2026, 11, 19, 0, 0, 0, TimeSpan.Zero);
        await using (var db = NewSqliteContext())
        {
            // Non-UTC offsets: local clock order (+09:00 at 08:00 < +00:00 at 01:00) differs from UTC order.
            db.Invitations.AddRange(
                new Invitation { CodeHash = "a", CreatedByUserId = userId, CreatedAt = new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.FromHours(9)), ExpiresAt = baseline.AddDays(1) },
                new Invitation { CodeHash = "b", CreatedByUserId = userId, CreatedAt = new DateTimeOffset(2026, 11, 19, 1, 0, 0, TimeSpan.Zero), ExpiresAt = baseline.AddDays(-1) },
                new Invitation { CodeHash = "c", CreatedByUserId = userId, CreatedAt = new DateTimeOffset(2026, 11, 18, 20, 0, 0, TimeSpan.FromHours(-5)), ExpiresAt = baseline });
            await db.SaveChangesAsync();
        }

        await using (var db = NewSqliteContext())
        {
            // UTC instants: a = 18th 23:00, b = 19th 01:00, c = 19th 01:00 + 0 → tie broken by CodeHash.
            var ordered = await db.Invitations.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.CodeHash).Select(item => item.CodeHash).ToListAsync();
            Assert.Equal(["b", "c", "a"], ordered);
            Assert.Equal(["a"], await db.Invitations.Where(item => item.ExpiresAt > baseline).Select(item => item.CodeHash).ToListAsync());
            Assert.Equal(2, await db.Invitations.CountAsync(item => item.ExpiresAt <= baseline));
            Assert.Equal(["c"], await db.Invitations.Where(item => item.ExpiresAt == baseline).Select(item => item.CodeHash).ToListAsync());
            Assert.Equal(3, await db.Invitations.CountAsync(item => item.RedeemedAt == null));

            var revokedAt = baseline.AddHours(3).AddTicks(7);
            var updated = await db.Invitations.Where(item => item.ExpiresAt > baseline && item.RevokedAt == null)
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsRevoked, true).SetProperty(item => item.RevokedAt, revokedAt));
            Assert.Equal(1, updated);
            Assert.Equal(revokedAt, await db.Invitations.Where(item => item.CodeHash == "a").Select(item => item.RevokedAt).SingleAsync());
            Assert.Equal(1, await db.Invitations.CountAsync(item => item.RevokedAt >= revokedAt));
        }
    }

    [Fact]
    public async Task MigrationConvertsExistingTextTimestampsToUtcTicksAndDownRestoresSameInstants()
    {
        var rows = new (string Created, string Expires, string? Redeemed, string? Revoked)[]
        {
            ("2026-11-19 16:30:45.1234567+08:00", "2026-11-26 16:30:45.1234567+08:00", null, null),
            ("2026-11-20 08:30:45+00:00", "2026-11-27 08:30:45+00:00", "2026-11-21 00:00:00.0000001+00:00", null),
            ("2026-01-01 00:00:00.5-05:30", "2026-01-31 23:59:59.999+14:00", null, "2026-01-02 12:00:00.05+00:00"),
        };
        await using (var db = NewSqliteContext()) await db.GetService<IMigrator>().MigrateAsync(InitialMigration);
        var userId = await InsertRawUserAsync();
        foreach (var (created, expires, redeemed, revoked) in rows)
            await ExecuteAsync("INSERT INTO \"Invitations\" (\"CodeHash\", \"CreatedByUserId\", \"CreatedAt\", \"ExpiresAt\", \"RedeemedAt\", \"IsRevoked\", \"RevokedAt\", \"RowVersion\") VALUES ($hash, $user, $created, $expires, $redeemed, 0, $revoked, 0)",
                ("$hash", created), ("$user", userId), ("$created", created), ("$expires", expires), ("$redeemed", redeemed), ("$revoked", revoked));

        await using (var db = NewSqliteContext()) await db.Database.MigrateAsync();

        for (var id = 1L; id <= rows.Length; id++)
        {
            var source = rows[id - 1];
            var raw = await ReadRawAsync(id);
            var texts = new[] { source.Created, source.Expires, source.Redeemed, source.Revoked };
            for (var i = 0; i < TimestampColumns.Length; i++)
            {
                if (texts[i] is null)
                    Assert.Equal(("null", (object)DBNull.Value), raw[TimestampColumns[i]]);
                else
                    Assert.Equal(("integer", (object)DateTimeOffset.Parse(texts[i]!, CultureInfo.InvariantCulture).UtcTicks), raw[TimestampColumns[i]]);
            }
        }

        await using (var db = NewSqliteContext())
        {
            var listed = await db.Invitations.OrderByDescending(item => item.CreatedAt).Select(item => item.Id).ToListAsync();
            Assert.Equal([2L, 1L, 3L], listed);
        }

        await using (var db = NewSqliteContext()) await db.GetService<IMigrator>().MigrateAsync(InitialMigration);

        for (var id = 1L; id <= rows.Length; id++)
        {
            var source = rows[id - 1];
            var raw = await ReadRawAsync(id);
            var texts = new[] { source.Created, source.Expires, source.Redeemed, source.Revoked };
            for (var i = 0; i < TimestampColumns.Length; i++)
            {
                if (texts[i] is null)
                {
                    Assert.Equal("null", raw[TimestampColumns[i]].Type);
                    continue;
                }
                var expectedUtc = DateTimeOffset.Parse(texts[i]!, CultureInfo.InvariantCulture).ToUniversalTime();
                Assert.Equal(("text", (object)expectedUtc.ToString(EfSqliteTextFormat, CultureInfo.InvariantCulture)), raw[TimestampColumns[i]]);
            }
        }
    }

    [Fact]
    public async Task MigrationAbortsInsteadOfDiscardingUnparseableTimestamps()
    {
        await using (var db = NewSqliteContext()) await db.GetService<IMigrator>().MigrateAsync(InitialMigration);
        var userId = await InsertRawUserAsync();
        await ExecuteAsync("INSERT INTO \"Invitations\" (\"CodeHash\", \"CreatedByUserId\", \"CreatedAt\", \"ExpiresAt\", \"IsRevoked\", \"RevokedAt\", \"RowVersion\") VALUES ('bad', $user, '2026-11-19 00:00:00+00:00', '2026-11-26 00:00:00+00:00', 1, 'not-a-timestamp', 0)",
            ("$user", userId));

        await using var context = NewSqliteContext();
        var error = await Assert.ThrowsAsync<SqliteException>(() => context.Database.MigrateAsync());
        Assert.Contains("CHECK constraint failed", error.Message);
    }

    private async Task<string> MigrateAndCreateUserAsync()
    {
        await using (var db = NewSqliteContext()) await db.Database.MigrateAsync();
        return await InsertRawUserAsync();
    }

    private async Task<string> InsertRawUserAsync()
    {
        const string userId = "timestamp-test-user";
        await ExecuteAsync("INSERT INTO \"AspNetUsers\" (\"Id\", \"EmailConfirmed\", \"PhoneNumberConfirmed\", \"TwoFactorEnabled\", \"LockoutEnabled\", \"AccessFailedCount\") VALUES ($id, 0, 0, 0, 0, 0)", ("$id", userId));
        return userId;
    }

    private async Task ExecuteAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<Dictionary<string, (string Type, object Value)>> ReadRawAsync(long id)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT " + string.Join(", ", TimestampColumns.Select(column => $"typeof(\"{column}\"), \"{column}\"")) + " FROM \"Invitations\" WHERE \"Id\" = $id";
        command.Parameters.AddWithValue("$id", id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        var result = new Dictionary<string, (string Type, object Value)>();
        for (var i = 0; i < TimestampColumns.Length; i++)
            result[TimestampColumns[i]] = (reader.GetString(i * 2), reader.GetValue(i * 2 + 1));
        return result;
    }
}
