using System.Net.Http.Json;
using System.Text.Json;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static JobPilot.Tests.ExplorerFixture;

namespace JobPilot.Tests;

public sealed class PersonalJobTests : IAsyncLifetime
{
    private readonly ExplorerFixture fixture = new();
    private HttpClient User => fixture.User;
    private const string Root = "/api/v1/my-jobs";
    private const string Jobs = "/api/v1/jobs";
    private static string PathFor(int n) => Root + "/" + Id(n);
    private static readonly string Job = PathFor(1);

    public async Task InitializeAsync()
    {
        await fixture.InitializeAsync();
        await Token(User);
    }

    public Task DisposeAsync() => fixture.DisposeAsync();

    private static async Task Token(HttpClient c)
    {
        var response = await c.GetFromJsonAsync<JsonElement>("/api/v1/security/csrf-token");
        c.DefaultRequestHeaders.Add("X-XSRF-TOKEN", response.GetProperty("requestToken").GetString());
    }

    private static async Task<JsonElement> Send(HttpClient client, string path, string method = "GET", object? body = null, int code = 200)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();
        Assert.True(code == (int)response.StatusCode, $"{method} {path} expected {code}, got {response.StatusCode}: {json[..Math.Min(600, json.Length)]}");
        if (code == 200 && path.StartsWith("/api/v1/"))
        {
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.True(response.Headers.CacheControl?.Private);
        }
        return code is 200 or 201 ? JsonSerializer.Deserialize<JsonElement>(json) : default;
    }

    private Task<JsonElement> Put(string suffix, object? value = null, int code = 204) => Send(User, Job + suffix, "PUT", value, code);
    private Task<JsonElement> Status(string status, int code = 204) => Send(User, Job + "/application/status", "PATCH", new { status }, code);
    private async Task<int> Total(string url) => (await Send(User, url)).GetProperty("pagination").GetProperty("totalItems").GetInt32();
    private static object Round(string status = "Scheduled", string at = "2026-12-15T08:00:00+08:00") =>
        new { scheduledAt = at, interviewType = "Video", status, locationOrMeetingLink = "https://meeting.invalid/?a=2", notes = "private round" };

    [Fact]
    public async Task Authorization_and_ownership_chain()
    {
        using var anonymous = fixture.Factory.CreateClient();
        await Send(anonymous, Root, code: 401);
        await Send(anonymous, Job + "/saved", "PUT", code: 401);
        using var admin = await fixture.Login(RoleNames.Admin);
        await Send(admin, Job + "/saved", "PUT", code: 400);
        admin.DefaultRequestHeaders.Add("X-XSRF-TOKEN", "bad");
        await Send(admin, Job + "/application", "PUT", code: 400);
        admin.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
        await Token(admin);
        using var scope = fixture.Factory.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var account = new ApplicationUser { UserName = "second@example.test", Email = "second@example.test", EmailConfirmed = true };
        Assert.True((await manager.CreateAsync(account, "Test!Password234")).Succeeded);
        Assert.True((await manager.AddToRoleAsync(account, RoleNames.User)).Succeeded);
        using var second = await fixture.Login("second");
        await Token(second);
        await Put("/notes", new { personalNotes = "private memo" });
        await Put("/application");
        await Status("Offered");
        var id = (await Send(User, Job + "/interviews", "POST", Round(), 201)).GetProperty("id").GetGuid();
        foreach (var client in new[] { admin, second })
        {
            foreach (var suffix in new[] { "", "/interviews", "/application/history" })
                await Send(client, Job + suffix, code: 404);
            await Send(client, Job + "/application/status", "PATCH", new { status = "Accepted" }, 404);
            await Send(client, Job + "/interviews", "POST", Round(), 404);
            Assert.Equal(0, (await Send(client, Root + "/summary")).GetProperty("submitted").GetInt32());
            await Send(client, Job + "/application", "PUT", code: 204);
            await Send(client, Job + "/interviews/" + id, "PUT", Round("Cancelled"), 404);
            await Send(client, Job + "/notes", "PUT", new { userId = "forged", personalNotes = "attack" }, 400);
            Assert.Empty((await Send(client, Job + "/interviews")).EnumerateArray());
            Assert.Single((await Send(client, Job + "/application/history")).EnumerateArray());
        }
        var applicationId = (await Send(User, Job)).GetProperty("application").GetProperty("id").GetGuid();
        await Send(second, Root + "/" + applicationId + "/application/history", code: 404);
        await Send(second, Job + "/application/status", "PATCH", new { applicationId, status = "Rejected" }, 400);
        await Send(User, PathFor(999) + "/saved", "PUT", code: 404);
        await Send(User, PathFor(2) + "/application", "PUT", code: 204);
        await Send(User, PathFor(2) + "/interviews/" + id, "PUT", Round(), 404);
        var mine = await Send(User, Job);
        Assert.Equal("private memo", mine.GetProperty("personalNotes").GetString());
        Assert.Equal("Offered", mine.GetProperty("application").GetProperty("status").GetString());
        Assert.Equal("Scheduled", mine.GetProperty("interviews")[0].GetProperty("status").GetString());
        var explorer = (await Send(User, Jobs + "/" + Id(1))).ToString();
        Assert.DoesNotContain("private", explorer);
        Assert.DoesNotContain("interviews", explorer);
        Assert.DoesNotContain("history", explorer);
        Assert.DoesNotContain("personalNotes", (await Send(User, Jobs)).ToString());
        Assert.Equal(0, fixture.Outbound);
    }

    [Fact]
    public async Task Flags_and_pre_pagination_exclusion()
    {
        var before = await Send(User, Jobs + "?pageSize=1");
        var first = before.GetProperty("items")[0];
        var id = first.GetProperty("id").GetGuid();
        var path = Root + "/" + id;
        Assert.False(first.GetProperty("personal").GetProperty("hasApplication").GetBoolean());
        await Send(User, Jobs + "/" + id);
        await Send(User, path, code: 404);
        Assert.Equal(0, await Total(Root));
        await Send(User, path + "/saved", "PUT", code: 204);
        var saved = await Send(User, path);
        fixture.Now = Start.AddMinutes(1);
        await Send(User, path + "/saved", "PUT", code: 204);
        Assert.Equal(saved.ToString(), (await Send(User, path)).ToString());
        await Send(User, path + "/ignored", "PUT", code: 204);
        var ignored = await Send(User, path);
        fixture.Now = Start.AddMinutes(2);
        await Send(User, path + "/ignored", "PUT", code: 204);
        Assert.Equal(ignored.ToString(), (await Send(User, path)).ToString());
        Assert.Equal(0, await Total(Root + "?view=saved"));
        Assert.Equal(1, await Total(Root + "?view=ignored&isSaved=false&sort=ignored"));
        var filtered = await Send(User, Jobs + "?pageSize=1");
        Assert.NotEqual(id, filtered.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal(315, filtered.GetProperty("pagination").GetProperty("totalItems").GetInt32());
        Assert.Equal(316, await Total(Jobs + "?includeIgnored=true"));
        Assert.True((await Send(User, Jobs + "/" + id)).GetProperty("job").GetProperty("personal").GetProperty("isIgnored").GetBoolean());
        using var admin = await fixture.Login(RoleNames.Admin);
        await Token(admin);
        await Send(admin, path + "/saved", "PUT", code: 204);
        Assert.Equal(id, (await Send(admin, Jobs + "?pageSize=1")).GetProperty("items")[0].GetProperty("id").GetGuid());
        await Send(User, path + "/ignored", "DELETE", code: 204);
        Assert.Equal(0, await Total(Root + "?isSaved=true"));
        await Send(User, path + "/ignored", "PUT", code: 204);
        await Send(User, path + "/saved", "PUT", code: 204);
        Assert.Equal(1, await Total(Root + "?view=saved&isIgnored=false"));
        await Send(User, Jobs + "?includeIgnored=no", code: 400);
    }

    [Fact]
    public async Task Progress_notes_history_and_corrections()
    {
        await Put("/notes", new { personalNotes = "one\n<script>two</script>" });
        Assert.Equal("one\n<script>two</script>", (await Send(User, Job)).GetProperty("personalNotes").GetString());
        await Put("/notes", new { personalNotes = "updated" });
        await Put("/notes", new { personalNotes = new string('a', 10001) }, 400);
        await Put("/ignored");
        await Put("/application");
        Assert.Equal(0, await Total(Root + "?view=ignored"));
        await Put("/saved");
        fixture.Now = Start.AddDays(1);
        await Status("Interviewing");
        await Status("Interviewing");
        await Put("/application");
        await Put("/ignored", code: 409);
        var detail = await Send(User, Job);
        Assert.Equal("updated", detail.GetProperty("personalNotes").GetString());
        Assert.Equal(Start.UtcDateTime, detail.GetProperty("application").GetProperty("appliedAt").GetDateTime());
        Assert.Equal(1, await Total(Root + "?view=applications&isSaved=true&applicationStatus=Interviewing&q=C%23&sort=statusChanged"));
        var history = await Send(User, Job + "/application/history");
        Assert.Equal(2, history.GetArrayLength());
        Assert.Equal("NotApplied", history[0].GetProperty("previousStatus").GetString());
        Assert.Equal("Applied", history[1].GetProperty("previousStatus").GetString());
        Assert.Equal("Interviewing", history[1].GetProperty("newStatus").GetString());
        Assert.Equal(1, (await Send(User, Root + "/summary")).GetProperty("interviewing").GetInt32());
        await Status("NotApplied");
        await Put("/ignored", code: 409);
        await Put("/application");
        Assert.Equal(0, (await Send(User, Root + "/summary")).GetProperty("submitted").GetInt32());
        await Status("Offered");
        await Status("99", 400);
        await Put("/notes", new { personalNotes = (string?)null });
        await Send(User, Job + "/saved", "DELETE", code: 204);
        Assert.Equal(JsonValueKind.Null, (await Send(User, Job)).GetProperty("personalNotes").ValueKind);
        Assert.Equal(4, (await Send(User, Job + "/application/history")).GetArrayLength());
        Assert.Equal(1, (await Send(User, Root + "/summary")).GetProperty("offered").GetInt32());
    }

    [Fact]
    public async Task Rounds_are_independent_and_count_boundary_in_UTC()
    {
        await Put("/application");
        await Put("/saved");
        var a = await Send(User, Job + "/interviews", "POST", Round(), 201);
        var b = await Send(User, Job + "/interviews", "POST", Round(at: "2020-01-01T00:00:00Z"), 201);
        Assert.Equal("2026-12-15T00:00:00Z", a.GetProperty("scheduledAt").GetString());
        async Task<int> Upcoming() => (await Send(User, Root + "/summary")).GetProperty("upcomingInterviews").GetInt32();
        Assert.Equal(1, await Upcoming());
        await Put("/interviews/" + b.GetProperty("id"), Round(at: "2028-01-01T01:00:00Z"));
        Assert.Equal(2, await Upcoming());
        await Put("/interviews/" + b.GetProperty("id"), Round("Completed"));
        await Put("/interviews/" + a.GetProperty("id"), Round("Cancelled"));
        await Send(User, Job + "/saved", "DELETE", code: 204);
        Assert.Equal(0, await Upcoming());
        Assert.Equal(1, await Total(Root + "?view=interviews&interviewStatus=Completed&sort=interview"));
        Assert.Equal(1, await Total(Root + "?interviewStatus=Cancelled"));
        Assert.Equal(1, await Total(Root + "?applicationStatus=Applied"));
        await Status("NotApplied");
        Assert.Equal(2, (await Send(User, Job + "/interviews")).GetArrayLength());
        await Send(User, Job + "/interviews", "POST", Round(at: "2026-01-01T00:00:00"), 400);
        await Send(User, Job + "/interviews", "POST", new { status = "Scheduled", interviewType = "Phone",
            scheduledAt = "2026-01-01T00:00:00Z", locationOrMeetingLink = new string('a', 2001) }, 400);
        Assert.Equal(0, fixture.Outbound);
    }

    [Fact]
    public async Task Historical_jobs_and_stable_paging()
    {
        for (int i = 3; i <= 6; i++)
        {
            await Send(User, PathFor(i) + "/saved", "PUT", code: 204);
            await Send(User, PathFor(i) + "/application", "PUT", code: 204);
        }
        foreach (var sort in new[] { "saved", "applied", "updated", "interview" })
        {
            var states = new List<string>();
            for (var p = 1; p <= 2; p++)
            {
                var result = await Send(User, Root + $"?view=saved&sort={sort}&pageSize=2&page={p}");
                Assert.Equal(4, result.GetProperty("pagination").GetProperty("totalItems").GetInt32());
                states.AddRange(result.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("job").GetProperty("availability").GetString()!));
            }
            Assert.Equal(new[] { "Unknown", "Stale", "Expired", "Closed" }, states);
        }
        Assert.Equal(4, (await Send(User, Root + "/summary")).GetProperty("saved").GetInt32());
        foreach (var q in new[] { "page=0", "pageSize=101", "applicationStatus=Invalid", "userId=other", "view=other" })
            await Send(User, Root + "?" + q, code: 400);
    }

    [Fact]
    public async Task OpenApi_documents_every_personal_operation_and_mutation_token()
    {
        var paths = (await Send(User, "/openapi/v1.json")).GetProperty("paths").EnumerateObject()
            .Where(p => p.Name.StartsWith(Root, StringComparison.Ordinal)).ToArray();
        var operations = paths.SelectMany(p => p.Value.EnumerateObject())
            .Where(o => o.Name is "get" or "put" or "post" or "delete" or "patch").ToArray();
        Assert.Equal(14, operations.Length);
        foreach (var operation in operations)
        {
            Assert.Contains("CookieAuth", operation.Value.GetProperty("security").ToString());
            if (operation.Name != "get")
                Assert.Contains("X-XSRF-TOKEN", operation.Value.GetProperty("parameters").ToString());
        }
        Assert.Equal(0, await Total(Root));
        await Send(User, Root + "?page=abc", code: 400);
        await Put("/notes", new { }, 400);
        Assert.Equal(0, await Total(Root));
    }

    [Fact]
    public async Task Changing_global_evidence_does_not_change_personal_progress()
    {
        await Put("/saved");
        await Put("/application");
        await Status("Accepted");
        var original = (await Send(User, Job)).GetProperty("application").ToString();
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        foreach (var status in new[] { Domain.Jobs.JobSourceStatus.Expired, Domain.Jobs.JobSourceStatus.Closed })
        {
            await db.JobSourceListings.Where(x => x.JobId == Id(1)).ExecuteUpdateAsync(s => s.SetProperty(x => x.SourceStatus, status));
            var item = (await Send(User, Root)).GetProperty("items")[0];
            Assert.Equal(status.ToString(), item.GetProperty("job").GetProperty("availability").GetString());
            Assert.False(item.GetProperty("job").GetProperty("hasEligibleApplicationUrl").GetBoolean());
            Assert.Equal(original, item.GetProperty("application").ToString());
            Assert.Equal(2, (await Send(User, Job + "/application/history")).GetArrayLength());
        }
    }

    [Fact]
    public async Task Concurrent_status_edits_preserve_a_contiguous_history()
    {
        await Put("/application");
        await Task.WhenAll(new[] { "Interviewing", "Rejected", "Offered", "Screening" }
            .Select(status => Task.Run(() => Status(status))));
        var events = (await Send(User, Job + "/application/history")).EnumerateArray().ToArray();
        Assert.Equal(5, events.Length);
        for (var i = 1; i < events.Length; i++)
        {
            Assert.Equal(events[i - 1].GetProperty("newStatus").GetString(), events[i].GetProperty("previousStatus").GetString());
            Assert.True(events[i].GetProperty("changedAt").GetDateTime() > events[i - 1].GetProperty("changedAt").GetDateTime());
        }
        Assert.Equal(events[^1].GetProperty("newStatus").GetString(),
            (await Send(User, Job)).GetProperty("application").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Personal_records_survive_all_six_listing_states_without_per_row_reads()
    {
        string[] states = ["Active", "Candidate", "Unknown", "Stale", "Expired", "Closed"];
        for (int n = 1; n <= states.Length; n++)
        {
            var path = PathFor(n);
            await Send(User, path + "/saved", "PUT", code: 204);
            await Send(User, path + "/notes", "PUT", new { personalNotes = new string('n', 10000) }, 204);
            await Send(User, path + "/application", "PUT", code: 204);
            await Send(User, path + "/interviews", "POST", Round(), 201);
            var detail = await Send(User, path);
            Assert.Equal(10000, detail.GetProperty("personalNotes").GetString()!.Length);
            Assert.Equal("Applied", detail.GetProperty("application").GetProperty("status").GetString());
            Assert.Single(detail.GetProperty("interviews").EnumerateArray());
            Assert.Single((await Send(User, path + "/application/history")).EnumerateArray());
            var job = detail.GetProperty("job");
            Assert.Equal(states[n - 1], job.GetProperty("availability").GetString());
            Assert.Equal(n <= 2, job.GetProperty("hasEligibleApplicationUrl").GetBoolean());
        }
        fixture.Reads.Clear();
        await Send(User, Root + "?view=saved&pageSize=1");
        var reads = fixture.Reads.Count;
        fixture.Reads.Clear();
        Assert.Equal(6, (await Send(User, Root + "?view=saved")).GetProperty("items").GetArrayLength());
        Assert.Equal(reads, fixture.Reads.Count);
        Assert.InRange(reads, 1, 5);
    }

    [Fact]
    public async Task Concurrent_save_and_unsave_leave_one_consistent_relationship()
    {
        await Put("/notes", new { personalNotes = "retained" });
        await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(() =>
            Send(User, Job + "/saved", i % 2 == 0 ? "PUT" : "DELETE", code: 204))));
        Assert.Equal(1, await Total(Root));
        var detail = await Send(User, Job);
        Assert.Equal("retained", detail.GetProperty("personalNotes").GetString());
        Assert.Equal(detail.GetProperty("savedAt").ValueKind != JsonValueKind.Null,
            detail.GetProperty("job").GetProperty("personal").GetProperty("isSaved").GetBoolean());
    }

    [Fact]
    public async Task Racing_writes_and_history_rollback()
    {
        var requests = new[] { "/saved", "/ignored", "/application", "/application", "/ignored", "/saved" };
        var responses = await Task.WhenAll(requests.Select(s => Task.Run(() => User.PutAsync(Job + s, null))));
        for (var i = 0; i < requests.Length; i++)
        {
            if (requests[i] == "/ignored") Assert.Contains((int)responses[i].StatusCode, new[] { 204, 409 });
            else Assert.Equal(204, (int)responses[i].StatusCode);
            responses[i].Dispose();
        }
        Assert.Equal(1, await Total(Root + "?view=applications&isIgnored=false"));
        Assert.Single((await Send(User, Job + "/application/history")).EnumerateArray());
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        Assert.Equal(1, await db.UserJobs.CountAsync());
        Assert.Equal(1, await db.JobApplications.CountAsync());
        await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER fail_history BEFORE INSERT ON JobApplicationStatusHistory BEGIN SELECT RAISE(ABORT,'test'); END");
        await Status("Accepted", 500);
        Assert.Equal(1, await Total(Root + "?applicationStatus=Applied"));
        Assert.Single((await Send(User, Job + "/application/history")).EnumerateArray());
    }
}
