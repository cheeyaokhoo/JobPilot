using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using JobPilot.Application.Discovery;
using JobPilot.Application.Explorer;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobPilot.Tests;

public sealed class ExplorerFixture : TimeProvider, IAsyncLifetime
{
    public static readonly DateTimeOffset Start = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
    public DateTimeOffset Now = Start;
    public override DateTimeOffset GetUtcNow() => Now;
    private readonly SqliteConnection keeper = new($"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False");
    public WebApplicationFactory<Program> Factory = null!;
    public HttpClient User = null!;
    public static Guid Id(int n) => Guid.Parse($"11111111-1111-1111-1111-{n:D12}");
    public int Outbound;
    public readonly List<string> Reads = [];
    public Action<IServiceCollection>? ConfigureTestServices { get; init; }

    private sealed class ReadCounter(ExplorerFixture owner) : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>>
            ReaderExecutingAsync(System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData data,
                Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
                CancellationToken token = default)
        {
            if (command.CommandText.StartsWith("SELECT", StringComparison.Ordinal))
                lock (owner.Reads) owner.Reads.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class Block(ExplorerFixture owner) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref owner.Outbound);
            throw new InvalidOperationException("Unexpected outbound request");
        }
    }

    public async Task InitializeAsync()
    {
        await keeper.OpenAsync();
        var cs = await IntegrationDatabase.Create(keeper.ConnectionString);
        var options = IntegrationDatabase.Options(cs);
        await using (var setup = new JobPilotDbContext(options)) await setup.Database.MigrateAsync();
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("Database:Provider", IntegrationDatabase.Provider);
            b.UseSetting("ConnectionStrings:Default", cs);
            b.UseSetting("Discovery:Scheduler:Enabled", "false");
            b.ConfigureServices(s =>
            {
                s.AddSingleton<TimeProvider>(this);
                s.ConfigureDbContext<JobPilotDbContext>(o => o.AddInterceptors(new ReadCounter(this)));
                s.ConfigureHttpClientDefaults(c => c.ConfigurePrimaryHttpMessageHandler(() => new Block(this)));
                ConfigureTestServices?.Invoke(s);
            });
        });
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        if (IntegrationDatabase.Postgres) await IntegrationDatabase.Verify(db, cs);
        else Assert.Contains("Mode=Memory", db.Database.GetConnectionString());
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var role in new[] { RoleNames.Admin, RoleNames.User })
        {
            var email = role + "@example.test";
            var account = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await manager.CreateAsync(account, "Test!Password234")).Succeeded);
            Assert.True((await manager.AddToRoleAsync(account, role)).Succeeded);
            if (role == RoleNames.User)
                db.SearchProfiles.Add(new() { Id = Guid.NewGuid(), UserId = account.Id, MinimumSalary = 900000 });
        }
        var sources = await db.JobSources.ToDictionaryAsync(s => s.Code);
        for (int n = 1; n <= 620; n++)
        {
            var title = n switch { 1 => "C# C++ ASP.NET Node.js", 2 => "Lead", _ => "Engineer" };
            db.Jobs.Add(new Job
            {
                Id = Id(n), Title = title, NormalizedTitle = title.ToLowerInvariant(),
                CompanyName = n == 1 ? "Delta" : "Echo", NormalizedCompanyName = n == 1 ? "delta" : "echo",
                Location = "Petaling Jaya", NormalizedLocation = "petaling jaya",
                EmploymentType = JobEmploymentType.FullTime, WorkArrangement = JobWorkArrangement.Hybrid,
                Description = n == 2 ? "C# <script>alert(1)</script> Python" : null,
                FirstDiscoveredAt = n == 2 ? Start : Start.AddDays(-4),
                SalaryMin = n == 9 ? 8000 : null, Status = JobStatus.Closed
            });
            void Listing(string source, string? pay, bool stale = false)
            {
                db.JobSourceListings.Add(new JobSourceListing
                {
                    Id = Guid.NewGuid(), JobId = Id(n), JobSourceId = sources[source].Id,
                    OriginalTitle = title, OriginalCompanyName = "Echo", ContentHash = "hash",
                    OriginalUrl = n switch
                    {
                        2 => "https://malaysia.indeed.com/viewjob?jk=abcdef1234567890",
                        10 => "https://www.google.com/jobs/1",
                        11 => "https://unknown.example/jobs/1",
                        _ => $"https://my.hiredly.com/jobs/{n}"
                    },
                    SourcePublishedAt = n == 1 ? Start.AddDays(-1) : null,
                    LastSeenAt = Start, DiscoveryChannel = n == 2 ? "serpapi_google_jobs" : null,
                    LastVerifiedAt = n is 2 or 3 ? null : stale || n == 4 || n > 20 && n % 2 == 0
                        ? Start.AddDays(-7) : n == 1 ? Start : Start.AddDays(-1),
                    SourceExpiresAt = n == 5 ? Start : null,
                    SourceStatus = n == 6 ? JobSourceStatus.Closed : JobSourceStatus.Active,
                    SalaryEvidenceJson = pay == null ? null : JsonSerializer.Serialize(new ListingSalaryEvidence(1,
                        new SalaryObservation("direct", source, pay, null), null))
                });
            }
            Listing("hiredly", n switch
            {
                1 => "RM 3000 - RM 5000 monthly", 2 => "RM 25 per hour", 7 => "RM 15",
                8 => "RM 15–USD 20", 12 => "from MYR 6000 monthly", 13 => "up to RM 4500 monthly",
                14 => "USD 4000 monthly", 15 => "MYR 60000 annually",
                > 20 => "RM 4000 monthly", _ => null
            });
            if (n is 1 or 11) Listing("ricebowl", null, true);
        }
        await db.SaveChangesAsync();
        User = await Login(RoleNames.User);
    }

    public async Task<HttpClient> Login(string role)
    {
        var client = Factory.CreateClient();
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/security/csrf-token");
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", csrf.GetProperty("requestToken").GetString());
        (await client.PostAsJsonAsync("/api/v1/auth/login", new { email = role + "@example.test", password = "Test!Password234" })).EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
        return client;
    }

    public async Task DisposeAsync()
    {
        User?.Dispose();
        await Factory.DisposeAsync();
        await keeper.DisposeAsync();
    }
}

