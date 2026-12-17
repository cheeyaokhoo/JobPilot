using JobPilot.Application.Companies;
using JobPilot.Application.Explorer;
using JobPilot.Infrastructure.Companies;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

internal static class CompanyEndpoints
{
    public static void MapCompanies(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/companies/{companyId:guid}").RequireAuthorization().WithTags("Companies")
            .ProducesProblem(401).ProducesProblem(404).ProducesProblem(400);
        group.MapGet("", async (Guid companyId, ResearchWorker worker, JobPilotDbContext db, HttpRequest r, CancellationToken ct) =>
            await worker.Read(db, companyId, r.Owner(), ct) is { } view ? Results.Ok(view) : Results.NotFound()).Produces<CompanyView>();
        group.MapGet("/jobs", async (Guid companyId, int? page, int? pageSize, JobPilotDbContext db,
            IJobExplorer explorer, HttpRequest r, CancellationToken ct) =>
        {
            if (page < 1 || pageSize is < 1 or > 100) return Results.Problem(statusCode: 400, title: "InvalidPagination");
            if (!await ResearchWorker.Linked(db, companyId).AnyAsync(ct)) return Results.NotFound();
            return Results.Ok(await explorer.Browse(r.Owner(), new(null, null, null, [], [], [], ["Active", "Candidate"],
                null, null, null, [], null, null, "MYR", "Monthly", false, "latest", page ?? 1, pageSize ?? 20, companyId), false, ct));
        }).Produces<JobPage>();
        var runs = group.MapGroup("/research/runs");
        runs.MapPost("", async (Guid companyId, ResearchWorker worker, JobPilotDbContext db, HttpRequest r, CancellationToken ct) =>
            Result(await worker.Start(db, companyId, r.Owner(), ct), companyId))
            .Produces<RunView>().Produces<RunView>(202).ProducesProblem(409).ProducesProblem(429);
        runs.MapGet("/{runId:guid}", async (Guid companyId, Guid runId, JobPilotDbContext db, HttpRequest r, CancellationToken ct) =>
            await db.CompanyResearchRuns.AsNoTracking().SingleOrDefaultAsync(x => x.Id == runId && x.CompanyId == companyId, ct)
                is { } run ? Results.Ok(ResearchWorker.View(run, r.Owner())) : Results.NotFound()).Produces<RunView>();
        runs.MapPost("/{runId:guid}/cancel", async (Guid companyId, Guid runId, ResearchWorker worker,
            JobPilotDbContext db, HttpRequest r, CancellationToken ct) =>
            Result(await worker.Cancel(db, companyId, runId, r.Owner(), ct), companyId)).Produces<RunView>().ProducesProblem(409);
    }

    private static IResult Result(Admission a, Guid id) => a.Error switch
    {
        null when a.Started => Results.Accepted($"/api/v1/companies/{id}/research/runs/{a.Run!.Id}", a.Run),
        null => Results.Ok(a.Run),
        "NotFound" => Results.NotFound(),
        _ => Results.Problem(title: a.Error, statusCode: a.Error is "Capacity" or "Cooldown" ? 429 : 409)
    };
}
