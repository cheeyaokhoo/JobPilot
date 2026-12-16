using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using JobPilot.Application.PersonalJobs;
using JobPilot.Domain.PersonalJobs;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.PersonalJobs;
using Microsoft.AspNetCore.Identity;

internal static class PersonalJobEndpoints
{
    internal static string Owner(this HttpRequest request) =>
        request.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>()
            .GetUserId(request.HttpContext.User) ?? throw new InvalidOperationException("Missing Identity subject.");

    public sealed record Filters(string? view, string? q, string? applicationStatus, string? interviewStatus,
        string? isSaved, string? isIgnored, string? sort, int? page, int? pageSize);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record NotesBody([property: JsonRequired] string? PersonalNotes);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record StatusBody(string? Status);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record RoundBody(string? ScheduledAt, string? InterviewType, string? Status, string? LocationOrMeetingLink, string? Notes);

    public static void MapPersonalJobs(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/my-jobs").RequireAuthorization().WithTags("My Jobs")
            .ProducesProblem(401).ProducesValidationProblem().ProducesProblem(404);
        group.MapGet("", List).WithName("ListPersonalJobs").Produces<PersonalPage>();
        group.MapGet("/summary", (PersonalJobStore store, HttpRequest r, CancellationToken ct) =>
            store.Summary(r.Owner(), ct)).WithName("PersonalJobSummary");
        var job = group.MapGroup("/{jobId:guid}");
        job.MapGet("", async (Guid jobId, PersonalJobStore store, HttpRequest r, CancellationToken ct) =>
            Read(await store.Detail(r.Owner(), jobId, ct))).WithName("PersonalJobDetail").Produces<PersonalDetail>();
        job.MapGet("/application/history", async (Guid jobId, PersonalJobStore store, HttpRequest r, CancellationToken ct) =>
            Read(await store.History(r.Owner(), jobId, ct))).WithName("ApplicationHistory").Produces<HistoryEntry[]>();
        job.MapGet("/interviews", async (Guid jobId, PersonalJobStore store, HttpRequest r, CancellationToken ct) =>
            Read(await store.Interviews(r.Owner(), jobId, ct))).WithName("ListInterviews").Produces<InterviewInfo[]>();

        void Action(string path, string verb, Operation action)
        {
            job.MapMethods(path, [verb], (Guid jobId, PersonalJobStore store, HttpRequest r, CancellationToken ct) =>
                Write(store, r, jobId, new(action), ct)).WithName(action + "PersonalJob").Produces(204).ProducesProblem(409);
        }
        Action("/saved", "PUT", Operation.Save);
        Action("/saved", "DELETE", Operation.Unsave);
        Action("/ignored", "PUT", Operation.Ignore);
        Action("/ignored", "DELETE", Operation.Restore);
        Action("/application", "PUT", Operation.Apply);
        job.MapPut("/notes", async (Guid jobId, NotesBody body, PersonalJobStore store, HttpRequest r, CancellationToken ct) =>
            Valid(body.PersonalNotes, 10000)
                ? await Write(store, r, jobId, new(Operation.Notes, Clean(body.PersonalNotes)), ct)
                : Invalid("personalNotes")).WithName("ReplacePersonalNotes").Produces(204);
        job.MapPatch("/application/status", async (Guid jobId, StatusBody body, PersonalJobStore store, HttpRequest r, CancellationToken ct) =>
            Named<ApplicationStatus>(body.Status) is { } status
                ? await Write(store, r, jobId, new(Operation.Status, Status: status), ct)
                : Invalid("status")).WithName("ChangeApplicationStatus").Produces(204);
        job.MapPost("/interviews", (Guid jobId, RoundBody body, PersonalJobStore store, HttpRequest r, CancellationToken ct) =>
            Interview(store, r, jobId, null, body, ct)).WithName("CreateInterview").Produces<InterviewInfo>(201);
        job.MapPut("/interviews/{interviewId:guid}", (Guid jobId, Guid interviewId, RoundBody body, PersonalJobStore store,
            HttpRequest r, CancellationToken ct) => Interview(store, r, jobId, interviewId, body, ct))
            .WithName("UpdateInterview").Produces(204);
    }

