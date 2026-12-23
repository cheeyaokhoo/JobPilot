using System.Text.Json;
using JobPilot.Domain.Jobs;
using JobPilot.Domain.Matching;
using JobPilot.Domain.PersonalJobs;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace JobPilot.Tests;

public class MatchingMigrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FreshAndUpgrade(bool upgrade)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        await using var db = new JobPilotDbContext(new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseSqlite(connection, x => x.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options);
        if (upgrade) await db.GetService<IMigrator>().MigrateAsync("20261215012321_AddPersonalJobs");
        else await db.Database.MigrateAsync();
        var job = new Job { Id = Guid.NewGuid(), Title = "Engineer", NormalizedTitle = "engineer", CompanyName = "Demo", NormalizedCompanyName = "demo" };
        db.Jobs.Add(job);
        db.Users.Add(new ApplicationUser { Id = "user", UserName = "fixture" });
        db.SearchProfiles.Add(new() { UserId = "user", Skills = [new() { SkillName = "C#" }] });
        var historical = new JobPilot.Domain.Jobs.JobSourceListing
        {
            Id = Guid.NewGuid(),
            JobId = job.Id,
            JobSourceId = (await db.JobSources.FirstAsync()).Id,
            OriginalTitle = job.Title,
            OriginalCompanyName = "Demo",
            OriginalUrl = "https://example.test/",
            ContentHash = "hash"
        };
        var personal = new UserJob { UserId = "user", JobId = job.Id };
        personal.Apply(DateTime.UtcNow);
        personal.Application!.Interviews.Add(new JobInterview());
        db.Add(personal);
        await db.SaveChangesAsync();
        await HistoricalListing.Insert(db, historical);
        db.ChangeTracker.Clear();
        async Task<string> Snapshot(bool legacy = false) => JsonSerializer.Serialize(new
        {
            Users = await db.Users.AsNoTracking().ToListAsync(),
            Profiles = await db.SearchProfiles.AsNoTracking().Include(x => x.Skills).ToListAsync(),
            Jobs = await db.Jobs.AsNoTracking().ToListAsync(),
            Listings = await (legacy ? HistoricalListing.BeforeUpgrade(db) : db.JobSourceListings.AsNoTracking()).ToListAsync(),
            Rows = await db.UserJobs.AsNoTracking().ToListAsync(),
            Apps = await db.JobApplications.AsNoTracking().ToListAsync(),
            History = await db.JobApplicationStatusHistory.AsNoTracking().ToListAsync(),
            Rounds = await db.JobInterviews.AsNoTracking().ToListAsync()
        });
        var before = await Snapshot(upgrade);
        await db.Database.MigrateAsync();
        Assert.Equal(before, await Snapshot());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var run = new MatchingRun { UserId = "user" };
        db.Add(run);
        JobMatchResult Result() => new() { JobId = job.Id, RunId = run.Id, UserId = "user", EvidenceCoverage = .5 };
        db.Add(Result());
        await db.SaveChangesAsync();
        async Task Reject(object value)
        {
            db.ChangeTracker.Clear();
            db.Add(value);
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(19, Assert.IsType<SqliteException>(error.InnerException).SqliteErrorCode);
        }
        await Reject(Result());
        await Reject(new MatchingRun { UserId = "user" });
        await Reject(new MatchingRun { UserId = "unknown" });
        await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlRawAsync("UPDATE JobMatchResults SET EvidenceCoverage=2"));
        await db.Database.ExecuteSqlRawAsync("DELETE FROM AspNetUsers");
        Assert.False(await db.JobMatchResults.AnyAsync());
        Assert.Null((await db.MatchingRuns.AsNoTracking().SingleAsync()).UserId);
        using var check = connection.CreateCommand();
        check.CommandText = "PRAGMA foreign_key_check";
        Assert.Null(await check.ExecuteScalarAsync());
        check.CommandText = "PRAGMA integrity_check";
        Assert.Equal("ok", await check.ExecuteScalarAsync());
    }
}
