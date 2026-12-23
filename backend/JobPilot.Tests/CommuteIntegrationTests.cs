using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using JobPilot.Application.Commute;
using JobPilot.Domain.Commute;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Commute;
using JobPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using static JobPilot.Tests.ExplorerFixture;

namespace JobPilot.Tests;

public sealed class CommuteIntegrationTests : IAsyncLifetime
{
    private const string Base = "/api/v1/commute", SettingsPath = Base + "/settings", Runs = Base + "/runs";
    [Theory]
    [InlineData("1/2", false, "Valid")]
    [InlineData("1/20", false, "Unconfirmed")]
    [InlineData("1/2", true, "Unconfirmed")]
    public async Task NumericRoad(string suffix, bool partial, string expected)
    {
        await Token(User);
        handler.Road = "Jalan Mock 1/2";
        handler.Partial = partial;
        (await User.PutAsJsonAsync(SettingsPath, new { address = $"55, Jln Mock {suffix}, Petaling Jaya" })).EnsureSuccessStatusCode();
        Assert.Equal(expected, (await Read(await User.PostAsync(SettingsPath + "/validate", null))).Validation);
        Assert.Single(handler.Paths);
    }

    [Theory]
    [InlineData(null, "AreaOnly")]
    [InlineData("55 Jln Private", "Available")]
    [InlineData("Headquarters", "AreaOnly")]
    public async Task StructuredWorkplace(string? street, string state)
    {
        await Set();
        using var scope = Scope();
        var db = Db(scope);
        var job = await db.Jobs.SingleAsync(j => j.Id == Id(1));
        job.Description = null;
        foreach (var listing in await db.JobSourceListings.Where(l => l.JobId == job.Id).ToArrayAsync())
            listing.WorkplaceEvidenceJson = JsonSerializer.Serialize(new JobPilot.Application.Discovery.WorkplaceEvidence(
                street, "Petaling Jaya", "Selangor", "00000", "MY"));
        await db.SaveChangesAsync();
        var item = Assert.Single((await Read(await StartJob())).Items);
        Assert.Equal(state, item.State);
        if (state == "Available") Assert.Equal("Exact", item.Precision);
        else Assert.Empty(handler.Paths);
    }

    [Theory]
    [InlineData("KL Sentral", "train_station", "direct", "Valid", 1)]
    [InlineData("MRT Taman Connaught", "subway_station", "ok", "Valid", 3)]
    [InlineData("Mock Mall", "shopping_mall", "ok", "Valid", 3)]
    [InlineData("Mock Mall", "shopping_mall", "wrongArea", "Unconfirmed", 3)]
    [InlineData("Mock Mall", "shopping_mall", "wrongName", "Unconfirmed", 3)]
    [InlineData("Mock Mall", "shopping_mall", "wrongId", "Unconfirmed", 2)]
    [InlineData("Mock Mall", "shopping_mall", "wrongDetailsId", "Unconfirmed", 3)]
    [InlineData("Mock Mall", "shopping_mall", "noGeocode", "Unconfirmed", 1)]
    [InlineData("Mock Mall", "shopping_mall", "wrongCountry", "Unconfirmed", 3)]
    [InlineData("Mock Mall", "shopping_mall", "city", "Unconfirmed", 3)]
    [InlineData("Mock Mall", "shopping_mall", "none", "Unconfirmed", 2)]
    [InlineData("Mock Mall", "shopping_mall", "many", "Unconfirmed", 2)]
    [InlineData("Mock Mall", "shopping_mall", "timeout", "Unavailable", 2)]
    [InlineData("Mock Mall", "shopping_mall", "quota", "Unavailable", 2)]
    [InlineData("Mock Mall", "shopping_mall", "budget", "BudgetExceeded", 1)]
    [InlineData("Mock Mall", "shopping_mall", "partial", "Unconfirmed", 1)]
    public async Task LandmarkResolution(string name, string type, string scenario, string outcome, int calls)
    {
        await Token(User);
        handler.Scenario = scenario;
        handler.Count = scenario == "noGeocode" ? 0 : 1;
        handler.Type = type;
        handler.Partial = scenario == "partial";
        handler.Name = scenario == "direct" ? name : "";
        handler.OverrideName = name;
        var address = $"{name}, Petaling Jaya, Malaysia";
        (await User.PutAsJsonAsync(SettingsPath, new { address, kind = "Landmark" })).EnsureSuccessStatusCode();
        if (scenario == "budget")
        {
            using var scope = Scope();
            var db = Db(scope);
            var settings = await db.UserCommuteSettings.SingleAsync();
            var now = fixture.Now.UtcDateTime;
            db.Add(new CommuteRun { UserId = settings.UserId, Version = settings.Version, Status = "Succeeded",
                RequestedAt = now, LastAttemptAt = now, CompletedAt = now,
                Attempts = JsonSerializer.Serialize(Enumerable.Repeat(new Debit(now, "Search", 1), 30)) });
            await db.SaveChangesAsync();
        }
        var result = await Read(await User.PostAsync(SettingsPath + "/validate", null));
        Assert.Equal(outcome, result.Validation);
        Assert.Equal(calls, handler.Paths.Count);
        Assert.DoesNotContain(logs.Entries, x => x.Contains(name) || x.Contains("fake-only") || x.Contains("/places/street"));
    }

