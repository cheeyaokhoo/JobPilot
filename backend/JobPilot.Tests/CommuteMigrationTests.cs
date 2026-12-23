using JobPilot.Domain.Commute;
using JobPilot.Domain.Jobs;
using JobPilot.Domain.Matching;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace JobPilot.Tests;

public class CommuteMigrationTests
{
    [Fact]
    public async Task WorkplaceUpgradeRetainsHistoricalListing()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        await using var db = new JobPilotDbContext(new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseSqlite(connection, x => x.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261221060312_AddDiscoveryScheduleSlots");
        var job = new Job { Id = Guid.NewGuid(), Title = "Demo", CompanyName = "Example", NormalizedTitle = "demo", NormalizedCompanyName = "example" };
        db.Add(job);
        await db.SaveChangesAsync();
        var source = await db.JobSources.FirstAsync(s => s.Code == "hiredly");
        var id = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO JobSourceListings (Id,JobId,JobSourceId,OriginalTitle,OriginalCompanyName,OriginalUrl,ContentHash,
                FirstSeenAt,LastSeenAt,CreatedAt,UpdatedAt,SourceStatus,OriginalLocation)
            VALUES ({id},{job.Id},{source.Id},'Demo','Example','https://example.test/job','hash',{at},{at},{at},{at},0,'Mock City')
            """);
        await db.Database.MigrateAsync();
        var row = await db.JobSourceListings.SingleAsync();
        Assert.Equal(id, row.Id);
        Assert.Equal("Mock City", row.OriginalLocation);
        Assert.Null(row.WorkplaceEvidenceJson);
        Assert.False(db.Database.HasPendingModelChanges());
        using var check = connection.CreateCommand();
        check.CommandText = "PRAGMA integrity_check";
        Assert.Equal("ok", check.ExecuteScalar());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FreshAndPhaseFiveUpgrade(bool upgrade)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        await using var db = new JobPilotDbContext(new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseSqlite(connection, x => x.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options);
        if (upgrade) await db.GetService<IMigrator>().MigrateAsync("20261215062038_AddPersonalMatching");
        else await db.Database.MigrateAsync();
        var id = Guid.NewGuid();
        db.Add(new ApplicationUser { Id = "owner", UserName = "fixture" });
        db.Add(new Job { Id = id, Title = "Demo", CompanyName = "Company", NormalizedTitle = "demo", NormalizedCompanyName = "company" });
        var match = new MatchingRun { UserId = "owner" };
        db.Add(match);
        db.Add(new JobMatchResult { JobId = id, UserId = "owner", RunId = match.Id, FinalScore = 78, EvidenceCoverage = .55 });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await db.Database.MigrateAsync();
        Assert.Equal(78, (await db.JobMatchResults.SingleAsync()).FinalScore);
        Assert.Equal("Demo", (await db.Jobs.SingleAsync()).Title);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Empty(await db.CommuteRuns.ToArrayAsync());
        db.Add(new UserCommuteSettings { UserId = "owner" });
        db.Add(new CommuteRun { UserId = "owner" });
        db.Add(new CommuteResult { UserId = "owner", JobId = id });
        db.Add(new JobWorkplaceLocation { JobId = id });
        db.Add(new CompanyLocationResearch { Key = "demo" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        db.Add(new UserCommuteSettings { UserId = "owner" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Add(new CommuteRun { UserId = "owner" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        await db.Users.ExecuteDeleteAsync();
        Assert.Empty(await db.CommuteResults.ToArrayAsync());
        Assert.Empty(await db.UserCommuteSettings.ToArrayAsync());
        Assert.Null((await db.CommuteRuns.SingleAsync()).UserId);
        Assert.Single(await db.JobWorkplaceLocations.ToArrayAsync());
        Assert.Single(await db.CompanyLocationResearch.ToArrayAsync());
        using var check = connection.CreateCommand();
        check.CommandText = "PRAGMA foreign_key_check";
        Assert.Null(await check.ExecuteScalarAsync());
        check.CommandText = "PRAGMA integrity_check";
        Assert.Equal("ok", await check.ExecuteScalarAsync());
    }
}
