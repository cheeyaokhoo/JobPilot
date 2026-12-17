using JobPilot.Application.Commute;
using JobPilot.Infrastructure.Commute;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

internal static class CommuteEndpoints
{
    public static void MapCommute(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/commute").WithTags("Commute").RequireAuthorization()
            .ProducesProblem(401).ProducesProblem(404).ProducesProblem(503).ProducesValidationProblem();
        group.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                if (context.HttpContext.RequestServices.GetRequiredService<CommuteWorker>().Ready)
                    return await next(context);
            }
            catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested) { throw; }
            catch (Exception) { /* Never expose provider, data protection or database errors. */ }
            return Results.Problem(statusCode: 503, title: "Commute unavailable");
        });
        group.MapGet("/settings", async (Commutes service, HttpRequest r, CancellationToken ct) =>
            await service.Get(r.Owner(), ct) is { } value ? Results.Ok(value) : Results.NotFound()).Produces<Settings>();
        group.MapPut("/settings", async (SettingsInput input, Commutes service, HttpRequest r, CancellationToken ct) =>
            input.Valid ? Results.Ok(await service.Replace(r.Owner(), input, ct)) : Invalid()).Produces<Settings>();
        group.MapDelete("/settings", async (Commutes service, HttpRequest r, CancellationToken ct) =>
        {
            await service.Replace(r.Owner(), null, ct);
            return Results.NoContent();
        }).Produces(204);
        group.MapPost("/settings/validate", (Commutes service, CommuteWorker worker, HttpRequest r, CancellationToken ct) =>
            Start(null, service, worker, r, ct)).Produces<Completion>().ProducesProblem(409);
        group.MapPost("/runs", (RunInput input, Commutes service, CommuteWorker worker, HttpRequest r, CancellationToken ct) =>
            Start(input, service, worker, r, ct)).Produces<Completion>().ProducesProblem(409);
        group.MapPost("/jobs/{id:guid}/route-preview", (Guid id, Commutes service, CommuteWorker worker,
            IMaps maps, HttpRequest r, CancellationToken ct) =>
        {
            if (id == Guid.Empty || r.Query.Count != 0 ||
                r.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
                return Task.FromResult(Invalid());
            return maps.PreviewEnabled ? Start(new("Preview", id), service, worker, r, ct, preview: true)
                : Task.FromResult(Results.Problem(statusCode: 503, title: "PreviewDisabled"));
        }).RequireAuthorization(p => p.RequireRole("Admin", "User"))
          .WithName("PreviewCommuteRoute").WithSummary("Preview one morning drive. Response only, precision-5 encoded polyline.")
          .Produces<Completion>().ProducesProblem(409).ProducesProblem(403);
        group.MapGet("/runs/latest", (JobPilotDbContext db, HttpRequest r, CancellationToken ct) =>
            Read(null, db, r.Owner(), ct)).Produces<Progress>();
        group.MapGet("/runs/{id:guid}", (Guid id, JobPilotDbContext db, HttpRequest r, CancellationToken ct) =>
            Read(id, db, r.Owner(), ct)).Produces<Progress>();
        group.MapPost("/runs/{id:guid}/cancel", async (Guid id, CommuteWorker worker, JobPilotDbContext db,
            HttpRequest r, CancellationToken ct) =>
        {
            var owner = r.Owner();
            if (!await db.CommuteRuns.AnyAsync(x => x.UserId == owner && x.Id == id, ct)) return Results.NotFound();
            return await worker.Cancel(owner, id, ct) ? Results.Accepted() : Results.Problem(statusCode: 409, title: "Finished");
        }).Produces(202).ProducesProblem(409);
        group.MapGet("/jobs/{id:guid}", async (Guid id, Commutes service, HttpRequest r, CancellationToken ct) =>
            (await service.States(r.Owner(), [id], ct)).TryGetValue(id, out var state)
                ? Results.Ok(new JobState(id, state)) : Results.NotFound()).Produces<JobState>();
    }

    public sealed record JobState(Guid JobId, string State);
    private static IResult Invalid() => Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["Invalid commute input."] });

    private static async Task<IResult> Start(RunInput? input, Commutes service, CommuteWorker worker, HttpRequest r, CancellationToken ct, bool preview = false)
    {
        if (!preview && input != null && !(input.Mode == "Digest" && input.DigestId.HasValue &&
            input.DigestId != Guid.Empty && input.JobId != Guid.Empty ||
            input.DigestId == null && (input.Mode == "Single" && input.JobId.HasValue && input.JobId != Guid.Empty ||
            input.Mode == "Recommendations" && input.JobId == null))) return Invalid();
        var owner = r.Owner();
        if (input?.DigestId is Guid digestId && !await service.OwnsDigest(owner, digestId, ct)) return Results.NotFound();
        if (await service.Get(owner, ct) is not { IsEnabled: true } settings)
            return Results.Problem(statusCode: 409, title: "OriginRequired");
        if (preview && string.CompareOrdinal(settings.DepartureTime, "12:00") >= 0)
            return Results.Problem(statusCode: 409, title: "MorningRequired");
        Guid[] ids = input == null ? [] : await service.Select(owner, input.JobId, ct, input.DigestId);
        if (input != null && ids.Length == 0) return Results.Problem(statusCode: 409, title: "No eligible jobs");
        var ticket = await worker.Start(owner, settings.Version, input?.Mode ?? "Validate", ids, ct, input?.DigestId);
        if (ticket == null) return Results.Problem(statusCode: 409, title: "Busy or settings changed");
        return Results.Ok(await ticket.Reply.Task.WaitAsync(ct));
    }

    private static async Task<IResult> Read(Guid? id, JobPilotDbContext db, string owner, CancellationToken ct)
    {
        var row = await db.CommuteRuns.AsNoTracking().Where(x => x.UserId == owner && (id == null || x.Id == id))
            .OrderByDescending(x => x.RequestedAt).ThenByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        return row == null ? Results.NotFound() : Results.Ok(CommuteWorker.View(row));
    }
}
