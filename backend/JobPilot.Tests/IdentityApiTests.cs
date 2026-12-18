using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Concurrent;
using System.Text.Json;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace JobPilot.Tests;

public sealed class IdentityApiTests : IAsyncLifetime
{
    private string _connectionString = $"Data Source=jobpilot-auth-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private SqliteConnection _keeper = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _admin = null!;
    private HttpClient _user = null!;
    private readonly ConcurrentQueue<string> _capturedLogs = new();

    public async Task InitializeAsync()
    {
        _keeper = new SqliteConnection(_connectionString);
        await _keeper.OpenAsync();
        _connectionString = await IntegrationDatabase.Create(_connectionString);
        var options = IntegrationDatabase.Options(_connectionString);
        await using (var db = new JobPilotDbContext(options)) await db.Database.MigrateAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(new RecordingLoggerProvider(_capturedLogs)));
            builder.ConfigureServices(services => services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero));
            builder.UseSetting("Database:Provider", IntegrationDatabase.Provider);
            builder.UseSetting("ConnectionStrings:Default", _connectionString);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string,string?>
            {
                ["Database:Provider"] = IntegrationDatabase.Provider,
                ["ConnectionStrings:Default"] = _connectionString,
                ["InvitationCapacity:MaximumUsers"] = "3"
            }));
        });
        _admin = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        await IntegrationDatabase.Verify(scope.ServiceProvider.GetRequiredService<JobPilotDbContext>(), _connectionString);
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = new ApplicationUser { UserName = "admin@example.test", Email = "admin@example.test", EmailConfirmed = true };
        Assert.True((await manager.CreateAsync(admin, "Admin!Password234")).Succeeded);
        Assert.True((await manager.AddToRoleAsync(admin, RoleNames.Admin)).Succeeded);
        var user = new ApplicationUser { UserName = "user@example.test", Email = "user@example.test", EmailConfirmed = true };
        Assert.True((await manager.CreateAsync(user, "User!Password234")).Succeeded);
        Assert.True((await manager.AddToRoleAsync(user, RoleNames.User)).Succeeded);
        _user = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _admin.Dispose(); _user.Dispose(); _factory.Dispose();
        await _keeper.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }

    private static async Task<string> CsrfAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<CsrfResponse>("/api/v1/security/csrf-token");
        Assert.False(string.IsNullOrWhiteSpace(response?.RequestToken));
        return response!.RequestToken;
    }

    private static HttpRequestMessage JsonRequest(HttpMethod method, string path, object body, string token)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private async Task<string> LoginAsync(HttpClient client, string email, string password)
    {
        using var response = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email, password }, await CsrfAsync(client)));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var authCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("JobPilot.Auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", authCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", authCookie, StringComparison.OrdinalIgnoreCase);
        return "";
    }

    [Fact]
    public async Task LoginMeLogoutUsesHttpOnlyCookieAndInvalidatesSession()
    {
        using var client = _factory.CreateClient();
        using var anonymous = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var anonymousLogout = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout") { Headers = { { "X-XSRF-TOKEN", await CsrfAsync(client) } } });
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousLogout.StatusCode);
        await LoginAsync(client, "user@example.test", "User!Password234");
        using var me = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var json = await me.Content.ReadAsStringAsync();
        Assert.Contains("user@example.test", json);
        Assert.DoesNotContain("PasswordHash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SecurityStamp", json, StringComparison.OrdinalIgnoreCase);
        using var logout = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout") { Headers = { { "X-XSRF-TOKEN", await CsrfAsync(client) } } });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var afterLogout = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
        using var invalidClient = _factory.CreateClient();
        using var invalid = await invalidClient.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "user@example.test", password = "wrong" }, await CsrfAsync(invalidClient)));
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
    }

    [Fact]
    public async Task IdentityCookieIsSecureForHttpsRequests()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "user@example.test", password = "User!Password234" }, await CsrfAsync(client)));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith("JobPilot.Auth=", StringComparison.Ordinal));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AdminOnlyInvitationAndOneTimeRegistrationKeepOnlyVerifier()
    {
        using var anonymous = _factory.CreateClient();
        using var anonCreate = await anonymous.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(anonymous)));
        Assert.Equal(HttpStatusCode.Unauthorized, anonCreate.StatusCode);

        await LoginAsync(_user, "user@example.test", "User!Password234");
        using var userCreate = await _user.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_user)));
        Assert.Equal(HttpStatusCode.Forbidden, userCreate.StatusCode);

        await LoginAsync(_admin, "admin@example.test", "Admin!Password234");
        using var issued = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        var invitation = await issued.Content.ReadFromJsonAsync<InvitationResponse>();
        Assert.False(string.IsNullOrWhiteSpace(invitation?.Code));
        Assert.True(invitation!.Id > 0);
        Assert.Equal(43, invitation!.Code.Length);
        Assert.Equal($"/api/v1/invitations/{invitation.Id}", issued.Headers.Location?.OriginalString);

        using var userRevoke = await _user.SendAsync(JsonRequest(HttpMethod.Delete, $"/api/v1/invitations/{invitation!.Id}", new { }, await CsrfAsync(_user)));
        Assert.Equal(HttpStatusCode.Forbidden, userRevoke.StatusCode);

        await using (var db = new JobPilotDbContext(IntegrationDatabase.Options(_connectionString)))
        {
            var stored = await db.Invitations.SingleAsync();
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(invitation!.Code)));
            Assert.Equal(hash, stored.CodeHash);
            Assert.NotEqual(invitation.Code, stored.CodeHash);
        }

        using var registrant = _factory.CreateClient();
        using var duplicateEmail = await registrant.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/register", new { email = "user@example.test", password = "New!Password234", invitationCode = invitation!.Code }, await CsrfAsync(registrant)));
        Assert.Equal(HttpStatusCode.BadRequest, duplicateEmail.StatusCode);
        using var register = await registrant.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/register", new { email = "new@example.test", password = "New!Password234", invitationCode = invitation!.Code, role = "Admin" }, await CsrfAsync(registrant)));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        using var redeemedRevoke = await _admin.SendAsync(JsonRequest(HttpMethod.Delete, $"/api/v1/invitations/{invitation.Id}", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.NotFound, redeemedRevoke.StatusCode);
        using var replayClient = _factory.CreateClient();
        using var replay = await replayClient.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/register", new { email = "again@example.test", password = "New!Password234", invitationCode = invitation.Code }, await CsrfAsync(replayClient)));
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        using var login = _factory.CreateClient();
        await LoginAsync(login, "new@example.test", "New!Password234");
        using var me = await login.GetAsync("/api/v1/auth/me");
        var body = await me.Content.ReadAsStringAsync();
        Assert.Contains("User", body);
        Assert.DoesNotContain("Admin", body);
        var logs = string.Join("\n", _capturedLogs);
        Assert.False(logs.Contains(invitation.Code, StringComparison.Ordinal));
        Assert.False(logs.Contains("Admin!Password234", StringComparison.Ordinal));
        Assert.False(logs.Contains("User!Password234", StringComparison.Ordinal));
        Assert.False(logs.Contains("New!Password234", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StateChangingRequestsRequireCsrfAndCorsAllowsOnlyConfiguredOrigin()
    {
        using var client = _factory.CreateClient();
        using var missingToken = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "user@example.test", password = "User!Password234" });
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);

        using var allowed = new HttpRequestMessage(HttpMethod.Get, "/api/v1/security/csrf-token");
        allowed.Headers.Add("Origin", "http://localhost:5173");
        using var allowedResponse = await client.SendAsync(allowed);
        Assert.Equal("http://localhost:5173", Assert.Single(allowedResponse.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains("true", allowedResponse.Headers.GetValues("Access-Control-Allow-Credentials"));

        using var rejected = new HttpRequestMessage(HttpMethod.Get, "/api/v1/security/csrf-token");
        rejected.Headers.Add("Origin", "https://untrusted.example");
        using var rejectedResponse = await client.SendAsync(rejected);
        Assert.False(rejectedResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task AdminCanRevokeInvitationAndExpiredInvitationCannotRegister()
    {
        await LoginAsync(_admin, "admin@example.test", "Admin!Password234");
        using var issued = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        var invitation = await issued.Content.ReadFromJsonAsync<InvitationResponse>();
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        using var revoke = await _admin.SendAsync(JsonRequest(HttpMethod.Delete, $"/api/v1/invitations/{invitation!.Id}", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using var duplicateRevoke = await _admin.SendAsync(JsonRequest(HttpMethod.Delete, $"/api/v1/invitations/{invitation.Id}", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.NotFound, duplicateRevoke.StatusCode);
        using var revokedTry = await RegisterAsync("revoked@example.test", invitation!.Code);
        Assert.Equal(HttpStatusCode.BadRequest, revokedTry.StatusCode);

        string expiredCode;
        using (var scope = _factory.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await manager.FindByEmailAsync("admin@example.test");
            expiredCode = "expired-invitation-code";
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            db.Invitations.Add(new Invitation
            {
                CodeHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expiredCode))),
                CreatedByUserId = admin!.Id,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-8),
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }
        long expiredInvitationId;
        await using (var db = NewDbContext())
            expiredInvitationId = await db.Invitations.Where(item => item.CodeHash == Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expiredCode)))).Select(item => item.Id).SingleAsync();
        using var expiredRevoke = await _admin.SendAsync(JsonRequest(HttpMethod.Delete, $"/api/v1/invitations/{expiredInvitationId}", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.NotFound, expiredRevoke.StatusCode);
        using var expiredTry = await RegisterAsync("expired@example.test", expiredCode);
        Assert.Equal(HttpStatusCode.BadRequest, expiredTry.StatusCode);
        Assert.Contains("invalid or unavailable", await expiredTry.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CapacityCountsUsersAndOutstandingInvitations()
    {
        await LoginAsync(_admin, "admin@example.test", "Admin!Password234");
        using var first = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        using var second = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        using var full = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);

        var firstInvitation = await first.Content.ReadFromJsonAsync<InvitationResponse>();
        using var registration = await RegisterAsync("capacity-user@example.test", firstInvitation!.Code);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        using var stillFull = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.Conflict, stillFull.StatusCode);
    }

    [Fact]
    public async Task ConcurrentRedemptionCreatesAtMostOneAccount()
    {
        await LoginAsync(_admin, "admin@example.test", "Admin!Password234");
        using var issued = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        var invitation = await issued.Content.ReadFromJsonAsync<InvitationResponse>();
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        using var client1 = _factory.CreateClient();
        using var client2 = _factory.CreateClient();
        var token1 = await CsrfAsync(client1);
        var token2 = await CsrfAsync(client2);
        var attempt1 = RegisterWithTokenAsync(client1, "race-one@example.test", invitation!.Code, token1);
        var attempt2 = RegisterWithTokenAsync(client2, "race-two@example.test", invitation.Code, token2);
        var responses = await Task.WhenAll(attempt1, attempt2);
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
            Assert.All(responses, response => Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.BadRequest }));
            await using var db = NewDbContext();
            Assert.Equal(1, await db.Users.CountAsync(user => user.Email == "race-one@example.test" || user.Email == "race-two@example.test"));
            Assert.Equal(1, await db.Invitations.CountAsync(item => item.CodeHash == Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(invitation.Code))) && item.RedeemedAt != null));
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }
    }

    [Fact]
    public async Task RegistrationRoleAssignmentFailureRollsBackAccountAndInvitationConsumption()
    {
        await LoginAsync(_admin, "admin@example.test", "Admin!Password234");
        using var issued = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        var invitation = await issued.Content.ReadFromJsonAsync<InvitationResponse>();
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userRole = await roles.FindByNameAsync(RoleNames.User);
            userRole!.Name = "UnavailableUser";
            Assert.True((await roles.UpdateAsync(userRole)).Succeeded);
        }

        using var client = _factory.CreateClient();
        using var failed = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/register", new { email = "rollback@example.test", password = "New!Password234", invitationCode = invitation!.Code }, await CsrfAsync(client)));
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        await using (var db = NewDbContext())
        {
            Assert.False(await db.Users.AnyAsync(user => user.Email == "rollback@example.test"));
            Assert.Null((await db.Invitations.SingleAsync()).RedeemedAt);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userRole = await roles.FindByNameAsync("UnavailableUser");
            userRole!.Name = RoleNames.User;
            Assert.True((await roles.UpdateAsync(userRole)).Succeeded);
        }
        using var retryClient = _factory.CreateClient();
        using var retry = await retryClient.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/register", new { email = "rollback@example.test", password = "New!Password234", invitationCode = invitation.Code }, await CsrfAsync(retryClient)));
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
    }

    [Fact]
    public async Task InvitationReadEndpointsReturnSafeMetadataAndAccurateCapacity()
    {
        using var anonymous = _factory.CreateClient();
        foreach (var path in new[] { "/api/v1/invitations", "/api/v1/invitations/capacity", "/api/v1/invitations/1" })
        {
            using var response = await anonymous.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        await LoginAsync(_user, "user@example.test", "User!Password234");
        foreach (var path in new[] { "/api/v1/invitations", "/api/v1/invitations/capacity", "/api/v1/invitations/1" })
        {
            using var response = await _user.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
        await LoginAsync(_admin, "admin@example.test", "Admin!Password234");
        using var issued = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        var invitation = await issued.Content.ReadFromJsonAsync<InvitationResponse>();
        var codeHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(invitation!.Code)));
        using var revokedIssue = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        var revokedInvitation = await revokedIssue.Content.ReadFromJsonAsync<InvitationResponse>();
        using var revoke = await _admin.SendAsync(JsonRequest(HttpMethod.Delete, $"/api/v1/invitations/{revokedInvitation!.Id}", new { }, await CsrfAsync(_admin)));
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        const string expiredCode = "read-endpoint-expired-code";
        using (var scope = _factory.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await manager.FindByEmailAsync("admin@example.test");
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            db.Invitations.Add(new Invitation
            {
                CodeHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expiredCode))),
                CreatedByUserId = admin!.Id,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-8),
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }
        long expiredId;
        await using (var db = NewDbContext())
            expiredId = await db.Invitations.Where(item => item.CodeHash == Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expiredCode)))).Select(item => item.Id).SingleAsync();

        using var capacityResponse = await _admin.GetAsync("/api/v1/invitations/capacity");
        Assert.Equal(HttpStatusCode.OK, capacityResponse.StatusCode);
        using var capacity = JsonDocument.Parse(await capacityResponse.Content.ReadAsStringAsync());
        Assert.Equal(3, capacity.RootElement.GetProperty("maxUsers").GetInt32());
        Assert.Equal(1, capacity.RootElement.GetProperty("activeUsers").GetInt32());
        Assert.Equal(1, capacity.RootElement.GetProperty("reservedInvitations").GetInt32());
        Assert.Equal(1, capacity.RootElement.GetProperty("remainingSlots").GetInt32());

        using var listResponse = await _admin.GetAsync("/api/v1/invitations?page=1&pageSize=25");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listBody = await listResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(invitation!.Code, listBody, StringComparison.Ordinal);
        Assert.DoesNotContain(codeHash, listBody, StringComparison.Ordinal);
        Assert.DoesNotContain("codeHash", listBody, StringComparison.OrdinalIgnoreCase);
        using var list = JsonDocument.Parse(listBody);
        var items = list.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal("unused", items.Single(item => item.GetProperty("id").GetInt64() == invitation!.Id).GetProperty("status").GetString());
        Assert.Equal("revoked", items.Single(item => item.GetProperty("id").GetInt64() == revokedInvitation!.Id).GetProperty("status").GetString());
        Assert.Equal("expired", items.Single(item => item.GetProperty("id").GetInt64() == expiredId).GetProperty("status").GetString());

        using var detailResponse = await _admin.GetAsync($"/api/v1/invitations/{invitation!.Id}");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detailBody = await detailResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(invitation!.Code, detailBody, StringComparison.Ordinal);
        Assert.DoesNotContain(codeHash, detailBody, StringComparison.Ordinal);
        Assert.DoesNotContain("codeHash", detailBody, StringComparison.OrdinalIgnoreCase);
        using var detail = JsonDocument.Parse(detailBody);
        Assert.Equal("unused", detail.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task ConcurrentInvitationIssuanceCannotReserveBeyondLastSlot()
    {
        using var admin1 = _factory.CreateClient();
        using var admin2 = _factory.CreateClient();
        await LoginAsync(admin1, "admin@example.test", "Admin!Password234");
        await LoginAsync(admin2, "admin@example.test", "Admin!Password234");
        using var seed = await admin1.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(admin1)));
        Assert.Equal(HttpStatusCode.Created, seed.StatusCode);

        var attempt1 = admin1.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(admin1)));
        var attempt2 = admin2.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(admin2)));
        var responses = await Task.WhenAll(attempt1, attempt2);
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
            using var capacity = await admin1.GetAsync("/api/v1/invitations/capacity");
            using var json = JsonDocument.Parse(await capacity.Content.ReadAsStringAsync());
            Assert.Equal(3, json.RootElement.GetProperty("activeUsers").GetInt32() + json.RootElement.GetProperty("reservedInvitations").GetInt32());
            Assert.Equal(0, json.RootElement.GetProperty("remainingSlots").GetInt32());
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }

    [Fact]
    public async Task ConcurrentRedemptionOfCapacityReservationsDoesNotExceedMaximum()
    {
        await LoginAsync(_admin, "admin@example.test", "Admin!Password234");
        using var first = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        using var second = await _admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(_admin)));
        var invitation1 = await first.Content.ReadFromJsonAsync<InvitationResponse>();
        var invitation2 = await second.Content.ReadFromJsonAsync<InvitationResponse>();
        using var client1 = _factory.CreateClient();
        using var client2 = _factory.CreateClient();
        var responseTasks = new[]
        {
            RegisterWithTokenAsync(client1, "capacity-one@example.test", invitation1!.Code, await CsrfAsync(client1)),
            RegisterWithTokenAsync(client2, "capacity-two@example.test", invitation2!.Code, await CsrfAsync(client2))
        };
        var responses = await Task.WhenAll(responseTasks);
        try
        {
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
            using var capacity = await _admin.GetAsync("/api/v1/invitations/capacity");
            using var json = JsonDocument.Parse(await capacity.Content.ReadAsStringAsync());
            Assert.Equal(3, json.RootElement.GetProperty("activeUsers").GetInt32());
            Assert.Equal(0, json.RootElement.GetProperty("reservedInvitations").GetInt32());
            Assert.Equal(0, json.RootElement.GetProperty("remainingSlots").GetInt32());
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }

    [Fact]
    public async Task ConcurrentIssuanceAndRedemptionRemainWithinCapacity()
    {
        using var admin = _factory.CreateClient();
        await LoginAsync(admin, "admin@example.test", "Admin!Password234");
        using var issued = await admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(admin)));
        var invitation = await issued.Content.ReadFromJsonAsync<InvitationResponse>();
        using var registrant = _factory.CreateClient();
        var redeem = RegisterWithTokenAsync(registrant, "race-capacity@example.test", invitation!.Code, await CsrfAsync(registrant));
        var issue = admin.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/invitations", new { }, await CsrfAsync(admin)));
        using var redemptionResponse = await redeem;
        using var issueResponse = await issue;
        Assert.Equal(HttpStatusCode.Created, redemptionResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, issueResponse.StatusCode);
        using var capacity = await admin.GetAsync("/api/v1/invitations/capacity");
        using var json = JsonDocument.Parse(await capacity.Content.ReadAsStringAsync());
        Assert.Equal(2, json.RootElement.GetProperty("activeUsers").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("reservedInvitations").GetInt32());
        Assert.Equal(0, json.RootElement.GetProperty("remainingSlots").GetInt32());
    }
    [Fact]
    public async Task InvitationListIsOrderedByCreatedAtThenIdDescendingAndPaginatedInDatabase()
    {
        // DB-001 regression: ordering by a DateTimeOffset previously failed SQLite query translation (HTTP 500).
        var baseline = new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
        // PostgreSQL timestamptz stores microseconds. SQLite stores 100 ns ticks.
        var nextInstant = baseline.AddTicks(IntegrationDatabase.Postgres ? 10 : 1);
        var createdAt = new[]
        {
            baseline.AddHours(-3),
            new DateTimeOffset(2026, 11, 19, 20, 0, 0, TimeSpan.FromHours(8)), // 12:00 UTC, ties with the next row
            baseline,
            nextInstant,
            new DateTimeOffset(2026, 11, 19, 6, 0, 0, TimeSpan.FromHours(-5)), // 11:00 UTC
        };
        var ids = new List<long>();
        using (var scope = _factory.Services.CreateScope())
        {
            var admin = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync("admin@example.test");
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            foreach (var (value, index) in createdAt.Select((value, index) => (value, index)))
            {
                var invitation = new Invitation { CodeHash = $"ordering-{index}", CreatedByUserId = admin!.Id, CreatedAt = value, ExpiresAt = baseline.AddDays(7) };
                db.Invitations.Add(invitation);
                await db.SaveChangesAsync();
                ids.Add(invitation.Id);
            }
        }
        long[] expected = [ids[3], ids[2], ids[1], ids[4], ids[0]];

        await LoginAsync(_admin, "admin@example.test", "Admin!Password234");
        var actual = new List<long>();
        for (var page = 1; page <= 3; page++)
        {
            using var response = await _admin.GetAsync($"/api/v1/invitations?page={page}&pageSize=2");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(5, body.RootElement.GetProperty("totalCount").GetInt32());
            var items = body.RootElement.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(page < 3 ? 2 : 1, items.Length);
            actual.AddRange(items.Select(item => item.GetProperty("id").GetInt64()));
        }
        Assert.Equal(expected, actual);

        using var first = await _admin.GetAsync($"/api/v1/invitations/{ids[3]}");
        using var detail = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        Assert.Equal(nextInstant, detail.RootElement.GetProperty("createdAt").GetDateTimeOffset());
    }

    private async Task<HttpResponseMessage> RegisterAsync(string email, string code)
    {
        using var client = _factory.CreateClient();
        return await RegisterWithTokenAsync(client, email, code, await CsrfAsync(client));
    }

    private static Task<HttpResponseMessage> RegisterWithTokenAsync(HttpClient client, string email, string code, string token) =>
        client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/register", new { email, password = "New!Password234", invitationCode = code }, token));

    private JobPilotDbContext NewDbContext() => new(IntegrationDatabase.Options(_connectionString));

    [Fact]
    public async Task RoleProvisioningIsIdempotent()
    {
        using var scope = _factory.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await RoleProvisioner.EnsureRolesAsync(roles);
        await RoleProvisioner.EnsureRolesAsync(roles);
        Assert.Equal(new[] { RoleNames.Admin, RoleNames.User }, await roles.Roles.OrderBy(role => role.Name).Select(role => role.Name).ToArrayAsync());
    }

    [Fact]
    public async Task DevelopmentOpenApiListsImplementedContractsAndCookieSecurity()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/invitations/capacity", out var capacity));
        Assert.True(capacity.GetProperty("get").GetProperty("responses").TryGetProperty("200", out _));
        Assert.True(paths.GetProperty("/api/v1/invitations").TryGetProperty("get", out _));
        Assert.True(paths.GetProperty("/api/v1/invitations/{id}").TryGetProperty("get", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/register", out var registration));
        var registerPost = registration.GetProperty("post");
        Assert.True(registerPost.GetProperty("responses").TryGetProperty("201", out _));
        Assert.Contains(registerPost.GetProperty("parameters").EnumerateArray(), parameter => parameter.GetProperty("name").GetString() == "X-XSRF-TOKEN");
        Assert.True(paths.TryGetProperty("/api/v1/invitations", out var invitations));
        Assert.True(invitations.GetProperty("post").GetProperty("responses").TryGetProperty("409", out _));
        var login = paths.GetProperty("/api/v1/auth/login").GetProperty("post");
        Assert.True(login.GetProperty("responses").TryGetProperty("429", out _));
        var me = paths.GetProperty("/api/v1/auth/me").GetProperty("get");
        Assert.Contains(me.GetProperty("security").EnumerateArray(), requirement => requirement.TryGetProperty("CookieAuth", out _));
        var schemes = document.RootElement.GetProperty("components").GetProperty("securitySchemes");
        Assert.Equal("JobPilot.Auth", schemes.GetProperty("CookieAuth").GetProperty("name").GetString());
    }

    [Fact]
    public void AdminCommandsRejectPasswordArgumentsInAnySupportedFlagForm()
    {
        Assert.True(Program.HasPasswordArgument(["--password", "value"]));
        Assert.True(Program.HasPasswordArgument(["--password=value"]));
        Assert.True(Program.HasPasswordArgument(["--PASSWORD=value"]));
        Assert.False(Program.HasPasswordArgument(["--email", "admin@example.test"]));
    }

    [Fact]
    public async Task BootstrapRequiresTwelveCharactersAndMatchingConfirmationThenCreatesOnlyOneAdmin()
    {
        await RemoveAllUsersAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var bootstrap = scope.ServiceProvider.GetRequiredService<AdminBootstrapService>();
            var shortPassword = await bootstrap.CreateFirstAdminAsync("first-admin@example.test", "short!", "short!");
            var mismatch = await bootstrap.CreateFirstAdminAsync("first-admin@example.test", "LongEnough!Password12", "Different!Password12");
            var identityRejected = await bootstrap.CreateFirstAdminAsync("first-admin@example.test", "longpassword", "longpassword");
            Assert.False(shortPassword.Succeeded);
            Assert.NotEqual(0, shortPassword.ExitCode);
            Assert.False(mismatch.Succeeded);
            Assert.False(identityRejected.Succeeded);
            Assert.DoesNotContain("LongEnough!Password12", mismatch.Message, StringComparison.Ordinal);
            Assert.NotEqual(0, mismatch.ExitCode);
            Assert.False(await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Users.AnyAsync());
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var bootstrap = scope.ServiceProvider.GetRequiredService<AdminBootstrapService>();
            var result = await bootstrap.CreateFirstAdminAsync("first-admin@example.test", "LongEnough!Password12", "LongEnough!Password12");
            Assert.True(result.Succeeded);
            Assert.Equal(0, result.ExitCode);
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var bootstrap = scope.ServiceProvider.GetRequiredService<AdminBootstrapService>();
            var second = await bootstrap.CreateFirstAdminAsync("second-admin@example.test", "LongEnough!Password12", "LongEnough!Password12");
            Assert.False(second.Succeeded);
            Assert.NotEqual(0, second.ExitCode);
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.Single(await users.GetUsersInRoleAsync(RoleNames.Admin));
        }
    }

    [Fact]
    public async Task ConcurrentBootstrapCreatesAtMostOneInitialAdmin()
    {
        await RemoveAllUsersAsync();
        async Task<AdminCommandResult> AttemptAsync()
        {
            using var scope = _factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<AdminBootstrapService>()
                .CreateFirstAdminAsync("first-admin@example.test", "LongEnough!Password12", "LongEnough!Password12");
        }

        var results = await Task.WhenAll(AttemptAsync(), AttemptAsync());
        Assert.Single(results, result => result.Succeeded);
        using var verification = _factory.Services.CreateScope();
        var users = verification.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Single(await users.GetUsersInRoleAsync(RoleNames.Admin));
    }

    [Fact]
    public async Task BootstrapRoleProvisioningFailureReturnsSafeFailureWithoutCreatingAdmin()
    {
        await RemoveAllUsersAsync();
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in roleManager.Roles.ToArray())
            Assert.True((await roleManager.DeleteAsync(role)).Succeeded);

        var failingRoleManager = new RoleManager<IdentityRole>(
            scope.ServiceProvider.GetRequiredService<IRoleStore<IdentityRole>>(),
            [new RejectRoleValidator()],
            scope.ServiceProvider.GetRequiredService<ILookupNormalizer>(),
            scope.ServiceProvider.GetRequiredService<IdentityErrorDescriber>(),
            scope.ServiceProvider.GetRequiredService<ILogger<RoleManager<IdentityRole>>>());
        var bootstrap = new AdminBootstrapService(
            scope.ServiceProvider.GetRequiredService<JobPilotDbContext>(),
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            failingRoleManager);

        var result = await bootstrap.CreateFirstAdminAsync("first-admin@example.test", "LongEnough!Password12", "LongEnough!Password12");

        Assert.False(result.Succeeded);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain("LongEnough!Password12", result.Message, StringComparison.Ordinal);
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().GetUsersInRoleAsync(RoleNames.Admin));
    }

    [Fact]
    public async Task AdminRecoveryRequiresAnExistingAdminAndResetsIdentityPasswordAndStamp()
    {
        using var scope = _factory.Services.CreateScope();
        var recovery = scope.ServiceProvider.GetRequiredService<AdminRecoveryService>();
        var unknown = await recovery.ResetAdminPasswordAsync("missing@example.test", "LongEnough!Password12", "LongEnough!Password12");
        var userAccount = await recovery.ResetAdminPasswordAsync("user@example.test", "LongEnough!Password12", "LongEnough!Password12");
        var mismatch = await recovery.ResetAdminPasswordAsync("admin@example.test", "LongEnough!Password12", "OtherLong!Password12");
        var shortPassword = await recovery.ResetAdminPasswordAsync("admin@example.test", "short!", "short!");
        var identityRejected = await recovery.ResetAdminPasswordAsync("admin@example.test", "longpassword", "longpassword");
        Assert.False(unknown.Succeeded);
        Assert.False(userAccount.Succeeded);
        Assert.False(mismatch.Succeeded);
        Assert.False(shortPassword.Succeeded);
        Assert.False(identityRejected.Succeeded);
        Assert.DoesNotContain("NewAdmin!Password123", mismatch.Message, StringComparison.Ordinal);

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await users.FindByEmailAsync("admin@example.test");
        var oldStamp = admin!.SecurityStamp;
        for (var i = 0; i < 5; i++) await users.AccessFailedAsync(admin);
        Assert.True(await users.IsLockedOutAsync(admin));
        var result = await recovery.ResetAdminPasswordAsync("admin@example.test", "NewAdmin!Password123", "NewAdmin!Password123");
        Assert.True(result.Succeeded);
        admin = await users.FindByEmailAsync("admin@example.test");
        Assert.NotEqual(oldStamp, admin!.SecurityStamp);
        Assert.False(await users.IsLockedOutAsync(admin));
        Assert.True(await users.CheckPasswordAsync(admin, "NewAdmin!Password123"));
        Assert.False(await users.CheckPasswordAsync(admin, "Admin!Password234"));
    }

    [Fact]
    public async Task AdminRecoveryInvalidatesPreviouslyIssuedCookieAtNextStampValidation()
    {
        using var client = _factory.CreateClient();
        await LoginAsync(client, "admin@example.test", "Admin!Password234");
        using var beforeRecovery = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, beforeRecovery.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var recovery = scope.ServiceProvider.GetRequiredService<AdminRecoveryService>();
            var result = await recovery.ResetAdminPasswordAsync("admin@example.test", "NewAdmin!Password123", "NewAdmin!Password123");
            Assert.True(result.Succeeded);
        }

        using var afterRecovery = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterRecovery.StatusCode);
    }

    [Fact]
    public async Task LoginUsesGenericFailureForUnknownEmailAndLimitsOnlyLoginRequests()
    {
        using var client = _factory.CreateClient();
        var csrf = await CsrfAsync(client);
        using var knownFailure = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "user@example.test", password = "Wrong!Password234" }, csrf));
        using var unknownFailure = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "unknown@example.test", password = "Wrong!Password234" }, csrf));
        Assert.Equal(HttpStatusCode.Unauthorized, knownFailure.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownFailure.StatusCode);
        using var knownBody = JsonDocument.Parse(await knownFailure.Content.ReadAsStringAsync());
        using var unknownBody = JsonDocument.Parse(await unknownFailure.Content.ReadAsStringAsync());
        Assert.Equal(knownBody.RootElement.GetProperty("title").GetString(), unknownBody.RootElement.GetProperty("title").GetString());

        for (var requestNumber = 0; requestNumber < 18; requestNumber++)
        {
            using var response = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "unknown@example.test", password = "Wrong!Password234" }, csrf));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        using var health = await client.GetAsync("/api/v1/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        using var limited = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "unknown@example.test", password = "Wrong!Password234" }, csrf));
        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        Assert.DoesNotContain("Wrong!Password234", string.Join("\n", _capturedLogs), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IdentityLockoutStillAppliesAfterRepeatedInvalidPasswords()
    {
        using var client = _factory.CreateClient();
        var csrf = await CsrfAsync(client);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "user@example.test", password = "Wrong!Password234" }, csrf));
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }
        using var lockedOut = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "user@example.test", password = "User!Password234" }, csrf));
        Assert.Equal(HttpStatusCode.Unauthorized, lockedOut.StatusCode);
    }

    [Fact]
    public async Task RepeatedInvalidAdminPasswordsDoNotLockTheOnlyAdminAccount()
    {
        using var client = _factory.CreateClient();
        var csrf = await CsrfAsync(client);
        for (var attempt = 0; attempt < 8; attempt++)
        {
            using var failed = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "admin@example.test", password = "Wrong!Password234" }, csrf));
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }
        using var successful = await client.SendAsync(JsonRequest(HttpMethod.Post, "/api/v1/auth/login", new { email = "admin@example.test", password = "Admin!Password234" }, csrf));
        Assert.Equal(HttpStatusCode.NoContent, successful.StatusCode);
    }

    private async Task RemoveAllUsersAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var user in users.Users.ToArray())
            Assert.True((await users.DeleteAsync(user)).Succeeded);
    }

    private sealed record CsrfResponse(string RequestToken);
    private sealed record InvitationResponse(long Id, string Code, DateTimeOffset ExpiresAt);

    private sealed class RejectRoleValidator : IRoleValidator<IdentityRole>
    {
        public Task<IdentityResult> ValidateAsync(RoleManager<IdentityRole> manager, IdentityRole role) =>
            Task.FromResult(IdentityResult.Failed(new IdentityError { Description = "Role provisioning rejected by test." }));
    }

    private sealed class RecordingLoggerProvider(ConcurrentQueue<string> messages) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new RecordingLogger(messages);
        public void Dispose() { }
    }

    private sealed class RecordingLogger(ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            messages.Enqueue(formatter(state, exception));
            if (exception is not null) messages.Enqueue(exception.ToString());
        }
    }
}
