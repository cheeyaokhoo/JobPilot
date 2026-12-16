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
