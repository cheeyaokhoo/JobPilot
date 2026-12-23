using JobPilot.Application.Digests;
using JobPilot.Domain.SearchProfiles;
using JobPilot.Infrastructure.Digests;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using JobPilot.Domain.PersonalJobs;
using static JobPilot.Tests.ExplorerFixture;

namespace JobPilot.Tests;

public sealed class DigestSimulationTests : IClassFixture<ExplorerFixture>
{
    private readonly ExplorerFixture fixture;
    public DigestSimulationTests(ExplorerFixture fixture) => this.fixture = fixture;

    [Fact]
    public async Task WeekdayReportsRespectOwnerHistoryWeekendDiscoveriesAndPublicationBoundaries()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        scope.ServiceProvider.GetRequiredService<DigestOptions>().SchedulerEnabled = true;
        var worker = scope.ServiceProvider.GetRequiredService<DigestWorker>();
        db.Users.Add(new() { Email = "third@example.test", UserName = "third" });
        await db.SaveChangesAsync();
        var users = await db.Users.OrderBy(x => x.Email).Select(x => x.Id).ToArrayAsync();
        await db.SearchProfiles.ExecuteDeleteAsync();
        for (int i = 0; i < users.Length; i++)
        {
            var p = new SearchProfile { Id = Guid.NewGuid(), UserId = users[i], MinimumSalary = 3000 + i * 100 };
            p.Keywords.Add(new() { Keyword = i == 0 ? "Engineer" : "Developer" });
            p.Skills.Add(new() { SkillName = i == 2 ? "SQL" : "C#" });
            p.WorkArrangements.Add(new() { Type = WorkArrangement.Hybrid });
            p.EmploymentTypes.Add(new() { Type = EmploymentType.FullTime });
            p.Locations.Add(new() { CountryCode = "MY", City = "Petaling Jaya" });
            db.SearchProfiles.Add(p);
        }
        await db.SaveChangesAsync();
        foreach (var user in users)
            db.DigestPreferences.Add(new() { UserId = user, Enabled = true });
        var thursday = Start.AddDays(2);
        var saved = new UserJob { UserId = users[0], JobId = Id(301) };
        var ignored = new UserJob { UserId = users[0], JobId = Id(302) };
        var applied = new UserJob { UserId = users[0], JobId = Id(303) };
        saved.Save(true, Start.UtcDateTime);
        ignored.Ignore(true, Start.UtcDateTime);
        applied.Apply(Start.UtcDateTime);
        db.AddRange(saved, ignored, applied);
        var jobs = await db.Jobs.OrderBy(x => x.Id).ToArrayAsync();
        // Timing and per-owner history require jobs relevant to both selected careers.
        foreach (var job in jobs)
        {
            job.FirstDiscoveredAt = Start.AddDays(-10);
            job.Title = "Software Engineer / Developer";
        }
        foreach (var job in jobs.Skip(20).Take(30)) job.FirstDiscoveredAt = Start;
        foreach (var job in jobs.Skip(300).Take(3)) job.FirstDiscoveredAt = thursday.AddHours(12);
        jobs[303].FirstDiscoveredAt = thursday.AddDays(2);
        jobs[304].FirstDiscoveredAt = thursday.AddDays(3);
        jobs[305].FirstDiscoveredAt = thursday.AddDays(4).AddMinutes(-10);
        await db.SaveChangesAsync();

        async Task Tick(int day, int minutes)
        {
            fixture.Now = thursday.AddDays(day).AddMinutes(minutes);
            await worker.Tick("Test", default);
        }

        for (var day = 0; day <= 5; day++)
        {
            await db.JobSourceListings.Where(x => x.JobId.CompareTo(Id(20)) > 0)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastVerifiedAt, thursday.AddDays(day).AddHours(-1)));
            if (day == 4)
            {
                await Tick(day, -16);
                Assert.Equal(6, await db.DailyDigestRuns.CountAsync());
                await Tick(day, -15);
                Assert.Equal(9, await db.DailyDigestRuns.CountAsync());
                await Tick(day, -1);
                Assert.Equal(6, await db.DailyDigests.CountAsync());
            }
            await Tick(day, day == 5 ? 599 : 0);
            await Tick(day, 600);
            Assert.Equal(new[] { 3, 6, 6, 6, 9, 12 }[day], await db.DailyDigests.CountAsync());
        }
        await Tick(6, 600);
        Assert.Equal(12, await db.DailyDigestRuns.CountAsync());
        var reports = await db.DailyDigests.Include(x => x.Items).OrderBy(x => x.DigestDate).ToListAsync();
        foreach (var user in users)
        {
            var daily = reports.Where(x => x.UserId == user).ToArray();
            Assert.Equal(new[] { 20, user == users[0] ? 1 : 3, 2, 1 }, daily.Select(x => x.NewJobCount));
            Assert.Equal(80, daily.SelectMany(x => x.Items).Select(x => x.JobId).Distinct().Count());
            Assert.Contains(daily[1].Items, x => x.JobId == Id(301));
            Assert.Contains(daily[1].Items, x => !x.IsNew && jobs.Skip(20).Take(30).Any(j => j.Id == x.JobId));
            foreach (var report in daily)
            {
                Assert.Equal(20, report.JobCount);
                Assert.All(report.Items, x => Assert.Equal(x.Rank <= report.NewJobCount, x.IsNew));
            }
        }
        Assert.Empty(await db.JobMatchResults.ToListAsync());
        Assert.Equal(0, fixture.Outbound);
    }
}
