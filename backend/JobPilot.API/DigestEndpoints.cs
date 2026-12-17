using JobPilot.Application.Digests;
using JobPilot.Infrastructure.Digests;

internal static class DigestEndpoints
{
    public static void MapDigest(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/daily-digest").WithTags("Daily Digest")
            .RequireAuthorization(p => p.RequireRole("Admin", "User")).ProducesProblem(401).ProducesProblem(403);
        group.MapGet("/settings", (DigestStore store, HttpRequest r, CancellationToken ct) =>
            store.Settings(r.Owner(), ct)).Produces<DigestSettings>();
        group.MapPut("/settings", (DigestInput input, DigestWorker worker, DigestStore store, HttpRequest r, CancellationToken ct) =>
            worker.Set(store, r.Owner(), input.Enabled, ct)).Produces<DigestSettings>().ProducesProblem(400);
        group.MapGet("/today", (DigestStore store, HttpRequest r, CancellationToken ct) =>
            store.Today(r.Owner(), ct)).Produces<DigestToday>();
        group.MapGet("/history", async (int? page, int? pageSize, DigestStore store, HttpRequest r, CancellationToken ct) =>
            page < 1 || pageSize is < 1 or > 100 ? Results.Problem(statusCode: 400, title: "InvalidPagination") :
                Results.Ok(await store.History(r.Owner(), page ?? 1, pageSize ?? 20, ct)))
            .Produces<DigestPage>().ProducesProblem(400);
        group.MapGet("/{digestId:guid}", async (Guid digestId, DigestStore store, HttpRequest r, CancellationToken ct) =>
            await store.Detail(r.Owner(), digestId, ct) is { } detail ? Results.Ok(detail) : Results.NotFound())
            .Produces<DigestDetail>().ProducesProblem(404);
    }
}
