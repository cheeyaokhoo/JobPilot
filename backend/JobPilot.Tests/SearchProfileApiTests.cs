using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using JobPilot.Application.SearchProfiles;
using JobPilot.Domain.SearchProfiles;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobPilot.Tests;

public sealed class SearchProfileApiTests : IAsyncLifetime
{
    private string _cs = $"Data Source=search-profile-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private SqliteConnection _keeper = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        _keeper = new SqliteConnection(_cs);
        await _keeper.OpenAsync();
        _cs = await IntegrationDatabase.Create(_cs);
        var options = IntegrationDatabase.Options(_cs);
        await using (var db = new JobPilotDbContext(options)) await db.Database.MigrateAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:Provider", IntegrationDatabase.Provider);
            builder.UseSetting("ConnectionStrings:Default", _cs);
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = IntegrationDatabase.Provider, ["ConnectionStrings:Default"] = _cs
            }));
        });
        using var scope = _factory.Services.CreateScope();
        await IntegrationDatabase.Verify(scope.ServiceProvider.GetRequiredService<JobPilotDbContext>(), _cs);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await RoleProvisioner.EnsureRolesAsync(roles);
        foreach (var email in new[] { "profile-a@example.test", "profile-b@example.test" })
        {
            var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, "Profile!Password123")).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, RoleNames.User)).Succeeded);
        }
    }

    public async Task DisposeAsync()
    {
        _factory.Dispose();
        await _keeper.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task SQLiteMigrationCreatesExactlySixSearchProfileTablesAndUniqueOwnerIndex()
    {
        await using var connection = new SqliteConnection(_cs);
        await connection.OpenAsync();
        await using var tablesCommand = connection.CreateCommand();
        tablesCommand.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name LIKE 'Search%' ORDER BY name";
        var tables = new List<string>();
        await using (var reader = await tablesCommand.ExecuteReaderAsync())
            while (await reader.ReadAsync()) tables.Add(reader.GetString(0));
        Assert.Equal(new[] { "SearchEmploymentTypes", "SearchKeywords", "SearchLocations", "SearchProfiles", "SearchSkills", "SearchWorkArrangements" }, tables);

        await using var indexCommand = connection.CreateCommand();
        indexCommand.CommandText = "PRAGMA index_list('SearchProfiles')";
        await using var indexes = await indexCommand.ExecuteReaderAsync();
        var uniqueOwnerIndexFound = false;
        while (await indexes.ReadAsync())
            if (indexes.GetInt64(2) == 1 && indexes.GetString(1).Contains("UserId", StringComparison.Ordinal)) uniqueOwnerIndexFound = true;
        Assert.True(uniqueOwnerIndexFound);
    }

    [Fact]
    public async Task SearchProfileIsPrivateAndPutCreatesThenFullyReplaces()
    {
        using var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/search-profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync("/api/v1/search-profile", ValidRequest())).StatusCode);

        using var userA = _factory.CreateClient();
        using var userB = _factory.CreateClient();
        await LoginAsync(userA, "profile-a@example.test");
        await LoginAsync(userB, "profile-b@example.test");
        Assert.Equal(HttpStatusCode.NotFound, (await userA.GetAsync("/api/v1/search-profile")).StatusCode);
        var create = await userA.SendAsync(Request(ValidRequest(), await CsrfAsync(userA)));
        Assert.True(create.StatusCode == HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var userAProfileId = created.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(2, created.RootElement.GetProperty("keywords").GetArrayLength());
        Assert.Equal(1, created.RootElement.GetProperty("locations").GetArrayLength());
        Assert.Equal(2, created.RootElement.GetProperty("skills").GetArrayLength());
        Assert.Equal(2, created.RootElement.GetProperty("employmentTypes").GetArrayLength());
        Assert.Equal(2, created.RootElement.GetProperty("workArrangements").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await userB.GetAsync("/api/v1/search-profile")).StatusCode);
        var forgedOwnerPayload = JsonSerializer.SerializeToNode(ValidRequest())!.AsObject();
        forgedOwnerPayload["userId"] = "profile-a@example.test";
        using var userBCreate = await userB.SendAsync(Request(forgedOwnerPayload, await CsrfAsync(userB)));
        Assert.Equal(HttpStatusCode.Created, userBCreate.StatusCode);
        using var userBProfile = JsonDocument.Parse(await userBCreate.Content.ReadAsStringAsync());
        Assert.NotEqual(userAProfileId, userBProfile.RootElement.GetProperty("id").GetGuid());

        var replaced = await userA.SendAsync(Request(ValidRequest() with { Keywords = [], Locations = [], ProfessionalBackground = ValidRequest().ProfessionalBackground! with { Skills = [] }, JobPreferences = ValidRequest().JobPreferences! with { EmploymentTypes = [], WorkArrangements = [] } }, await CsrfAsync(userA)));
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        using var saved = JsonDocument.Parse(await replaced.Content.ReadAsStringAsync());
        foreach (var name in new[] { "keywords", "locations", "skills", "employmentTypes", "workArrangements" })
            Assert.Equal(0, saved.RootElement.GetProperty(name).GetArrayLength());
    }

    [Fact]
    public async Task InvalidPutDoesNotChangeExistingProfileAndCsrfIsRequired()
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");
        var csrf = await CsrfAsync(client);
        using var withoutCsrf = await client.PutAsJsonAsync("/api/v1/search-profile", ValidRequest());
        Assert.Equal(HttpStatusCode.BadRequest, withoutCsrf.StatusCode);
        using var create = await client.SendAsync(Request(ValidRequest(), csrf));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var invalid = ValidRequest() with { JobPreferences = ValidRequest().JobPreferences! with { MinimumSalary = -1 }, Keywords = [new("same", KeywordType.Include), new(" SAME ", KeywordType.Exclude)] };
        using var rejected = await client.SendAsync(Request(invalid, csrf));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using var unchanged = JsonDocument.Parse(await (await client.GetAsync("/api/v1/search-profile")).Content.ReadAsStringAsync());
        Assert.Equal(3000, unchanged.RootElement.GetProperty("minimumSalary").GetDecimal());
        Assert.Equal(2, unchanged.RootElement.GetProperty("keywords").GetArrayLength());
    }

    [Fact]
    public async Task InvalidEnumsLocationsAndDuplicateSkillsAreRejected()
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");
        var csrf = await CsrfAsync(client);
        var valid = ValidRequest();

        var invalidEnum = valid with { JobPreferences = valid.JobPreferences! with { EmploymentTypes = [(EmploymentType)999] } };
        using var enumResponse = await client.SendAsync(Request(invalidEnum, csrf));
        Assert.Equal(HttpStatusCode.BadRequest, enumResponse.StatusCode);

        var invalidLocation = valid with { Locations = [new("ZZ", "", "")] };
        using var locationResponse = await client.SendAsync(Request(invalidLocation, csrf));
        Assert.Equal(HttpStatusCode.BadRequest, locationResponse.StatusCode);

        var duplicateSkills = valid with { ProfessionalBackground = valid.ProfessionalBackground! with { Skills = ["C#", " c# "] } };
        using var skillsResponse = await client.SendAsync(Request(duplicateSkills, csrf));
        Assert.Equal(HttpStatusCode.BadRequest, skillsResponse.StatusCode);

        var duplicateLocations = valid with { Locations = [new("MY", "Selangor", "Petaling Jaya"), new("my", " selangor ", "petaling jaya")] };
        using var duplicateLocationsResponse = await client.SendAsync(Request(duplicateLocations, csrf));
        Assert.Equal(HttpStatusCode.BadRequest, duplicateLocationsResponse.StatusCode);
    }

    [Fact]
    public async Task NullEntriesInChildCollectionsReturnValidationErrors()
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");
        var valid = ValidRequest();
        var request = valid with
        {
            Keywords = [null!],
            Locations = [null!]
        };

        using var response = await client.SendAsync(Request(request, await CsrfAsync(client)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ConcurrentFirstPutCreatesAtMostOneProfile()
    {
        using var clientA = _factory.CreateClient();
        using var clientB = _factory.CreateClient();
        await LoginAsync(clientA, "profile-a@example.test");
        await LoginAsync(clientB, "profile-a@example.test");
        var requestA = Request(ValidRequest(), await CsrfAsync(clientA));
        var requestB = Request(ValidRequest(), await CsrfAsync(clientB));

        var responses = await Task.WhenAll(clientA.SendAsync(requestA), clientB.SendAsync(requestB));
        try
        {
            Assert.All(responses, response => Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Conflict }));
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync("profile-a@example.test");
        Assert.NotNull(user);
        Assert.Equal(1, await db.SearchProfiles.CountAsync(profile => profile.UserId == user.Id));
    }

    [Fact]
    public async Task OpenApiDocumentsSearchProfileAuthenticationCsrfAndResponses()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var path = document.RootElement.GetProperty("paths").GetProperty("/api/v1/search-profile");
        var get = path.GetProperty("get");
        Assert.Contains(get.GetProperty("security").EnumerateArray(), requirement => requirement.TryGetProperty("CookieAuth", out _));
        Assert.True(get.GetProperty("responses").TryGetProperty("404", out _));
        var put = path.GetProperty("put");
        Assert.Contains(put.GetProperty("parameters").EnumerateArray(), parameter => parameter.GetProperty("name").GetString() == "X-XSRF-TOKEN");
        var statuses = put.GetProperty("responses");
        Assert.True(statuses.TryGetProperty("200", out _));
        Assert.True(statuses.TryGetProperty("201", out _));
        Assert.True(statuses.TryGetProperty("400", out _));
        Assert.True(statuses.TryGetProperty("401", out _));
        Assert.True(statuses.TryGetProperty("409", out _));
    }

    [Fact]
    public async Task PutReplacesExistingProfileWithNonEmptyCollections()
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");
        using var create = await client.SendAsync(Request(ValidRequest(), await CsrfAsync(client)));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        // Keeps some existing entries (same keyword, skill, type) and adds new ones, so old child rows are
        // deleted and new rows with the same unique values are inserted in one save.
        var replacement = ValidRequest() with
        {
            IsEnabled = false,
            Keywords = [new("C#", KeywordType.Include), new("ASP.NET Core", KeywordType.Include), new("Commission-based", KeywordType.Exclude)],
            Locations = [new("MY", "Selangor", null), new("MY", null, "Kuala Lumpur")],
            ProfessionalBackground = ValidRequest().ProfessionalBackground! with { Skills = ["SQL", "React", "Unity"] },
            JobPreferences = ValidRequest().JobPreferences! with { EmploymentTypes = [EmploymentType.FullTime], WorkArrangements = [WorkArrangement.OnSite] },
        };
        using var replaced = await client.SendAsync(Request(replacement, await CsrfAsync(client)));
        Assert.True(replaced.StatusCode == HttpStatusCode.OK, await replaced.Content.ReadAsStringAsync());

        using var saved = JsonDocument.Parse(await (await client.GetAsync("/api/v1/search-profile")).Content.ReadAsStringAsync());
        var root = saved.RootElement;
        Assert.False(root.GetProperty("isEnabled").GetBoolean());
        Assert.Equal(new[] { "ASP.NET Core|Include", "C#|Include", "Commission-based|Exclude" },
            root.GetProperty("keywords").EnumerateArray().Select(x => $"{x.GetProperty("keyword").GetString()}|{x.GetProperty("type").GetString()}").Order(StringComparer.Ordinal));
        Assert.Equal(2, root.GetProperty("locations").GetArrayLength());
        Assert.Equal(new[] { "React", "SQL", "Unity" }, root.GetProperty("skills").EnumerateArray().Select(x => x.GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "FullTime" }, root.GetProperty("employmentTypes").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(new[] { "OnSite" }, root.GetProperty("workArrangements").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task ProfileTimestampsAreSerializedAsUtc()
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");
        using var create = await client.SendAsync(Request(ValidRequest(), await CsrfAsync(client)));
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        using var fetched = JsonDocument.Parse(await (await client.GetAsync("/api/v1/search-profile")).Content.ReadAsStringAsync());
        foreach (var document in new[] { created, fetched })
            foreach (var name in new[] { "createdAt", "updatedAt" })
                Assert.EndsWith("Z", document.RootElement.GetProperty(name).GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("minimumSalary", "-0.01")]
    [InlineData("maximumSalary", "-1")]
    [InlineData("minimumSalary", "3000.125")]
    [InlineData("maximumSalary", "5000.001")]
    [InlineData("maximumSalary", "10000000000")]
    [InlineData("maximumSalary", "9999999999.991")]
    [InlineData("minimumSalary", "123456789012345")]
    public async Task InvalidSalaryIsRejectedWithoutSaving(string field, string value)
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");
        var salary = decimal.Parse(value, CultureInfo.InvariantCulture);
        var prefs = ValidRequest().JobPreferences!;
        // Raise the other bound when needed, so the only error is the one under test.
        prefs = field == "minimumSalary" ? prefs with { MinimumSalary = salary, MaximumSalary = null } : prefs with { MinimumSalary = null, MaximumSalary = salary };

        using var response = await client.SendAsync(Request(ValidRequest() with { JobPreferences = prefs }, await CsrfAsync(client)));

        await AssertValidationErrorAsync(response, $"jobPreferences.{field}");
        using var get = await client.GetAsync("/api/v1/search-profile");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task MinimumSalaryAboveMaximumIsRejected()
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");
        var request = ValidRequest() with { JobPreferences = ValidRequest().JobPreferences! with { MinimumSalary = 5000.01m, MaximumSalary = 5000m } };
        using var response = await client.SendAsync(Request(request, await CsrfAsync(client)));
        await AssertValidationErrorAsync(response, "jobPreferences.maximumSalary");
    }

    [Theory]
    [InlineData("-0.5")]
    [InlineData("60.1")]
    [InlineData("2.25")]
    [InlineData("59.95")]
    [InlineData("1000")]
    public async Task InvalidExperienceIsRejectedWithoutSaving(string value)
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");
        var request = ValidRequest() with { ProfessionalBackground = ValidRequest().ProfessionalBackground! with { YearsOfExperience = decimal.Parse(value, CultureInfo.InvariantCulture) } };

        using var response = await client.SendAsync(Request(request, await CsrfAsync(client)));

        await AssertValidationErrorAsync(response, "professionalBackground.yearsOfExperience");
        using var get = await client.GetAsync("/api/v1/search-profile");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task LargestSupportedSalaryAndExperienceAreStoredExactly()
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");
        var request = ValidRequest() with
        {
            JobPreferences = ValidRequest().JobPreferences! with { MinimumSalary = 0.01m, MaximumSalary = 9_999_999_999.99m },
            ProfessionalBackground = ValidRequest().ProfessionalBackground! with { YearsOfExperience = 60.0m },
        };
        using var create = await client.SendAsync(Request(request, await CsrfAsync(client)));
        Assert.True(create.StatusCode == HttpStatusCode.Created, await create.Content.ReadAsStringAsync());

        using var saved = JsonDocument.Parse(await (await client.GetAsync("/api/v1/search-profile")).Content.ReadAsStringAsync());
        Assert.Equal(0.01m, saved.RootElement.GetProperty("minimumSalary").GetDecimal());
        Assert.Equal(9_999_999_999.99m, saved.RootElement.GetProperty("maximumSalary").GetDecimal());
        Assert.Equal(60m, saved.RootElement.GetProperty("yearsOfExperience").GetDecimal());

        // Trailing zeros are not extra precision: 59.90 years and 5000.000 are accepted.
        var trailingZeros = request with
        {
            JobPreferences = request.JobPreferences! with { MinimumSalary = 5000.000m },
            ProfessionalBackground = request.ProfessionalBackground! with { YearsOfExperience = 59.90m },
        };
        using var replace = await client.SendAsync(Request(trailingZeros, await CsrfAsync(client)));
        Assert.True(replace.StatusCode == HttpStatusCode.OK, await replace.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ViolatingTheOwnerUniqueIndexReturnsConflict()
    {
        // Simulates a concurrent first save that inserted this user's profile after our existence check:
        // the insert really violates IX_SearchProfiles_UserId.
        var userId = await UserIdAsync("profile-a@example.test");
        using var factory = WithBeforeSave(db => db.Database.ExecuteSqlRawAsync(
            "INSERT INTO SearchProfiles (Id, UserId, IsEnabled, SalaryCurrency, SalaryPeriod, CreatedAt, UpdatedAt) VALUES ({0}, {1}, 1, 'MYR', 0, '2026-01-01 00:00:00', '2026-01-01 00:00:00')",
            Guid.NewGuid().ToString().ToUpperInvariant(), userId));
        using var client = factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");

        using var response = await client.SendAsync(Request(ValidRequest(), await CsrfAsync(client)));

        await AssertConflictAsync(response);
    }

    [Fact]
    public async Task ProfileChangedDuringReplaceReturnsConflict()
    {
        // The profile is deleted between loading it and saving, so EF's UPDATE/DELETE statements affect no rows.
        var userId = await UserIdAsync("profile-a@example.test");
        using (var client = _factory.CreateClient())
        {
            await LoginAsync(client, "profile-a@example.test");
            using var create = await client.SendAsync(Request(ValidRequest(), await CsrfAsync(client)));
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        }
        using var factory = WithBeforeSave(db => db.Database.ExecuteSqlRawAsync("DELETE FROM SearchProfiles WHERE UserId = {0}", userId));
        using var racing = factory.CreateClient();
        await LoginAsync(racing, "profile-a@example.test");

        using var response = await racing.SendAsync(Request(ValidRequest() with { IsEnabled = false }, await CsrfAsync(racing)));

        await AssertConflictAsync(response);
    }

    [Fact]
    public async Task UnexpectedDatabaseFailureReturnsGeneric500()
    {
        // A trigger makes every skill insert fail inside SQLite. It is a constraint error, but not a save race.
        using (var command = _keeper.CreateCommand())
        {
            command.CommandText = "CREATE TRIGGER FailSkillInsert BEFORE INSERT ON SearchSkills BEGIN SELECT RAISE(ABORT, 'internal-detail-7f3a'); END;";
            await command.ExecuteNonQueryAsync();
        }
        using var client = _factory.CreateClient();
        await LoginAsync(client, "profile-a@example.test");

        using var response = await client.SendAsync(Request(ValidRequest(), await CsrfAsync(client)));

        await AssertGenericServerErrorAsync(response);
        using var get = await client.GetAsync("/api/v1/search-profile");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task UniqueViolationOnAChildTableIsNotReportedAsConflict()
    {
        // A stray duplicate skill row makes the new "SQL" skill violate IX_SearchSkills_SearchProfileId_SkillName.
        // That is a data fault, not a lost race, so it must not be reported as a user conflict.
        using (var client = _factory.CreateClient())
        {
            await LoginAsync(client, "profile-a@example.test");
            using var create = await client.SendAsync(Request(ValidRequest(), await CsrfAsync(client)));
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        }
        using var factory = WithBeforeSave(db =>
        {
            var profileId = db.ChangeTracker.Entries<SearchProfile>().Single().Entity.Id;
            return db.Database.ExecuteSqlRawAsync("INSERT INTO SearchSkills (Id, SearchProfileId, SkillName) VALUES ({0}, {1}, 'SQL')",
                Guid.NewGuid().ToString().ToUpperInvariant(), profileId.ToString().ToUpperInvariant());
        });
        using var faulty = factory.CreateClient();
        await LoginAsync(faulty, "profile-a@example.test");

        using var response = await faulty.SendAsync(Request(ValidRequest() with { IsEnabled = false }, await CsrfAsync(faulty)));

        await AssertGenericServerErrorAsync(response);
        using var unchanged = JsonDocument.Parse(await (await faulty.GetAsync("/api/v1/search-profile")).Content.ReadAsStringAsync());
        Assert.True(unchanged.RootElement.GetProperty("isEnabled").GetBoolean());
    }

    private static async Task AssertValidationErrorAsync(HttpResponseMessage response, string field)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(body);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _), body);
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Conflict, body);
        using var problem = JsonDocument.Parse(body);
        Assert.Equal("SEARCH_PROFILE_CONFLICT", problem.RootElement.GetProperty("code").GetString());
    }

    private static async Task AssertGenericServerErrorAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.InternalServerError, body);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        foreach (var leak in new[] { "SEARCH_PROFILE_CONFLICT", "internal-detail", "SQLite", "SearchSkills", "INSERT", "Data Source", "Exception", " at " })
            Assert.DoesNotContain(leak, body, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> UserIdAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email))!.Id;
    }

    private WebApplicationFactory<Program> WithBeforeSave(Func<DbContext, Task> action) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<JobPilotDbContext>(options => options.AddInterceptors(new BeforeSearchProfileSave(action)))));

    /// <summary>Runs SQL on the save's own connection and transaction just before a Search Profile save, once.</summary>
    private sealed class BeforeSearchProfileSave(Func<DbContext, Task> action) : SaveChangesInterceptor
    {
        private int _ran;
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context is { } db && db.ChangeTracker.Entries<SearchProfile>().Any() && Interlocked.Exchange(ref _ran, 1) == 0)
                await action(db);
            return result;
        }
    }

    private async Task LoginAsync(HttpClient client, string email)
    {
        var csrf = await CsrfAsync(client);
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password = "Profile!Password123" }) };
        login.Headers.Add("X-XSRF-TOKEN", csrf);
        using var response = await client.SendAsync(login);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
    private static async Task<string> CsrfAsync(HttpClient client) => (await client.GetFromJsonAsync<Token>("/api/v1/security/csrf-token"))!.RequestToken;
    private static HttpRequestMessage Request(object body, string token) { var r = new HttpRequestMessage(HttpMethod.Put, "/api/v1/search-profile") { Content = JsonContent.Create(body) }; r.Headers.Add("X-XSRF-TOKEN", token); return r; }
    private static SearchProfileRequest ValidRequest() => new(true, new(3000, 5000, "MYR", SalaryPeriod.Monthly, [EmploymentType.FullTime, EmploymentType.Contract], [WorkArrangement.Hybrid, WorkArrangement.Remote]), [new("C#", KeywordType.Include), new("Sales", KeywordType.Exclude)], [new("my", " Selangor ", "Petaling Jaya")], new(HighestEducation.Bachelor, "Computer Science", 2, ["C#", "SQL"]));
    private sealed record Token(string RequestToken);
}
