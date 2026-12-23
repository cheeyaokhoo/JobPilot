using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobPilot.Application.Companies;
using JobPilot.Infrastructure.Companies;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobPilot.Tests;

public class CompanyFlowTests
{
    [Fact]
    public void RejectDevelopmentAndMismatchedTargetsBeforeOpening()
    {
        var root = Path.Combine(TestRepositoryPaths.Root, "backend", "JobPilot.API");
        var actual = Path.Combine(root, "App_Data", "jobpilot.db");
        Assert.Throws<InvalidOperationException>(() => DisposableDatabase.Check(actual, actual, root));
        Assert.Throws<InvalidOperationException>(() => DisposableDatabase.Check(actual, Path.Combine(Path.GetTempPath(), "unused.db"), root));
    }

    [Fact]
    public async Task TradingNamesRequireMatchingPlaceAndConsistentListings()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new JobPilotDbContext(new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseSqlite(connection, o => o.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261215182245_AddCommuteIntelligence");
        var jobs = Enumerable.Range(0, 6).Select(i => new JobPilot.Domain.Jobs.Job
        {
            Id = Guid.NewGuid(), Title = "Role", NormalizedTitle = "role", NormalizedCompanyName = "demo",
            CompanyName = i == 2 ? "Demo Sdn. Bhd. (Beta)" : "Demo Sdn. Bhd. (Alpha)",
            Location = i switch { 3 => "Elsewhere", 4 => null, _ => "Ijok" }
        }).ToArray();
        db.AddRange(jobs);
        var historical = new JobPilot.Domain.Jobs.JobSourceListing
        {
            Id = Guid.NewGuid(), JobId = jobs[5].Id, JobSourceId = (await db.JobSources.FirstAsync()).Id,
            OriginalTitle = "Role", OriginalCompanyName = "Other", OriginalLocation = "Ijok", OriginalUrl = "https://fixture.example/job",
            ContentHash = "test"
        };
        await db.SaveChangesAsync();
        await HistoricalListing.Insert(db, historical);
        await db.Database.MigrateAsync();
        var initial = await db.JobCompanies.AsNoTracking().ToDictionaryAsync(x => x.JobId, x => x.CompanyId);
        Assert.Equal(5, initial.Values.Distinct().Count());
        Assert.Equal(initial[jobs[0].Id], initial[jobs[1].Id]);
        foreach (var job in jobs) await CompanyIdentity.Associate(db, job, default);
        foreach (var link in await db.JobCompanies.AsNoTracking().ToListAsync())
            Assert.Equal(initial[link.JobId], link.CompanyId);
    }

    internal sealed class Transport : HttpMessageHandler
    {
        internal const string Name = "Fixture Bhd";
        internal const string Url = "https://fixture.example/company";
        internal const string Sentence = "Fixture Bhd builds test instruments";
        public Func<string> Mode = () => "ok";
        public int Calls;
        public void Register(IServiceCollection services)
        {
            services.AddSingleton(new ResearchOptions { Enabled = true });
            services.PostConfigure<DeepSeekOptions>(o => o.ApiKey = "test-only-fixture");
            services.AddSingleton(new Permission(Name, Url, "Official", "Synthetic", "Approved", true, true, true, true, true));
            services.AddSingleton(new Permission(Name, "https://blocked.example/", "News", "Synthetic", "Restricted", true, true, true, true, true));
            services.AddHttpClient("company").ConfigurePrimaryHttpMessageHandler(() => this);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            var mode = Mode();
            if (mode == "wait") await Task.Delay(Timeout.Infinite, ct);
            if (mode == "slow") await Task.Delay(1600, ct);
            static HttpResponseMessage Ok(object value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
            var payload = await request.Content!.ReadAsStringAsync(ct);
            Assert.DoesNotContain("blocked.example", payload);
            if (request.RequestUri!.AbsolutePath == "/v1/tools/search")
            {
                var results = new[] { new { url = "https://blocked.example/", title = "Excluded" }, new { url = Url, title = "Overview" } };
                return Ok(new { results = mode == "limited" ? results[..1] : results });
            }
            if (request.RequestUri.AbsolutePath == "/v1/tools/fetch")
            {
                Assert.Contains(Url, payload);
                return Ok(new { content = "Fixture Bhd  builds test instruments. More context" });
            }
            Assert.Equal("/chat/completions", request.RequestUri.AbsolutePath);
            var report = new Report(1, Name, [new("Technology", "VerifiedFact", Sentence, mode == "invalid" ? "E9" : "E1", Sentence)], []);
            return Ok(new { choices = new[] { new { finish_reason = "stop", message = new { role = "assistant",
                content = JsonSerializer.Serialize(report, Research.Json) } } }, usage = new { prompt_tokens = 500, completion_tokens = 100 } });
        }
    }

    [Fact]
    public async Task RealOrchestrationAndTransportBoundary()
    {
        using var transport = new Transport();
        var fixture = new ExplorerFixture { ConfigureTestServices = transport.Register };
        await fixture.InitializeAsync();
        try
        {
            using var scope = fixture.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            var job = await db.Jobs.SingleAsync(x => x.Id == ExplorerFixture.Id(1));
            job.CompanyName = Transport.Name;
            await db.SaveChangesAsync();
            await CompanyIdentity.Associate(db, job, default);
            var root = "/api/v1/companies/" + (await db.JobCompanies.SingleAsync()).CompanyId;
            var runs = root + "/research/runs";
            var user = fixture.User;
            var token = await user.GetFromJsonAsync<JsonElement>("/api/v1/security/csrf-token");
            user.DefaultRequestHeaders.Add("X-XSRF-TOKEN", token.GetProperty("requestToken").GetString());
            using var other = await fixture.Login("Admin");
            Assert.True((await user.GetFromJsonAsync<CompanyView>(root))!.Enabled);
            Assert.Equal(0, transport.Calls);
            async Task<CompanyView> Run(string mode)
            {
                transport.Mode = () => mode;
                var response = await user.PostAsync(runs, null);
                Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
                var run = await response.Content.ReadFromJsonAsync<RunView>();
                if (mode == "wait")
                    Assert.Equal(HttpStatusCode.OK, (await user.PostAsync($"{runs}/{run!.Id}/cancel", null)).StatusCode);
                for (int i = 0; i < 100; i++)
                {
                    var view = await other.GetFromJsonAsync<CompanyView>(root);
                    if (view!.LatestRun!.Id == run!.Id && view.LatestRun.State != "Running") return view;
                    await Task.Delay(25);
                }
                throw new TimeoutException();
            }
            var first = await Run("ok");
            Assert.True(first.Report != null, first.LatestRun?.Failure);
            Assert.Equal("ReportedClaim", first.Report!.Claims.Single().Kind);
            Assert.Equal(Transport.Url, Assert.Single(first.Sources).Url);
            Assert.Equal(HttpStatusCode.OK, (await user.PostAsync(runs, null)).StatusCode);
            Assert.Equal(3, transport.Calls);
            fixture.Now = fixture.Now.AddDays(8);
            var cancelled = await Run("wait");
            Assert.Equal("Cancelled", cancelled.LatestRun!.State);
            Assert.Equal(first.PublishedAt, cancelled.PublishedAt);
            fixture.Now = fixture.Now.AddMinutes(1);
            var bad = await Run("invalid");
            Assert.Equal("InvalidResponse", bad.LatestRun!.Failure);
            Assert.Equal(first.PublishedAt, bad.PublishedAt);
            fixture.Now = fixture.Now.AddDays(4);
            var limited = await Run("limited");
            Assert.Equal("LimitedInformation", limited.Status);
            Assert.Empty(limited.Sources);
            Assert.Equal(0, limited.LatestRun!.Fetches);
        }
        finally { await fixture.DisposeAsync(); }
    }
}
