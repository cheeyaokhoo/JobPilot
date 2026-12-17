using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobPilot.Application.Companies;
using JobPilot.Domain.Companies;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Companies;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobPilot.Tests;

public class CompanyTests
{
    [Fact]
    public async Task PhaseSixUpgradeAndConcurrentAssociation()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.db");
        var options = new DbContextOptionsBuilder<JobPilotDbContext>().UseSqlite($"Data Source={path};Pooling=False",
            o => o.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options;
        try
        {
            await using var db = new JobPilotDbContext(options);
            await db.GetService<IMigrator>().MigrateAsync("20261215182245_AddCommuteIntelligence");
            var jobs = new[] { " Demo Bhd ", "Demo Bhd", "Demo Sdn Bhd", "Demo", "Demo", "Demos Bhd" }
                .Select(name => new Job { Id = Guid.NewGuid(), CompanyName = name, Title = "Original", NormalizedTitle = "original",
                    NormalizedCompanyName = "demo" }).ToArray();
            db.AddRange(jobs);
            db.Add(new JobPilot.Domain.Commute.JobWorkplaceLocation { JobId = jobs[0].Id });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            await db.Database.MigrateAsync();
            Assert.Equal(5, await db.Companies.CountAsync());
            Assert.Equal(6, await db.JobCompanies.CountAsync());
            Assert.Equal(jobs[0].Id, (await db.JobWorkplaceLocations.SingleAsync()).JobId);
            var links = await db.JobCompanies.Include(x => x.Company).ToDictionaryAsync(x => x.JobId);
            foreach (var job in jobs)
            {
                Assert.Equal(job.CompanyName, (await db.Jobs.FindAsync(job.Id))!.CompanyName);
                Assert.Equal(CompanyIdentity.Key(job), links[job.Id].Company.IdentityKey);
            }
            await Task.WhenAll(jobs.Take(2).Select(job => Task.Run(async () =>
            {
                await using var other = new JobPilotDbContext(options);
                await using var tx = await other.Database.BeginTransactionAsync();
                job.CompanyName = "New Berhad";
                await CompanyIdentity.Associate(other, job, default);
                await tx.CommitAsync();
            })));
            Assert.Equal(2, await db.JobCompanies.CountAsync(x => x.Company.Name == "New Berhad"));
            await db.Database.OpenConnectionAsync();
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "PRAGMA foreign_key_check";
            Assert.Null(await command.ExecuteScalarAsync());
            command.CommandText = "PRAGMA integrity_check";
            Assert.Equal("ok", await command.ExecuteScalarAsync());
            var id = links[jobs[2].Id].CompanyId;
            db.Add(new CompanyResearchRun { CompanyId = id, Initiator = "test" });
            await db.SaveChangesAsync();
            db.Add(new CompanyResearchRun { CompanyId = id, Initiator = "other" });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
            Assert.Equal(1, await ResearchWorker.Recover(db, DateTime.UtcNow, default));
            Assert.Equal("Interrupted", (await db.CompanyResearchRuns.SingleAsync()).Failure);

            var run = new CompanyResearchRun { CompanyId = id, Initiator = "owner" };
            db.Add(run);
            db.Add(new CompanyResearchReport { CompanyId = id, Content = "old" });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var active = await db.CompanyResearchRuns.SingleAsync(x => x.Id == run.Id);
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER reject_publish BEFORE INSERT ON CompanyResearchReports
                BEGIN SELECT RAISE(ABORT, 'simulated write failure'); END;
                """);
            await Assert.ThrowsAsync<DbUpdateException>(() => ResearchWorker.Publish(db, active,
                new(new(1, "Demo", [], []), []), DateTime.UtcNow, default));
            db.ChangeTracker.Clear();
            Assert.Equal("old", (await db.CompanyResearchReports.SingleAsync()).Content);
            Assert.Equal("Running", (await db.CompanyResearchRuns.SingleAsync(x => x.Id == run.Id)).State);
        }
        finally { File.Delete(path); }
    }

    private sealed class Fake : IResearchProvider
    {
        public TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Fail;
        public bool Limited;
        public int Calls;
        public bool Available(Company company) => true;
        public async Task<Publication> Investigate(Company company, CompanyResearchRun run, Func<Task> checkpoint, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            await Release.Task.WaitAsync(ct);
            if (Fail) throw new HttpRequestException("private provider detail");
            return new(new(1, company.Name, Limited ? [] : [new("Overview", "ReportedClaim", "Public company", "E1", "Public company")], []),
                [new("E1", "https://demo.example/", "Demo", "Official", "Search", DateTime.UtcNow, null, "Public company")]);
        }
    }

    [Fact]
    public async Task SharedAccessCancellationCapacityCacheAndRefresh()
    {
        var fake = new Fake();
        var limits = new ResearchOptions();
        var f = new ExplorerFixture { ConfigureTestServices = s =>
        {
            s.AddSingleton(limits);
            s.AddSingleton<IResearchProvider>(fake);
        }};
        await f.InitializeAsync();
        try
        {
            using var scope = f.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            var ids = new List<Guid>();
            foreach (var n in new[] { 1, 2, 3 })
            {
                var job = await db.Jobs.SingleAsync(j => j.Id == ExplorerFixture.Id(n));
                await CompanyIdentity.Associate(db, job, default);
                ids.Add((await db.JobCompanies.SingleAsync(j => j.JobId == job.Id)).CompanyId);
            }
            string Root(int i) => "/api/v1/companies/" + ids[i];
            string Runs(int i) => Root(i) + "/research/runs";
            var user = f.User;
            var paths = (await user.GetFromJsonAsync<JsonElement>("/openapi/v1.json")).GetProperty("paths")
                .EnumerateObject().Where(p => p.Name.StartsWith("/api/v1/companies/")).ToArray();
            Assert.Equal(5, paths.Length);
            foreach (var pathInfo in paths)
            {
                Assert.Contains("CookieAuth", pathInfo.Value.ToString());
                if (pathInfo.Value.TryGetProperty("post", out var post)) Assert.Contains("X-XSRF-TOKEN", post.ToString());
            }
            using var admin = await f.Login(RoleNames.Admin);
            using var anonymous = f.Factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Root(0))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsync(Runs(0), null)).StatusCode);
            foreach (var c in new[] { user, admin })
            {
                var csrf = await c.GetFromJsonAsync<JsonElement>("/api/v1/security/csrf-token");
                c.DefaultRequestHeaders.Add("X-XSRF-TOKEN", csrf.GetProperty("requestToken").GetString());
            }
            Assert.Equal(HttpStatusCode.Conflict, (await user.PostAsync(Runs(0), null)).StatusCode);
            limits.Enabled = true;
            var page = await user.GetFromJsonAsync<JsonElement>(Root(0) + "/jobs?pageSize=1");
            Assert.Equal(ids[0], page.GetProperty("items")[0].GetProperty("companyId").GetGuid());
            Assert.Equal(0, fake.Calls);
            var first = await user.PostAsync(Runs(0), null);
            Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
            var run = (await first.Content.ReadFromJsonAsync<RunView>())!;
            var duplicate = await admin.PostAsync(Runs(0), null);
            Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
            Assert.Equal(run.Id, (await duplicate.Content.ReadFromJsonAsync<RunView>())!.Id);
            var path = Runs(0) + "/" + run.Id;
            var shared = await admin.GetStringAsync(path);
            Assert.DoesNotContain("initiator", shared, StringComparison.OrdinalIgnoreCase);
            Assert.False((await admin.GetFromJsonAsync<RunView>(path))!.CanCancel);
            Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync(path + "/cancel", null)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await user.GetAsync(Runs(1) + "/" + run.Id)).StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, (await user.PostAsync(Runs(1), null)).StatusCode);
            Assert.Equal(HttpStatusCode.TooManyRequests, (await user.PostAsync(Runs(2), null)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await user.PostAsync(path + "/cancel", null)).StatusCode);
            fake.Release.SetResult();
            async Task<CompanyView> Wait(string state)
            {
                for (int i = 0; i < 100; i++)
                {
                    var view = (await admin.GetFromJsonAsync<CompanyView>(Root(1)))!;
                    if (view.LatestRun?.State == state) return view;
                    await Task.Delay(20);
                }
                throw new TimeoutException();
            }
            var initial = await Wait("Completed");
            Assert.Equal("Available", initial.Status);
            Assert.Null((await user.GetFromJsonAsync<CompanyView>(Root(0)))!.Report);
            f.Now = f.Now.AddDays(7).AddTicks(-1);
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync(Runs(1), null)).StatusCode);
            fake.Fail = true;
            f.Now = f.Now.AddTicks(1);
            Assert.Equal(HttpStatusCode.Accepted, (await user.PostAsync(Runs(1), null)).StatusCode);
            var failed = await Wait("Failed");
            Assert.Equal("Stale", failed.Status);
            Assert.Equal(initial.PublishedAt, failed.PublishedAt);
            Assert.Single(failed.Sources);
            Assert.Equal("ProviderFailure", failed.LatestRun!.Failure);
            f.Now = f.Now.AddDays(3).AddTicks(-1);
            Assert.Equal(HttpStatusCode.TooManyRequests, (await user.PostAsync(Runs(1), null)).StatusCode);
            f.Now = f.Now.AddTicks(1);
            fake.Fail = false;
            fake.Limited = true;
            Assert.Equal(HttpStatusCode.Accepted, (await user.PostAsync(Runs(1), null)).StatusCode);
            Assert.Equal("LimitedInformation", (await Wait("Completed")).Status);
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync(Runs(1), null)).StatusCode);
            Assert.Equal(0, f.Outbound);
        }
        finally { await f.DisposeAsync(); }
    }
}