public sealed class ExplorerTests(ExplorerFixture f) : IClassFixture<ExplorerFixture>
{
    private const string Path = "/api/v1/jobs";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private async Task<T> Get<T>(string url)
    {
        var response = await f.User.GetAsync(url);
        if (!response.IsSuccessStatusCode) Assert.Fail(await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }
    private Task<JobPage> List(string query = "") => Get<JobPage>(Path + "?" + query);
    private Task<JobDetail> Detail(int n) => Get<JobDetail>(Path + "/" + ExplorerFixture.Id(n));

    [Fact]
    public async Task Cookie_and_contract()
    {
        using var anonymous = f.Factory.CreateClient();
        using var admin = await f.Login(RoleNames.Admin);
        var paths = (await Get<JsonElement>("/openapi/v1.json")).GetProperty("paths");
        foreach (var suffix in new[] { "", "/filter-options", "/{id}" })
        {
            var url = Path + suffix.Replace("{id}", ExplorerFixture.Id(1).ToString());
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(url)).StatusCode);
            Assert.Equal(await admin.GetStringAsync(url), await f.User.GetStringAsync(url));
            Assert.True(paths.GetProperty(Path + suffix).TryGetProperty("get", out _));
        }
        var parameters = paths.GetProperty(Path).GetProperty("get").GetProperty("parameters");
        Assert.Equal(20, parameters.GetArrayLength());
        Assert.Contains(parameters.EnumerateArray(), p => p.GetProperty("name").GetString() == "includeIgnored");
        var options = await Get<ExplorerOptions>(Path + "/filter-options");
        Assert.Contains(options.Sources, x => x.Code == "hiredly");
        Assert.DoesNotContain(options.Sources, x => x.Code == "google_jobs");
        Assert.Equal(6, options.Sorts.Length);
    }

    [Theory]
    [InlineData("q=c%23", 2)]
    [InlineData("q=C%2B%2B", 1)]
    [InlineData("q=.net", 1)]
    [InlineData("q=asp.net", 1)]
    [InlineData("q=Node.js", 1)]
    [InlineData("q=DELTA", 1)]
    [InlineData("q=python", 1)]
    [InlineData("q=%25", 0)]
    [InlineData("q=%27%20OR%201=1", 0)]
    [InlineData("company=del&location=JAYA&source=hiredly,ricebowl&employmentType=Contract,FullTime&workArrangement=Hybrid", 1)]
    [InlineData("workArrangement=Remote", 0)]
    [InlineData("employmentType=Unknown", 0)]
    [InlineData("source=ricebowl", 2)]
    [InlineData("publishedFrom=2026-12-14&publishedTo=2026-12-14", 1)]
    [InlineData("publishedFrom=2026-12-15", 0)]
    [InlineData("availability=Unknown,Expired,Closed", 3)]
    [InlineData("availability=Stale", 301)]
    [InlineData("hasApplicationUrl=false", 2)]
    [InlineData("minSalary=5000&maxSalary=5000", 1)]
    [InlineData("minSalary=6001", 0)]
    [InlineData("maxSalary=4499&salaryQuality=Reliable", 301)]
    [InlineData("minSalary=4000&salaryCurrency=USD", 1)]
    [InlineData("minSalary=25&salaryPeriod=Hourly", 1)]
    [InlineData("minSalary=7000&includeUndisclosedSalary=true", 7)]
    [InlineData("salaryQuality=Unknown", 1)]
    public async Task Filters(string filter, int count) => Assert.Equal(count, (await List(filter)).Pagination.TotalItems);

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=101")]
    [InlineData("sort=random")]
    [InlineData("availability=1")]
    [InlineData("salaryCurrency=EUR")]
    [InlineData("minSalary=-1")]
    [InlineData("minSalary=2&maxSalary=1")]
    [InlineData("publishedTo=2026-02-30")]
    [InlineData("publishedFrom=2026-01-01&publishedTo=2025-01-01")]
    [InlineData("q=x&q=y")]
    [InlineData("source=google_jobs")]
    public async Task Validation(string filter) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await f.User.GetAsync(Path + "?" + filter)).StatusCode);

    [Fact]
    public async Task Non_comparable_pay_follows_reliable_monthly_in_both_directions()
    {
        foreach (var sort in new[] { "salaryLowToHigh", "salaryHighToLow" })
        {
            var result = await List($"sort={sort}&page=4&pageSize=100");
            Assert.Equal(13, result.Items.Skip(3).Count());
            Assert.All(result.Items.Skip(3), j => Assert.False(j.Salary is
                { Quality: SalaryQuality.Reliable, Period: JobSalaryPeriod.Monthly, Currency: "MYR" }));
        }
    }

    [Fact]
    public async Task Default_page_bounds_reads_and_defers_evidence()
    {
        f.Reads.Clear();
        await List();
        Assert.Equal(9, f.Reads.Count);
        Assert.DoesNotContain(f.Reads, sql => sql.Contains("\"Description\""));
        Assert.Single(f.Reads, sql => sql.Contains("SalaryEvidenceJson"));
        Assert.Single(f.Reads, sql => sql.Contains("ApplicationUrlsJson"));
    }

    [Fact]
    public async Task Paging()
    {
        Assert.Equal(new Pagination(1, 20, 316, 16, true, false), (await List()).Pagination);
        var ids = new List<Guid>();
        for (int page = 1; page <= 4; page++)
        {
            var result = await List($"minSalary=4000&pageSize=100&page={page}");
            Assert.Equal(303, result.Pagination.TotalItems);
            ids.AddRange(result.Items.Select(x => x.Id));
        }
        Assert.Equal(303, ids.Distinct().Count());
        Assert.Equal(ids.OrderBy(x => x), ids);
        Assert.Empty((await List("page=2147483647")).Items);
    }

    [Theory]
    [InlineData("latest", 2)]
    [InlineData("recentlyDiscovered", 2)]
    [InlineData("recentlyVerified", 1)]
    [InlineData("relevance&q=c%23", 1)]
    [InlineData("salaryHighToLow", 12)]
    [InlineData("salaryLowToHigh", 1)]
    public async Task Order(string sort, int n) => Assert.Equal(ExplorerFixture.Id(n), (await List("sort=" + sort)).Items[0].Id);

    [Theory]
    [InlineData(3, Availability.Unknown)]
    [InlineData(4, Availability.Stale)]
    [InlineData(5, Availability.Expired)]
    [InlineData(6, Availability.Closed)]
    [InlineData(10, Availability.Active)]
    [InlineData(11, Availability.Active)]
    public async Task Unavailable(int n, Availability state)
    {
        var result = await Detail(n);
        Assert.Equal(state, result.Job.Availability);
        Assert.Null(result.Application);
    }

    [Fact]
    public async Task Details_and_read_only_behavior()
    {
        using var scope = f.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        async Task<string> Snapshot() => JsonSerializer.Serialize(new
        {
            Jobs = await db.Jobs.AsNoTracking().ToArrayAsync(), Rows = await db.JobSourceListings.AsNoTracking().ToArrayAsync(),
            Runs = await db.DiscoveryRuns.AsNoTracking().ToArrayAsync(), Profiles = await db.SearchProfiles.AsNoTracking().ToArrayAsync()
        });
        var before = await Snapshot();
        var active = await Detail(1);
        Assert.True(active.Application!.Verified);
        Assert.Equal(2, active.Job.Sources.Length);
        var lead = await Detail(2);
        Assert.False(lead.Application!.Verified);
        Assert.Contains("?jk=", lead.Application.Url);
        Assert.DoesNotContain("<script", lead.Description!);
        Assert.Null(lead.Job.PublishedAt);
        Assert.Equal(JobSalaryPeriod.Hourly, lead.Job.Salary.Period);
        Assert.Equal(SalaryQuality.Suspicious, (await Detail(7)).Job.Salary.Quality);
        Assert.Equal(SalaryQuality.Conflicting, (await Detail(8)).Job.Salary.Quality);
        Assert.Equal(SalaryQuality.Unknown, (await Detail(9)).Job.Salary.Quality);
        Assert.Null((await Detail(12)).Job.Salary.Maximum);
        Assert.Null((await Detail(13)).Job.Salary.Minimum);
        try
        {
            f.Now = ExplorerFixture.Start.AddDays(3);
            Assert.Null((await Detail(2)).Application);
            f.Now = ExplorerFixture.Start.AddDays(7);
            Assert.Empty((await List()).Items);
        }
        finally { f.Now = ExplorerFixture.Start; }
        Assert.Equal(before, await Snapshot());
        Assert.Equal(0, f.Outbound);
        Assert.Equal(HttpStatusCode.NotFound, (await f.User.GetAsync(Path + "/" + Guid.Empty)).StatusCode);
        foreach (var suffix in new[] { "/bad", "?q=" + new string('x', 201), "?source=" + string.Join(",", Enumerable.Repeat("other", 21)) })
            Assert.Equal(HttpStatusCode.BadRequest, (await f.User.GetAsync(Path + suffix)).StatusCode);
    }
}