    [Theory]
    [InlineData("Synthetic Station", "Petaling Jaya", "Matched", "Matched", "Valid")]
    [InlineData("Other Station", "Petaling Jaya", "Mismatched", "Matched", "Unconfirmed")]
    [InlineData("", "Petaling Jaya", "Missing", "Matched", "Unconfirmed")]
    [InlineData("Synthetic Station", "Taman Mock", "Matched", "Mismatched", "Unconfirmed")]
    [InlineData("Other Station", "Other City", "Mismatched", "Mismatched", "Unconfirmed")]
    public async Task LandmarkDiagnostics(string returned, string area, string nameMatch, string geoMatch, string expected)
    {
        await Token(User);
        handler.Name = returned;
        handler.Type = "train_station";
        handler.Precision = "GEOMETRIC_CENTER";
        var address = $"Synthetic Station, {area}, Malaysia";
        (await User.PutAsJsonAsync(SettingsPath, new { address, kind = "Landmark" })).EnsureSuccessStatusCode();
        var result = await Read(await User.PostAsync(SettingsPath + "/validate", null));
        Assert.Equal(expected, result.Validation);
        var line = Assert.Single(logs.Entries, s => s.Contains("OriginValidation RunId="));
        Assert.Contains($"RunId={result.Run.Id}", line);
        Assert.Contains($"LandmarkNameMatched={nameMatch}", line);
        Assert.Contains($"GeographicAreaMatched={geoMatch}", line);
        Assert.Contains(geoMatch == "Matched" ? "MatchedAreas=Locality" : "MatchedAreas=None", line);
        Assert.Contains("ProviderRequestSent=True", line);
        Assert.Contains("Precision=GEOMETRIC_CENTER", line);
        Assert.Contains("Selection=Single", line);
        if (area == "Taman Mock")
        {
            Assert.Contains("ExcludedAreas=Sublocality", line);
            Assert.Contains("NeighborhoodMatched=Unsupported", line);
        }
        if (returned.Length == 0)
        {
            Assert.Contains("LandmarkNameMissing", line);
            Assert.DoesNotContain("LandmarkNameMismatch", line);
        }
        foreach (var secret in new[] { "Synthetic Station", "Other Station", area, "fake-only", "street", "https://", "Jalan Private" })
            Assert.DoesNotContain(secret, line);
    }

    [Fact]
    public async Task RevalidationUsesFreshObservationAndRedactsProviderStrings()
    {
        await Set();
        handler.Precision = "PRIVATE_SENTINEL";
        var first = await Read(await User.PostAsync(SettingsPath + "/validate", null));
        handler.Precision = "ROOFTOP";
        var second = await Read(await User.PostAsync(SettingsPath + "/validate", null));
        Assert.NotEqual(first.Run.Id, second.Run.Id);
        Assert.Equal(2, handler.Paths.Count);
        var summaries = logs.Entries.Where(s => s.Contains("OriginValidation RunId=")).ToArray();
        Assert.Equal(2, summaries.Length);
        Assert.Contains("Precision=Unknown", summaries[0]);
        Assert.Contains("Outcome=Valid Rejection=None", summaries[1]);
        Assert.Contains("StreetNumberMatched=Matched RoadMatched=Matched", summaries[1]);
        Assert.Contains("LandmarkNameMatched=NotEvaluated", summaries[1]);
        Assert.DoesNotContain(logs.Entries, s => s.Contains("PRIVATE_SENTINEL") || s.Contains(Private) || s.Contains("fake-only"));
    }

    [Fact]
    public async Task DisabledValidationCorrelatesToBuildWithoutProviderAttempt()
    {
        disabled = true;
        await Set();
        var result = await Read(await User.PostAsync(SettingsPath + "/validate", null));
        Assert.Empty(handler.Paths);
        var startup = Assert.Single(logs.Entries, s => s.Contains("Startup BuildId="));
        var summary = Assert.Single(logs.Entries, s => s.Contains("OriginValidation RunId="));
        using var scope = Scope();
        var instance = scope.ServiceProvider.GetRequiredService<JobPilot.Infrastructure.RuntimeIdentity>().InstanceId;
        Assert.Contains($"InstanceId={instance}", startup);
        Assert.Contains($"InstanceId={instance}", summary);
        Assert.Matches(@"BuildId=[0-9a-f-]{36} BuildUtc=\d{4}-.*Z GitCommit=([0-9a-f]{40,64}|Unknown) ", startup);
        Assert.Contains($"RunId={result.Run.Id}", summary);
        Assert.Contains("Rejection=Disabled ProviderRequestSent=False", summary);
        Assert.DoesNotContain(Private, startup + summary);
        Assert.DoesNotContain("fake-only", startup + summary);
    }

    private const string Private = "55 Jalan Private, Petaling Jaya";
    private readonly ExplorerFixture fixture;
    private readonly Handler handler = new();
    private readonly Research research = new();
    private readonly Capture logs = new();
    private bool disabled;
    private HttpClient User => fixture.User;
    private IServiceScope Scope() => fixture.Factory.Services.CreateScope();
    private static JobPilotDbContext Db(IServiceScope s) => s.ServiceProvider.GetRequiredService<JobPilotDbContext>();

