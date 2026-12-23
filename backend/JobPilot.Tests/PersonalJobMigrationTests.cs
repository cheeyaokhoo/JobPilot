using System.Text.Json;
using JobPilot.Domain.Jobs;
using JobPilot.Domain.PersonalJobs;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace JobPilot.Tests;

public class PersonalJobMigrationTests
{
    [Fact]
    public async Task Upgrade_preserves_global_rows_and_enforces_constraints()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<JobPilotDbContext>().UseSqlite(connection,
            sql => sql.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options;
        await using var db = new JobPilotDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("20261214124353_AddApplicationUrls");
        var job = new Job { Id = Guid.NewGuid(), Title = "C#", NormalizedTitle = "c", CompanyName = "Example", NormalizedCompanyName = "example" };
        db.Jobs.Add(job);
        var historical = new JobPilot.Domain.Jobs.JobSourceListing
        {
            Id = Guid.NewGuid(), JobId = job.Id, JobSourceId = (await db.JobSources.FirstAsync()).Id,
            OriginalTitle = job.Title, OriginalCompanyName = job.CompanyName, ContentHash = "hash",
            OriginalUrl = "https://example.test/", SalaryEvidenceJson = "salary", ApplicationUrlsJson = "urls"
        };
        db.Users.Add(new ApplicationUser { Id = "owner", UserName = "owner" });
        db.SearchProfiles.Add(new() { Id = Guid.NewGuid(), UserId = "owner", MinimumSalary = 3500,
            Skills = [new() { Id = Guid.NewGuid(), SkillName = "C#" }] });
        await db.SaveChangesAsync();
        await HistoricalListing.Insert(db, historical);
        db.ChangeTracker.Clear();
        async Task<string> Snapshot(bool legacy = false) => JsonSerializer.Serialize(new
        {
            Jobs = await db.Jobs.AsNoTracking().ToArrayAsync(),
            Listings = await (legacy ? HistoricalListing.BeforeUpgrade(db) : db.JobSourceListings.AsNoTracking()).ToArrayAsync()
        });
        var before = await Snapshot(true);
        async Task<string> IdentitySnapshot() => JsonSerializer.Serialize(new
        {
            Users = await db.Users.AsNoTracking().ToArrayAsync(),
            Profiles = await db.SearchProfiles.AsNoTracking().Include(x => x.Skills).ToArrayAsync()
        });
        var privateBefore = await IdentitySnapshot();
        await db.Database.MigrateAsync();
        Assert.Equal(before, await Snapshot());
        Assert.Equal(privateBefore, await IdentitySnapshot());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var row = new UserJob { UserId = "owner", JobId = job.Id };
        row.Apply(DateTime.UtcNow);
        row.Application!.Interviews.Add(new JobInterview());
        db.UserJobs.Add(row);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        async Task Rejected(FormattableString sql)
        {
            var error = await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlInterpolatedAsync(sql));
            Assert.Equal(19, error.SqliteErrorCode);
        }
        await Rejected($"UPDATE UserJobs SET IsSaved=1, IsIgnored=1");
        await Rejected($"UPDATE UserJobs SET JobId={Guid.NewGuid()}");
        await Rejected($"UPDATE UserJobs SET UserId='unknown'");
        await Rejected($"DELETE FROM Jobs WHERE Id={job.Id}");
        await Rejected($"INSERT INTO UserJobs (Id,UserId,JobId,IsSaved,IsIgnored,CreatedAt,UpdatedAt) SELECT {Guid.NewGuid()},UserId,JobId,0,0,CreatedAt,UpdatedAt FROM UserJobs");
        await Rejected($"INSERT INTO JobApplications (Id,UserJobId,Status,AppliedAt,CreatedAt,UpdatedAt,StatusChangedAt) SELECT {Guid.NewGuid()},UserJobId,Status,AppliedAt,CreatedAt,UpdatedAt,StatusChangedAt FROM JobApplications");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM AspNetUsers WHERE Id='owner'");
        Assert.False(await db.UserJobs.AnyAsync());
        Assert.False(await db.JobApplications.AnyAsync());
        Assert.False(await db.JobApplicationStatusHistory.AnyAsync());
        Assert.False(await db.JobInterviews.AnyAsync());
        Assert.Equal(before, await Snapshot());
        using var check = connection.CreateCommand();
        check.CommandText = "PRAGMA foreign_key_check";
        Assert.Null(await check.ExecuteScalarAsync());
    }
}