    private static IResult Missing() => Results.Problem(statusCode: 404, title: "Resource not found.");
    private static IResult Read<T>(T? item) where T : class => item == null ? Missing() : Results.Ok(item);
    private static IResult Invalid(string key) => Results.ValidationProblem(new Dictionary<string, string[]>
        { [key] = ["Invalid or unsupported value."] });
    private static T? Named<T>(string? value) where T : struct, Enum =>
        value != null && Enum.GetNames<T>().Contains(value, StringComparer.OrdinalIgnoreCase)
            ? Enum.Parse<T>(value, true) : null;
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
    private static bool Valid(string? value, int length) => value == null || value.Length <= length && !value.Contains('\0');

    private static async Task<IResult> List([AsParameters] Filters f, PersonalJobStore store, HttpRequest r, CancellationToken ct)
    {
        foreach (var (key, values) in r.Query)
            if (typeof(Filters).GetProperty(key) == null || values.Count != 1 || string.IsNullOrWhiteSpace(values[0]))
                return Invalid("query");
        if (f.view is not (null or "all" or "saved" or "ignored" or "applications" or "interviews")) return Invalid("view");
        if (f.sort is not (null or "updated" or "saved" or "ignored" or "applied" or "statusChanged" or "interview")) return Invalid("sort");
        if (!Valid(f.q, 200)) return Invalid("q");
        if (f.page < 1) return Invalid("page");
        if (f.pageSize is < 1 or > 100) return Invalid("pageSize");
        var status = Named<ApplicationStatus>(f.applicationStatus);
        var round = Named<InterviewStatus>(f.interviewStatus);
        if (f.applicationStatus != null && status == null) return Invalid("applicationStatus");
        if (f.interviewStatus != null && round == null) return Invalid("interviewStatus");
        if (f.isSaved != null && !bool.TryParse(f.isSaved, out _)) return Invalid("isSaved");
        if (f.isIgnored != null && !bool.TryParse(f.isIgnored, out _)) return Invalid("isIgnored");
        return Results.Ok(await store.List(r.Owner(), new(f.view ?? "all", f.q, status, round,
            f.isSaved == null ? null : bool.Parse(f.isSaved), f.isIgnored == null ? null : bool.Parse(f.isIgnored),
            f.sort ?? "updated", f.page ?? 1, f.pageSize ?? 20), ct));
    }

    private static async Task<IResult> Interview(PersonalJobStore store, HttpRequest r, Guid jobId, Guid? id,
        RoundBody body, CancellationToken ct)
    {
        if (Named<InterviewType>(body.InterviewType) is not { } type) return Invalid("interviewType");
        if (Named<InterviewStatus>(body.Status) is not { } status) return Invalid("status");
        if (!Valid(body.Notes, 10000)) return Invalid("notes");
        if (!Valid(body.LocationOrMeetingLink, 2000)) return Invalid("locationOrMeetingLink");
        if (body.ScheduledAt is not { Length: <= 33 } time ||
            !Regex.IsMatch(time, @"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})\z") ||
            !DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.None, out var scheduled))
            return Invalid("scheduledAt");
        return await Write(store, r, jobId, new(id.HasValue ? Operation.UpdateInterview : Operation.CreateInterview,
            Interview: new(scheduled.UtcDateTime, type, status, Clean(body.LocationOrMeetingLink), Clean(body.Notes)),
            InterviewId: id), ct);
    }

    private static async Task<IResult> Write(PersonalJobStore store, HttpRequest r, Guid id, Edit edit, CancellationToken ct)
    {
        var result = await store.Write(r.Owner(), id, edit, ct);
        return result.Outcome switch
        {
            Outcome.Missing => Missing(),
            Outcome.ApplicationExists => Results.Problem(statusCode: 409, title: "A tracked application cannot be ignored.",
                extensions: new Dictionary<string, object?> { ["code"] = "APPLICATION_EXISTS" }),
            _ => result.Created == null ? Results.NoContent() : Results.Json(result.Created, statusCode: 201)
        };
    }
}