    private sealed class Capture : ILoggerProvider, ILogger
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Entries = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Dispose() { }
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception,
            Func<TState, Exception?, string> format) => Entries.Enqueue(format(state, exception) + exception?.Message);
    }

    private sealed class Research : IOfficeResearch
    {
        public bool Enabled { get; set; }
        public int Calls;
        public bool Miss;
        public Task<Office?> Find(ResearchQuery query, CancellationToken token)
        {
            var (company, region) = query;
            Assert.Equal("Echo", company);
            Assert.Equal("Petaling Jaya", region);
            Calls++;
            if (Miss) return Task.FromResult<Office?>(null);
            return Task.FromResult<Office?>(new(company, region, "Menara Echo, Petaling Jaya", "OfficialOffice",
                "https://echo.example.test/office", "Menara Echo, Petaling Jaya", ExplorerFixture.Start.UtcDateTime, true,
                VerifiedHost: "echo.example.test"));
        }
    }

    private sealed class Handler : HttpMessageHandler
    {
        public readonly List<string> Paths = [];
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Hold, Fail, PreviewEnabled = true, Timeout;
        public string? Shape = "??_pR?";
        public int PreviewCalls;
        public string? PreviewResponse;
        public string Precision = "ROOFTOP";
        public string? OverrideName;
        public string? Scenario;
        public string Type = "street_address", Name = "";
        public int Count = 1;
        public bool Partial;
        public string? Fault;
        public string Road = "Jalan Private";
        public int Elements;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            if (Fault == "ProviderDenied") return new(HttpStatusCode.Forbidden);
            if (Fault == "ProviderQuotaExceeded") return new(HttpStatusCode.TooManyRequests);
            if (Fault == "ProviderTimeout") throw new TaskCanceledException();
            if (Fault == "RouteNotFound" && path.EndsWith("computeRoutes"))
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { routes = Array.Empty<object>() }) };
            if (Fail) return new(HttpStatusCode.TooManyRequests) { Content = new StringContent(Private) };
            if (path.Contains("geocode"))
            {
                var origin = Uri.UnescapeDataString(request.RequestUri.Query).Contains(Private);
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new
                {
                    status = "OK", results = Enumerable.Repeat(new { partial_match = Partial, types = new[] { Type }, place_id = origin ? "origin" : "street",
                        address_components = new[] {
                            new { short_name = "Petaling Jaya", types = new[] { "locality" } },
                            new { short_name = Name, types = new[] { Type } },
                            new { short_name = "55", types = new[] { "street_number" } },
                            new { short_name = "00000", types = new[] { "postal_code" } },
                            new { short_name = "Taman Mock", types = new[] { "sublocality_level_1" } },
                            new { short_name = "Mock Park", types = new[] { "neighborhood" } },
                            new { short_name = "Selangor", types = new[] { "administrative_area_level_1" } },
                            new { short_name = Road, types = new[] { "route" } },
                            new { short_name = "MY", types = new[] { "country" } } },
                        geometry = new { location_type = Precision } }, Count)
                }) };
            }
            Assert.True(request.Headers.Contains("X-Goog-FieldMask"));
            var text = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
            Assert.DoesNotContain(Private, text);
            if (Scenario != null)
            {
                if (Scenario == "timeout") throw new TaskCanceledException();
                if (Scenario == "quota") return new(HttpStatusCode.TooManyRequests);
                if (path.Contains("searchText"))
                    return new(HttpStatusCode.OK) { Content = JsonContent.Create(new {
                        places = Enumerable.Repeat(new { id = Scenario == "wrongId" ? "other" : "street" },
                            Scenario switch { "none" => 0, "many" => 2, _ => 1 }) }) };
                Assert.EndsWith("/places/street", path);
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new {
                    id = Scenario == "wrongDetailsId" ? "other" : "street", types = new[] { Scenario == "city" ? "locality" : Type },
                    displayName = new { text = Scenario == "wrongName" ? "Different" : OverrideName },
                    addressComponents = new[] {
                        new { shortText = Scenario == "wrongCountry" ? "SG" : "MY", types = new[] { "country" } },
                        new { shortText = Scenario == "wrongArea" ? "Ipoh" : "Petaling Jaya", types = new[] { "locality" } }
                    } }) };
            }
            if (path.Contains("searchText"))
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { places = new[] { new { id = text.Contains("Other") ? "other" : text.Contains("Echo") ? "echo" : "office" } } }) };
            if (path.Contains("places/"))
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { types = new[] { "premise" },
                    displayName = new { text = OverrideName ?? (path.EndsWith("other") ? "Menara Other" : path.EndsWith("echo") ? "Menara Echo" : "Menara Example") },
                    addressComponents = new object[] { new { shortText = "MY", types = new[] { "country" } },
                        new { shortText = "Petaling Jaya", longText = "Petaling Jaya", types = new[] { "locality" } } } }) };
            Assert.Contains("TRAFFIC_AWARE", text);
            Assert.Contains("DRIVE", text);
            Assert.Contains("origin", text);
            var mask = request.Headers.GetValues("X-Goog-FieldMask").Single();
            if (mask.Contains("encodedPolyline"))
            {
                Assert.Equal("routes.duration,routes.distanceMeters,routes.polyline.encodedPolyline,fallbackInfo", mask);
                Assert.EndsWith("computeRoutes", path);
                Assert.Contains("OVERVIEW", text);
                Assert.Contains("ENCODED_POLYLINE", text);
                Assert.Contains("departureTime", text);
                PreviewCalls++;
                Started.TrySetResult();
                if (Hold) await Release.Task.WaitAsync(ct);
                if (Timeout) throw new TaskCanceledException();
                if (PreviewResponse != null) return new(HttpStatusCode.OK) { Content = new StringContent(PreviewResponse) };
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { routes = new[] { new {
                    duration = "1300s", distanceMeters = 11120, polyline = new { encodedPolyline = Shape } } } }) };
            }
            Assert.DoesNotContain("polyline", text);
            Started.TrySetResult();
            if (Hold) await Release.Task.WaitAsync(ct);
            if (path.EndsWith("Matrix"))
            {
                Assert.Equal("https://routes.googleapis.com/distanceMatrix/v2:computeRouteMatrix", request.RequestUri.AbsoluteUri);
                Elements = JsonDocument.Parse(text).RootElement.GetProperty("destinations").GetArrayLength();
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new[] { new { originIndex = 0, destinationIndex = 0,
                    condition = "ROUTE_EXISTS", status = new { code = 0 }, duration = "302s", distanceMeters = 4321 } }) };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { routes = new[] { new { duration = "302s", distanceMeters = 4321 } } }) };
        }
    }

    private sealed class SaveFault : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool Enabled;
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && eventData.Context!.ChangeTracker.Entries<CommuteRun>().Any(e => e.Entity.Status == "Running"))
            {
                Enabled = false;
                throw new DbUpdateException("synthetic");
            }
            return ValueTask.FromResult(result);
        }
    }

    private readonly SaveFault saveFault = new();

    [Theory]
    [InlineData("ProviderDenied")]
    [InlineData("ProviderQuotaExceeded")]
    [InlineData("ProviderTimeout")]
    [InlineData("RouteNotFound")]
    [InlineData("PersistenceFailure")]
    public async Task SafeDiagnostics(string category)
    {
        await Set();
        var events = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var listener = new System.Diagnostics.Metrics.MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == "jobpilot.commute.failures") l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            if (tags.Length == 1 && tags[0].Key == "category") events.Enqueue((string)tags[0].Value!);
        });
        listener.Start();
        handler.Fault = category;
        saveFault.Enabled = category == "PersistenceFailure";
        var response = await StartJob();
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(category, body);
        Assert.DoesNotContain(Private, body);
        Assert.Contains(category, events);
        Assert.DoesNotContain(logs.Entries, s => s.Contains(Private) || s.Contains("fake-only"));
    }

    public CommuteIntegrationTests()
    {
        fixture = new ExplorerFixture { ConfigureTestServices = s =>
        {
            s.ConfigureDbContext<JobPilotDbContext>(o => o.AddInterceptors(saveFault));
            s.AddSingleton<ILoggerProvider>(logs);
            s.PostConfigure<MapsOptions>(o => { o.Enabled = !disabled; o.PreviewEnabled = handler.PreviewEnabled; o.ApiKey = "fake-only"; });
            s.AddHttpClient("commute-google").ConfigurePrimaryHttpMessageHandler(() => handler);
            s.AddSingleton<IOfficeResearch>(research);
        }};
    }

    private static async Task Token(HttpClient client)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/security/csrf-token");
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", csrf.GetProperty("requestToken").GetString());
    }

    public async Task InitializeAsync()
    {
        await fixture.InitializeAsync();
        using var s = Scope();
        var db = Db(s);
        var job = await db.Jobs.SingleAsync(x => x.Id == Id(1));
        job.Description = "Workplace: Menara Example, Petaling Jaya";
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        handler.Release.TrySetResult();
        await fixture.DisposeAsync();
    }

    private async Task Set()
    {
        await Token(User);
        var response = await User.PutAsJsonAsync(SettingsPath, new { address = Private });
        response.EnsureSuccessStatusCode();
        Assert.Equal("08:00", (await response.Content.ReadFromJsonAsync<Settings>())!.DepartureTime);
    }

    private Task<HttpResponseMessage> StartJob(int n = 1) => User.PostAsJsonAsync(Runs, new { mode = "Single", jobId = Id(n) });
    private static async Task<Completion> Read(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        return (await response.Content.ReadFromJsonAsync<Completion>())!;
    }

    [Fact]
    public async Task DigestCommutesUseOwnedRankedMembershipAndExistingDebits()
    {
        await Set();
        using var scope = Scope();
        var db = Db(scope);
        var digest = new JobPilot.Domain.Digests.DailyDigest
        {
            UserId = (await db.SearchProfiles.SingleAsync()).UserId, MatchingMode = "RuleOnly",
            Items = Enumerable.Range(1, 20).Select(n => new JobPilot.Domain.Digests.DailyDigestItem
            { Rank = n, JobId = Id(n), SnapshotJson = "{}" }).ToList()
        };
        db.Add(digest);
        await db.SaveChangesAsync();
        var batch = new { mode = "Digest", digestId = digest.Id };
        using var admin = await fixture.Login("Admin");
        await Token(admin);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(Runs, batch)).StatusCode);
        Task<HttpResponseMessage> Single(int n) => User.PostAsJsonAsync(Runs, new { mode = "Digest", digestId = digest.Id, jobId = Id(n) });
        Assert.Equal(HttpStatusCode.Conflict, (await Single(21)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Single(6)).StatusCode);
        Assert.Empty(handler.Paths);
        Assert.NotNull(Assert.Single((await Read(await Single(1))).Items).Estimate);
        var items = (await Read(await User.PostAsJsonAsync(Runs, batch))).Items;
        Assert.InRange(items.Length, 1, 20);
        Assert.DoesNotContain(items, item => item.JobId == Id(6));
        Assert.Equal(2, await db.CommuteRuns.CountAsync());
        Assert.DoesNotContain("meters", (await db.DailyDigestItems.FirstAsync()).SnapshotJson);
    }

    [Fact]
    public async Task DisabledDoesNotSpend()
    {
        disabled = true;
        await Set();
        var item = Assert.Single((await Read(await StartJob())).Items);
        Assert.Equal("Unavailable", item.State);
        Assert.Empty(handler.Paths);
        using var scope = Scope();
        Assert.Equal("[]", (await Db(scope).CommuteRuns.SingleAsync()).Attempts);
    }

    [Fact]
    public async Task ResearchMissHasThreeDayCooldown()
    {
        await Set();
        research.Enabled = research.Miss = true;
        Assert.Equal("Unconfirmed", Assert.Single((await Read(await StartJob(7))).Items).State);
        Assert.Equal("Unconfirmed", Assert.Single((await Read(await StartJob(7))).Items).State);
        Assert.Equal(1, research.Calls);
        using var scope = Scope();
        var entry = await Db(scope).CompanyLocationResearch.SingleAsync();
        Assert.Null(entry.Evidence);
        Assert.Equal(fixture.Now.AddDays(3).UtcDateTime, entry.ExpiresAt);
        Assert.Empty(handler.Paths);
    }

    [Fact]
    public async Task RateLimitIsSanitizedAndChargedOnce()
    {
        await Set();
        handler.Fail = true;
        var response = await User.PostAsync(SettingsPath + "/validate", null);
        Assert.DoesNotContain(Private, await response.Content.ReadAsStringAsync());
        Assert.Equal("Unavailable", (await Read(response)).Validation);
        Assert.Single(handler.Paths);
        Assert.NotEmpty(logs.Entries);
        Assert.DoesNotContain(logs.Entries, line => line.Contains(Private) || line.Contains("fake-only") ||
            line.Contains(Uri.EscapeDataString(Private)));
        using var scope = Scope();
        Assert.Single(JsonSerializer.Deserialize<Debit[]>((await Db(scope).CommuteRuns.SingleAsync()).Attempts)!);
    }

    [Fact]
    public async Task ResearchIsIndependentAndReusable()
    {
        await Set();
        Assert.Equal("AreaOnly", Assert.Single((await Read(await StartJob(7))).Items).State);
        research.Enabled = true;
        Assert.Equal("Probable", Assert.Single((await Read(await StartJob(7))).Items).Precision);
        (await User.PutAsJsonAsync(SettingsPath, new { address = Private, departureTime = "07:15" })).EnsureSuccessStatusCode();
        Assert.Equal("Probable", Assert.Single((await Read(await StartJob(7))).Items).Precision);
        Assert.Equal(1, research.Calls);
        using var s = Scope();
        var db = Db(s);
        Assert.DoesNotContain(Private, (await db.CompanyLocationResearch.SingleAsync()).Evidence!);
        await db.Jobs.Where(x => x.Id == Id(7)).ExecuteUpdateAsync(set => set.SetProperty(x => x.WorkArrangement, JobWorkArrangement.Remote));
        var count = handler.Paths.Count;
        Assert.Equal("Remote", Assert.Single((await Read(await StartJob(7))).Items).State);
        Assert.Equal(count, handler.Paths.Count);
    }

    [Fact]
    public async Task ConcurrentReservationsAndRestart()
    {
        await Set();
        using var scope = Scope();
        var db = Db(scope);
        var settings = await db.UserCommuteSettings.SingleAsync();
        var run = new CommuteRun { UserId = settings.UserId, Version = settings.Version, Status = "Running", RequestedAt = fixture.Now.UtcDateTime };
        db.Add(run);
        await db.SaveChangesAsync();
        var budget = scope.ServiceProvider.GetRequiredService<CommuteBudget>();
        async Task<bool> Reserve()
        {
            try { await budget.Reserve(run.Id, "Matrix", 11, default); return true; }
            catch (LimitReached) { return false; }
        }
        var outcomes = await Task.WhenAll(Task.Run(Reserve), Task.Run(Reserve));
        Assert.Single(outcomes, x => x);
        Assert.Equal(1, await CommuteWorker.Recover(db, fixture.Now.UtcDateTime, default));
        db.ChangeTracker.Clear();
        Assert.Equal("Interrupted", (await db.CommuteRuns.SingleAsync()).Status);
        var next = new CommuteRun { UserId = settings.UserId, Version = settings.Version, Status = "Running", RequestedAt = fixture.Now.UtcDateTime };
        db.Add(next);
        await db.SaveChangesAsync();
        var restarted = new CommuteBudget(scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(), fixture);
        await Assert.ThrowsAsync<LimitReached>(() => restarted.Reserve(next.Id, "Matrix", 10, default));
        await restarted.Reserve(next.Id, "Matrix", 9, default);
    }

    [Fact]
    public async Task BatchPreservesBestMatchAndDeduplicatesDestinations()
    {
        await Set();
        using var scope = Scope();
        var db = Db(scope);
        var p = await db.SearchProfiles.SingleAsync();
        p.MinimumSalary = null;
        p.Keywords.Add(new() { Keyword = "Engineer" });
        p.WorkArrangements.Add(new() { Type = JobPilot.Domain.SearchProfiles.WorkArrangement.Hybrid });
        p.EmploymentTypes.Add(new() { Type = JobPilot.Domain.SearchProfiles.EmploymentType.FullTime });
        p.Locations.Add(new() { CountryCode = "MY", City = "Petaling Jaya" });
        await db.SaveChangesAsync();
        await db.Jobs.ExecuteUpdateAsync(set => set.SetProperty(x => x.Description, "Workplace: Menara Example, Petaling Jaya"));
        await db.Jobs.Where(x => x.Id == Id(7)).ExecuteUpdateAsync(set => set.SetProperty(x => x.Description, "Workplace: Menara Other, Petaling Jaya"));
        (await User.PostAsync("/api/v1/matching/runs", null)).EnsureSuccessStatusCode();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        while (await db.MatchingRuns.AnyAsync(x => x.CompletedAt == null, timeout.Token)) await Task.Delay(30, timeout.Token);
        async Task<(Guid Id, double Score)[]> Results(string query)
        {
            var page = await User.GetFromJsonAsync<JsonElement>("/api/v1/recommendations" + query);
            return page.GetProperty("items").EnumerateArray().Select(x => (x.GetProperty("job").GetProperty("id").GetGuid(),
                x.GetProperty("matchScore").GetDouble())).ToArray();
        }
        var before = await Results("");
        Assert.Equal(20, before.Length);
        var batch = await Read(await User.PostAsJsonAsync(Runs, new { mode = "Recommendations" }));
        Assert.Equal(before.Select(x => x.Id), batch.Items.Select(x => x.JobId));
        Assert.Equal(2, handler.Elements);
        Assert.Equal("Partial", batch.Run.Status);
        Assert.Contains(batch.Items, x => x.State == "Available");
        Assert.Contains(batch.Items, x => x.State == "Unavailable");
        Assert.Equal(before, await Results("?sort=BestMatch"));
        Assert.Equal(before.Skip(10), await Results("?page=2&pageSize=10"));
        Assert.Equal(HttpStatusCode.BadRequest, (await User.GetAsync("/api/v1/recommendations?sort=ShortestDistance")).StatusCode);
    }

    [Fact]
    public async Task SettingsIsolationAndProtection()
    {
        using var anonymous = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(SettingsPath)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await User.PutAsJsonAsync(SettingsPath, new { address = Private })).StatusCode);
        await Set();
        Assert.Equal(HttpStatusCode.BadRequest, (await User.PutAsJsonAsync(SettingsPath, new { address = Private, userId = "other" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await User.PostAsJsonAsync(Runs, new { mode = "Recommendations", jobs = new[] { Id(1) } })).StatusCode);
        Assert.Equal(Private, (await User.GetFromJsonAsync<Settings>(SettingsPath))!.Address);
        using var admin = await fixture.Login("Admin");
        await Token(admin);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(SettingsPath)).StatusCode);
        Assert.Empty(handler.Paths);
        var result = await Read(await User.PostAsync(SettingsPath + "/validate", null));
        Assert.Equal("Valid", result.Validation);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(Runs + "/" + result.Run.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync(Runs + "/" + result.Run.Id + "/cancel", null)).StatusCode);
        Assert.Equal("OriginRequired", (await admin.GetFromJsonAsync<JsonElement>(Base + "/jobs/" + Id(1))).GetProperty("state").GetString());
        using var scope = Scope();
        var db = Db(scope);
        var settings = await db.UserCommuteSettings.SingleAsync();
        Assert.DoesNotContain(Private, settings.ProtectedOrigin);
        var keys = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>();
        Assert.Throws<CryptographicException>(() => keys.CreateProtector("JobPilot.Commute.Origin.v1", "other").Unprotect(settings.ProtectedOrigin));
        settings.ProtectedOrigin = "corrupt";
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await User.GetAsync(SettingsPath)).StatusCode);
        (await User.PutAsJsonAsync(SettingsPath, new { address = Private, isEnabled = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await StartJob()).StatusCode);
        (await User.DeleteAsync(SettingsPath)).EnsureSuccessStatusCode();
        Assert.Empty(await db.UserCommuteSettings.AsNoTracking().ToListAsync());
        Assert.Single(handler.Paths);
    }

    [Fact]
    public async Task EstimateOnlyOnInitiatingPost()
    {
        await Set();
        var item = Assert.Single((await Read(await StartJob())).Items);
        Assert.Equal("Available", item.State);
        Assert.Equal("Exact", item.Precision);
        Assert.Equal(302, item.Estimate!.Seconds);
        Assert.Equal(4321, item.Estimate.Meters);
        Assert.Equal("TrafficAware", item.Estimate.Traffic);
        Assert.Equal("Google Maps", item.Estimate.Attribution);
        Assert.Equal("ResponseOnly", item.Estimate.Freshness);
        Assert.True(item.Estimate.DepartureUtc > item.Estimate.CalculatedUtc);
        var calls = handler.Paths.Count;
        var detail = await User.GetFromJsonAsync<JsonElement>("/api/v1/jobs/" + Id(1));
        Assert.Equal("Stale", detail.GetProperty("commute").GetString());
        Assert.DoesNotContain(Private, detail.GetRawText());
        var progress = await User.GetStringAsync(Runs + "/latest");
        Assert.DoesNotContain("meters", progress);
        Assert.Equal(calls, handler.Paths.Count);
        using var s = Scope();
        var db = Db(s);
        Assert.Equal("Stale", (await db.CommuteResults.SingleAsync()).State);
        var audit = (await db.CommuteRuns.SingleAsync()).Attempts;
        Assert.DoesNotContain(Private, audit);
        Assert.DoesNotContain("4321", audit);
        Assert.Equal(4, JsonSerializer.Deserialize<Debit[]>(audit)!.Length);
        var doc = await User.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var operation = doc.GetProperty("paths").GetProperty(Base + "/jobs/{id}/route-preview").GetProperty("post");
        Assert.Contains("X-XSRF-TOKEN", operation.GetRawText());
        Assert.Contains("CookieAuth", operation.GetRawText());
        Assert.Contains("encodedPolyline", doc.GetProperty("components").GetRawText());
        Assert.Equal(8, doc.GetProperty("paths").EnumerateObject().Count(x => x.Name.StartsWith(Base)));
        (await User.DeleteAsync(SettingsPath)).EnsureSuccessStatusCode();
        Assert.Empty(await db.CommuteResults.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task NonRooftopLandmarkStaysUnconfirmed()
    {
        await Token(User);
        (await User.PutAsJsonAsync(SettingsPath, new { address = "Synthetic Landmark", kind = "Landmark" })).EnsureSuccessStatusCode();
        handler.Precision = "GEOMETRIC_CENTER";
        var reply = await Read(await User.PostAsync(SettingsPath + "/validate", null));
        Assert.Equal("Unconfirmed", reply.Validation);
        Assert.Empty(reply.Items);
        Assert.Single(handler.Paths);
    }

    [Theory]
    [InlineData("Menara Different")]
    [InlineData("Petaling Jaya")]
    public async Task WorkplaceRequiresBuildingIdentity(string returnedName)
    {
        await Set();
        handler.OverrideName = returnedName;
        var item = Assert.Single((await Read(await StartJob())).Items);
        Assert.Equal("Unconfirmed", item.State);
        Assert.Null(item.Estimate);
        Assert.Equal(2, handler.Paths.Count);
    }

    [Fact]
    public async Task DisconnectedPostDoesNotCancelWorkerOrAllowGetReplay()
    {
        await Set();
        handler.Hold = true;
        using var caller = new CancellationTokenSource();
        var post = User.PostAsJsonAsync(Runs, new { mode = "Single", jobId = Id(1) }, caller.Token);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(post.IsCompleted);
        var calls = handler.Paths.Count;
        var run = (await User.GetFromJsonAsync<Progress>(Runs + "/latest"))!;
        Assert.Equal("Running", run.Status);
        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => post);
        using var scope = Scope();
        var worker = scope.ServiceProvider.GetRequiredService<CommuteWorker>();
        var owner = (await Db(scope).UserCommuteSettings.SingleAsync()).UserId;
        var ticket = Assert.IsType<Ticket>(worker.Current(owner));
        Assert.False(ticket.Stop.IsCancellationRequested);
        handler.Release.TrySetResult();
        var finished = await ticket.Reply.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("Succeeded", finished.Run.Status);
        Assert.Equal("Available", Assert.Single(finished.Items).State);
        foreach (var url in new[] { Runs + "/" + run.Id, Runs + "/latest", Base + "/jobs/" + Id(1), "/api/v1/jobs/" + Id(1) })
        {
            var response = await User.GetAsync(url);
            response.EnsureSuccessStatusCode();
            Assert.True(response.Headers.CacheControl?.NoStore);
            var text = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("\"meters\"", text);
            Assert.DoesNotContain("\"seconds\"", text);
        }
        Assert.Equal("Stale", (await Db(scope).CommuteResults.SingleAsync()).State);
        Assert.Equal(calls, handler.Paths.Count);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("replace")]
    [InlineData("workplace")]
    public async Task DelayedPublication(string action)
    {
        await Set();
        handler.Hold = true;
        var pending = StartJob();
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(HttpStatusCode.Conflict, (await StartJob()).StatusCode);
        var run = await User.GetFromJsonAsync<Progress>(Runs + "/latest");
        Assert.Equal("Running", run!.Status);
        using var s = Scope();
        var db = Db(s);
        Assert.Contains("Routes", (await db.CommuteRuns.AsNoTracking().SingleAsync()).Attempts);
        if (action == "cancel") (await User.PostAsync(Runs + "/" + run.Id + "/cancel", null)).EnsureSuccessStatusCode();
        if (action == "replace") (await User.PutAsJsonAsync(SettingsPath, new { address = "Different origin", departureTime = "09:30" })).EnsureSuccessStatusCode();
        if (action == "workplace") await db.Jobs.Where(x => x.Id == Id(1)).ExecuteUpdateAsync(set => set.SetProperty(x => x.Location, "Other"));
        handler.Release.TrySetResult();
        var reply = await Read(await pending);
        if (action == "workplace") Assert.Equal("Stale", Assert.Single(reply.Items).State);
        else Assert.Equal("Cancelled", reply.Run.Status);
        Assert.Empty(await db.CommuteResults.ToListAsync());
        Assert.Contains("Routes", (await db.CommuteRuns.AsNoTracking().SingleAsync()).Attempts);
    }

    [Theory]
    [InlineData("No. 55, Jln Private, Taman Mock, 00000 Petaling Jaya, Selangor", "street_address", "", "ROOFTOP", 1, true)]
    [InlineData("No 55 Jalan Private Mock Park 00000 Petaling Jaya", "street_address", "", "ROOFTOP", 1, true)]
    [InlineData("55 Jalan Private, 00000Petaling Jaya", "street_address", "", "ROOFTOP", 1, true)]
    [InlineData("55 Jalan Private, Petaling Jaya, 00001", "street_address", "", "ROOFTOP", 1, false)]
    [InlineData("55 Jalan Private, Petaling Jaya, Johor", "street_address", "", "ROOFTOP", 1, false)]
    [InlineData("55A Jalan Private, Petaling Jaya", "street_address", "", "ROOFTOP", 1, false)]
    [InlineData("55 Jalan Other, Petaling Jaya", "street_address", "", "ROOFTOP", 1, false)]
    [InlineData(Private, "street_address", "", "ROOFTOP", 1, true)]
    [InlineData(Private, "street_address", "", "RANGE_INTERPOLATED", 1, true)]
    [InlineData("56 Jalan Private, Petaling Jaya", "street_address", "", "RANGE_INTERPOLATED", 1, false)]
    [InlineData("Alpha, Petaling Jaya", "train_station", "Alpha", "GEOMETRIC_CENTER", 1, true)]
    [InlineData("Alpha, Petaling Jaya", "train_station", "", "GEOMETRIC_CENTER", 1, false)]
    [InlineData("Alpha, Petaling Jaya", "shopping_mall", "Alpha", "GEOMETRIC_CENTER", 1, true)]
    [InlineData("Alpha, Petaling Jaya", "premise", "Alpha", "GEOMETRIC_CENTER", 1, true)]
    [InlineData("Petaling Jaya, Petaling Jaya", "locality", "Petaling Jaya", "ROOFTOP", 1, false)]
    [InlineData("Alpha, Petaling Jaya", "premise", "Alpha", "APPROXIMATE", 1, false)]
    [InlineData("Alpha, Penang", "premise", "Alpha", "ROOFTOP", 1, false)]
    [InlineData("Alpha, Petaling Jaya", "premise", "Alpha", "ROOFTOP", 2, false)]
    public async Task OriginEvidence(string address, string type, string name, string precision, int count, bool valid)
    {
        await Token(User);
        handler.Type = type;
        handler.Name = name;
        handler.Count = count;
        handler.Precision = precision;
        var kind = type == "street_address" ? "Address" : "Landmark";
        (await User.PutAsJsonAsync(SettingsPath, new { address, kind })).EnsureSuccessStatusCode();
        Assert.Equal(valid ? "Valid" : "Unconfirmed", (await Read(await User.PostAsync(SettingsPath + "/validate", null))).Validation);
    }

    [Theory]
    [InlineData("menara-EXAMPLE")]
    [InlineData("Example Tower")]
    [InlineData("Menara Example (Petaling Jaya)")]
    public async Task BuildingVariant(string name)
    {
        await Set();
        handler.OverrideName = name;
        Assert.Equal("Available", Assert.Single((await Read(await StartJob())).Items).State);
    }

    [Theory]
    [InlineData(0, "NoCandidates")]
    [InlineData(2, "MultipleCandidates")]
    public async Task CandidateDiagnostics(int count, string reason)
    {
        await Set();
        handler.Count = count;
        var reply = await Read(await User.PostAsync(SettingsPath + "/validate", null));
        Assert.Equal(reason, Assert.Single(reply.Reasons!));
        var line = Assert.Single(logs.Entries, s => s.Contains("OriginValidation RunId="));
        Assert.Contains($"CandidateCount={count}", line);
        Assert.Contains($"Rejection={reason}", line);
    }

    [Fact]
    public async Task WorkplaceFailuresExplainIndependentGatesOnlyOnPost()
    {
        await Set();
        using var scope = Scope();
        var db = Db(scope);
        await db.Jobs.Where(j => j.Id == Id(1)).ExecuteUpdateAsync(s =>
            s.SetProperty(j => j.Description, "Workplace: 23 Jalan Example, Petaling Jaya"));
        handler.Precision = "GEOMETRIC_CENTER";
        var reply = await Read(await StartJob());
        var item = Assert.Single(reply.Items);
        Assert.Equal("Unconfirmed", item.State);
        Assert.Equal(new[] { "InsufficientPrecision", "AddressComponentMismatch" }, item.Reasons);
        Assert.DoesNotContain("AddressComponentMismatch", await User.GetStringAsync(Runs + "/" + reply.Run.Id));
        Assert.DoesNotContain("AddressComponentMismatch", JsonSerializer.Serialize(await db.CommuteRuns.ToArrayAsync()));
    }

    private static string PreviewPath(int n = 1) => Base + "/jobs/" + Id(n) + "/route-preview";
    private Task<HttpResponseMessage> Preview(int n = 1) => User.PostAsync(PreviewPath(n), null);

    [Fact]
    public async Task PreviewAuthorizationAndInput()
    {
        using var anonymous = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(PreviewPath(), null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Preview()).StatusCode);
        await Token(User);
        Assert.Equal(HttpStatusCode.Conflict, (await Preview()).StatusCode);
        (await User.PutAsJsonAsync(SettingsPath, new { address = Private, isEnabled = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Preview()).StatusCode);
        (await User.PutAsJsonAsync(SettingsPath, new { address = Private, departureTime = "18:00" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Preview()).StatusCode);
        (await User.PutAsJsonAsync(SettingsPath, new { address = Private })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await User.PostAsJsonAsync(PreviewPath(), new { userId = "other" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await User.PostAsJsonAsync(Runs, new { mode = "Preview", jobId = Id(1) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await User.PostAsync(Base + "/jobs/" + Guid.Empty + "/route-preview", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Preview(6)).StatusCode);
        using var admin = await fixture.Login("Admin");
        await Token(admin);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync(PreviewPath(), null)).StatusCode);
        Assert.Empty(handler.Paths);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PreviewNeedsBothSwitches(bool master)
    {
        disabled = !master;
        handler.PreviewEnabled = !master;
        await Set();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Preview()).StatusCode);
        Assert.Empty(handler.Paths);
    }

    [Fact]
    public async Task PreviewTransientAndIndependent()
    {
        await Set();
        var response = await Preview();
        Assert.DoesNotContain(Private, await response.Content.ReadAsStringAsync());
        var reply = await Read(response);
        var item = Assert.Single(reply.Items);
        Assert.Equal("Available", item.State);
        Assert.Equal("Exact", item.Precision);
        Assert.Equal(handler.Shape, item.EncodedPolyline);
        Assert.Equal("TrafficAware", item.Estimate!.Traffic);
        Assert.Equal("Google Maps", item.Estimate.Attribution);
        Assert.Equal(11120, item.Estimate.Meters);
        using var scope = Scope();
        var db = Db(scope);
        Assert.Empty(await db.CommuteResults.ToArrayAsync());
        var persisted = JsonSerializer.Serialize(await db.CommuteRuns.ToArrayAsync());
        Assert.Contains("Preview", persisted);
        foreach (var content in new[] { persisted, await User.GetStringAsync(Runs + "/latest"),
            await User.GetStringAsync(Runs + "/" + reply.Run.Id), await User.GetStringAsync(Base + "/jobs/" + Id(1)) })
        {
            Assert.DoesNotContain(handler.Shape!, content);
            Assert.DoesNotContain("encodedPolyline", content);
            Assert.DoesNotContain("distanceMeters", content);
        }
        Assert.DoesNotContain(logs.Entries, l => l.Contains(handler.Shape!) || l.Contains(Private));
        Assert.DoesNotContain("encodedPolyline", await (await StartJob()).Content.ReadAsStringAsync());
        Assert.Equal(1, handler.PreviewCalls);
    }

    [Fact]
    public async Task PreviewWorkplacePolicy()
    {
        await Set();
        Assert.Equal("AreaOnly", Assert.Single((await Read(await Preview(7))).Items).State);
        research.Enabled = true;
        Assert.Equal("Probable", Assert.Single((await Read(await Preview(7))).Items).Precision);
        handler.OverrideName = "Different";
        var rejected = Assert.Single((await Read(await Preview())).Items);
        Assert.Equal("Unconfirmed", rejected.State);
        Assert.Contains("IdentityMismatch", rejected.Reasons!);
        handler.OverrideName = null;
        handler.Count = 2;
        Assert.Equal("InvalidOrigin", Assert.Single((await Read(await Preview())).Items).State);
        using var scope = Scope();
        await Db(scope).Jobs.Where(j => j.Id == Id(1)).ExecuteUpdateAsync(s => s.SetProperty(j => j.WorkArrangement, JobWorkArrangement.Remote));
        Assert.Equal("Remote", Assert.Single((await Read(await Preview())).Items).State);
        Assert.Equal(1, handler.PreviewCalls);
    }

    [Fact]
    public async Task PreviewChargesEveryAttemptWithoutRetry()
    {
        await Set();
        handler.Timeout = true;
        Assert.Equal("Unavailable", Assert.Single((await Read(await Preview())).Items).State);
        handler.Timeout = false;
        foreach (var shape in new[] { null, "bad" })
        {
            handler.Shape = shape;
            var item = Assert.Single((await Read(await Preview())).Items);
            Assert.Equal("InvalidGeometry", item.State);
            Assert.NotNull(item.Estimate);
            Assert.Null(item.EncodedPolyline);
        }
        Assert.Equal("BudgetExceeded", Assert.Single((await Read(await Preview())).Items).State);
        Assert.Equal(3, handler.PreviewCalls);
        Assert.Equal("Available", Assert.Single((await Read(await StartJob())).Items).State);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("delete")]
    [InlineData("replace")]
    public async Task PreviewCancellation(string action)
    {
        await Set();
        handler.Hold = true;
        var pending = Preview();
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(HttpStatusCode.Conflict, (await Preview()).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await StartJob()).StatusCode);
        using var scope = Scope();
        var db = Db(scope);
        var run = await db.CommuteRuns.AsNoTracking().SingleAsync();
        Assert.Contains("Preview", run.Attempts);
        if (action == "cancel") (await User.PostAsync(Runs + "/" + run.Id + "/cancel", null)).EnsureSuccessStatusCode();
        if (action == "delete") (await User.DeleteAsync(SettingsPath)).EnsureSuccessStatusCode();
        if (action == "replace") (await User.PutAsJsonAsync(SettingsPath, new { address = "New Origin" })).EnsureSuccessStatusCode();
        handler.Release.TrySetResult();
        var response = await Read(await pending);
        Assert.Equal("Cancelled", response.Run.Status);
        Assert.Empty(response.Items);
        Assert.Contains("Preview", (await db.CommuteRuns.AsNoTracking().SingleAsync()).Attempts);
    }

    [Fact]
    public async Task PreviewRejectsInvalidResponses()
    {
        await Set();
        foreach (var payload in new[] { new string('x', 262145), """{"routes":[{},{}]}""",
            """{"routes":[{"duration":"0s","distanceMeters":10}]}""" })
        {
            handler.PreviewResponse = payload;
            var item = Assert.Single((await Read(await Preview())).Items);
            Assert.Equal("Unavailable", item.State);
            Assert.Null(item.Estimate);
            Assert.Null(item.EncodedPolyline);
        }
        Assert.Equal(3, handler.PreviewCalls);
    }

    [Fact]
    public async Task DisconnectedPreviewCannotBeReplayed()
    {
        await Set();
        handler.Hold = true;
        using var caller = new CancellationTokenSource();
        var post = User.PostAsync(PreviewPath(), null, caller.Token);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using var scope = Scope();
        var owner = (await Db(scope).UserCommuteSettings.SingleAsync()).UserId;
        var ticket = scope.ServiceProvider.GetRequiredService<CommuteWorker>().Current(owner)!;
        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => post);
        Assert.False(ticket.Stop.IsCancellationRequested);
        handler.Release.TrySetResult();
        var result = await ticket.Reply.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(handler.Shape, Assert.Single(result.Items).EncodedPolyline);
        Assert.DoesNotContain("encodedPolyline", await User.GetStringAsync(Runs + "/" + ticket.Id));
        Assert.Equal(1, handler.PreviewCalls);
    }

    [Fact]
    public async Task PreviewReservationsSerializeLastSlot()
    {
        await Set();
        using var scope = Scope();
        var db = Db(scope);
        var settings = await db.UserCommuteSettings.SingleAsync();
        var run = new CommuteRun { UserId = settings.UserId, Version = settings.Version, Status = "Running", RequestedAt = fixture.Now.UtcDateTime };
        db.Add(run);
        await db.SaveChangesAsync();
        var budget = scope.ServiceProvider.GetRequiredService<CommuteBudget>();
        async Task<bool> TryPreview()
        {
            try { await budget.Reserve(run.Id, "Preview", 1, default); return true; }
            catch (LimitReached) { return false; }
        }
        Assert.True(await TryPreview());
        Assert.True(await TryPreview());
        Assert.Single(await Task.WhenAll(Task.Run(TryPreview), Task.Run(TryPreview)), ok => ok);
        Assert.False(await TryPreview());
    }
}
