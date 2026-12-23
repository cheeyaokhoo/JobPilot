using System.Text.Json;
using JobPilot.Application.Commute;
using JobPilot.Application.Discovery;
using JobPilot.Application.Explorer;
using JobPilot.Domain.Commute;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Matching;
using JobPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Commute;

public sealed class Commutes(JobPilotDbContext db, IDataProtectionProvider protection, CommuteWorker worker,
    Workplaces workplaces, IMaps maps, MatchingStore matching, IJobExplorer explorer, TimeProvider clock, ValidationDiagnostics diagnostics)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private IDataProtector Protector(string owner) => protection.CreateProtector("JobPilot.Commute.Origin.v1", owner);
    private sealed record Origin(string Address, string Kind);

    public async Task<Settings?> Get(string owner, CancellationToken ct)
    {
        var row = await db.UserCommuteSettings.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner, ct);
        if (row == null) return null;
        var origin = JsonSerializer.Deserialize<Origin>(Protector(owner).Unprotect(row.ProtectedOrigin))!;
        return new(origin.Address, origin.Kind, row.DepartureTime, "Driving", row.IsEnabled, row.Version);
    }

    public async Task<Settings?> Replace(string owner, SettingsInput? input, CancellationToken ct)
    {
        await worker.Gate.WaitAsync(ct);
        try
        {
            var row = await db.UserCommuteSettings.FindAsync([owner], ct);
            if (row == null && input == null) return null;
            if (row == null) db.UserCommuteSettings.Add(row = new() { UserId = owner, CreatedAt = Now });
            if (input == null) db.Remove(row);
            else
            {
                row.ProtectedOrigin = Protector(owner).Protect(JsonSerializer.Serialize(new Origin(input.Address.Trim(), input.Kind)));
                row.IsEnabled = input.IsEnabled;
                row.DepartureTime = input.DepartureTime;
                row.Version = Guid.NewGuid();
                row.UpdatedAt = Now;
            }
            await db.SaveChangesAsync(ct);
            if (worker.Current(owner) is { } active) await active.Stop.CancelAsync();
            return input == null ? null : await Get(owner, ct);
        }
        finally { worker.Gate.Release(); }
    }

    public async Task<Dictionary<Guid, string>> States(string owner, Guid[] ids, CancellationToken ct)
    {
        if (!worker.Ready || ids.Length == 0) return [];
        var version = await db.UserCommuteSettings.Where(x => x.UserId == owner && x.IsEnabled)
            .Select(x => (Guid?)x.Version).SingleOrDefaultAsync(ct);
        var jobs = await db.Jobs.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        var rows = await db.CommuteResults.AsNoTracking().Where(x => x.UserId == owner && ids.Contains(x.JobId))
            .ToDictionaryAsync(x => x.JobId, ct);
        var pending = worker.Current(owner);
        return jobs.ToDictionary(j => j.Id, j =>
        {
            if (j.WorkArrangement == JobWorkArrangement.Remote) return "Remote";
            if (version == null) return "OriginRequired";
            if (pending?.Version == version && !pending.Reply.Task.IsCompleted && pending.Jobs.Contains(j.Id)) return "Pending";
            if (!rows.TryGetValue(j.Id, out var row)) return "NotCalculated";
            return row.Version != version || row.Fingerprint != Workplaces.Fingerprint(j) ||
                TimeZoneInfo.ConvertTimeFromUtc(row.CheckedAt, CommutePolicy.Malaysia).Date !=
                TimeZoneInfo.ConvertTimeFromUtc(Now, CommutePolicy.Malaysia).Date ? "Stale" : row.State;
        });
    }

    public Task<bool> OwnsDigest(string owner, Guid id, CancellationToken ct) =>
        db.DailyDigests.AnyAsync(x => x.Id == id && x.UserId == owner, ct);

    public async Task<Guid[]> Select(string owner, Guid? id, CancellationToken ct, Guid? digestId = null)
    {
        if (digestId.HasValue)
        {
            var ids = await db.DailyDigests.Where(x => x.UserId == owner && x.Id == digestId)
                .SelectMany(x => x.Items).Where(i => id == null || i.JobId == id)
                .OrderBy(i => i.Rank).Select(i => i.JobId).Take(20).ToArrayAsync(ct);
            var current = await explorer.Summaries(owner, ids, clock.GetUtcNow(), ct);
            return ids.Where(i => current.TryGetValue(i, out var j) &&
                j.Availability is Availability.Active or Availability.Candidate).ToArray();
        }
        if (id is Guid key)
        {
            var rows = await explorer.Summaries(owner, [key], clock.GetUtcNow(), ct);
            return rows.TryGetValue(key, out var job) && job.Availability is Availability.Active or Availability.Candidate ? [key] : [];
        }
        return (await matching.Read(owner, null, null, null, null, 1, 20, ct)).Items.Select(x => x.Job.Id).ToArray();
    }

    private async Task<string?> Locate(Ticket ticket, Settings settings, CancellationToken ct)
    {
        if (!maps.Enabled) throw new MapsFailure("Disabled");
        return await maps.Geocode(ticket.Id, settings.Address, ct, settings.Kind);
    }

    public async Task Execute(Ticket ticket, CancellationToken ct)
    {
        diagnostics.Active = ticket.Mode == "Validate";
        try { await ExecuteCore(ticket, ct); }
        catch (Exception error) when (diagnostics.Active)
        {
            diagnostics.Error(error);
            diagnostics.Write(ticket.Id, null);
            throw;
        }
    }

    private async Task ExecuteCore(Ticket ticket, CancellationToken ct)
    {
        var run = await db.CommuteRuns.SingleAsync(x => x.Id == ticket.Id && x.CompletedAt == null, ct);
        var settings = await Get(ticket.Owner, ct);
        if (settings?.Version != ticket.Version || !settings.IsEnabled) throw new OperationCanceledException();
        if (diagnostics.Active) diagnostics.Kind = settings.Kind == "Landmark" ? "Landmark" : "Address";
        run.Status = "Running";
        await db.SaveChangesAsync(ct);
        string? validation = null;
        string[]? reasons = null;
        bool preview = ticket.Mode == "Preview";
        var output = new Dictionary<Guid, Outcome>();
        var places = new Dictionary<Guid, Workplace>();
        var jobs = await db.Jobs.AsNoTracking().Where(x => ticket.Jobs.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        foreach (var id in ticket.Jobs)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var place = await workplaces.Resolve(ticket.Id, jobs[id], ct);
                places[id] = place;
                if (place.Precision == "AreaOnly" || place.Reasons?.Contains("InsufficientWorkplaceEvidence") == true)
                    CommuteDiagnostics.Count(Failure.WorkplaceAddressMissing);
                output[id] = new(id, place.Precision switch
                {
                    "Remote" => "Remote", "AreaOnly" => "AreaOnly", "Unknown" => "Unconfirmed", _ => "Unavailable"
                }, place.Precision == "Unavailable" ? "Unknown" : place.Precision, Reasons: place.Reasons);
            }
            catch (LimitReached limit)
            {
                CommuteDiagnostics.Record(limit);
                output[id] = new(id, "BudgetExceeded", Reasons: ["BudgetExceeded"]);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                CommuteDiagnostics.Record(error);
                output[id] = new(id, "Unavailable", Reasons: ["ProviderUnavailable"]);
            }
            run.Processed++;
            await db.SaveChangesAsync(ct);
        }

        var ready = places.Where(x => x.Value.PlaceId != null).ToArray();
        if (ticket.Mode == "Validate" || ready.Length > 0)
        {
            string? failure = null;
            try
            {
                var origin = await Locate(ticket, settings, ct);
                if (string.IsNullOrWhiteSpace(origin)) failure = preview ? "InvalidOrigin" : "Unconfirmed";
                else if (ticket.Mode == "Validate") validation = "Valid";
                else
                {
                    var departure = CommutePolicy.Next(Now, settings.DepartureTime);
                    var unique = ready.Select(x => x.Value.PlaceId!).Distinct().ToArray();
                    Route?[] routes = preview
                        ? [await maps.Preview(run.Id, origin, unique.Single(), departure, ct)]
                        : await maps.Drive(run.Id, origin, unique, departure, ct);
                    foreach (var (id, place) in ready)
                    {
                        var route = routes.ElementAtOrDefault(Array.IndexOf(unique, place.PlaceId));
                        if (route == null) CommuteDiagnostics.Count(Failure.RouteNotFound);
                        if (route is { Seconds: > 0, Meters: > 0 })
                            output[id] = new(id, preview && route.EncodedPolyline == null ? "InvalidGeometry" : "Available", place.Precision,
                                new(route.Seconds, route.Meters, departure, Now, "TrafficAware"),
                                EncodedPolyline: preview ? route.EncodedPolyline : null);
                    }
                }
            }
            catch (LocationRejected rejection) { failure = preview ? "InvalidOrigin" : "Unconfirmed"; reasons = rejection.Reasons; }
            catch (LimitReached limit)
            {
                CommuteDiagnostics.Record(limit);
                if (diagnostics.Active) diagnostics.Error(limit);
                failure = "BudgetExceeded";
                reasons = ["BudgetExceeded"];
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                CommuteDiagnostics.Record(error);
                if (diagnostics.Active) diagnostics.Error(error);
                failure = "Unavailable";
                reasons = ["ProviderUnavailable"];
            }
            if (failure != null)
            {
                if (ticket.Mode == "Validate") validation = failure;
                foreach (var (id, place) in ready) output[id] = new(id, failure, place.Precision, Reasons: reasons);
            }
        }

        await worker.Gate.WaitAsync(ct);
        try
        {
            var eligible = ticket.Mode == "Validate" ? [] : await Select(ticket.Owner,
                ticket.Mode is "Single" or "Preview" ? ticket.Jobs.Single() : null, ct, ticket.DigestId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            if (!await db.UserCommuteSettings.AnyAsync(x => x.UserId == ticket.Owner && x.Version == ticket.Version && x.IsEnabled, ct))
                throw new OperationCanceledException();
            var current = await db.Jobs.AsNoTracking().Where(x => ticket.Jobs.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
            foreach (var id in ticket.Jobs)
            {
                var fp = Workplaces.Fingerprint(jobs[id]);
                if (!eligible.Contains(id) || !current.TryGetValue(id, out var job) || Workplaces.Fingerprint(job) != fp ||
                    output[id].Estimate?.DepartureUtc <= Now)
                {
                    output[id] = new(id, "Stale");
                    continue;
                }
                if (preview) continue;
                var row = await db.CommuteResults.FindAsync([ticket.Owner, id], ct);
                if (row == null) db.Add(row = new CommuteResult { UserId = ticket.Owner, JobId = id });
                row.Fingerprint = fp;
                row.Version = ticket.Version;
                row.CheckedAt = Now;
                // Only operational metadata survives the POST. Never persist the route.
                row.State = output[id].State == "Available" ? "Stale" : output[id].State;
                if (!places.TryGetValue(id, out var place)) continue;
                var global = await db.JobWorkplaceLocations.FindAsync([id], ct);
                if (global == null) db.Add(global = new JobWorkplaceLocation { JobId = id });
                global.Fingerprint = fp;
                global.Source = place.Source;
                global.Precision = output[id].Precision;
                global.CheckedAt = Now;
            }
            var success = output.Values.Count(x => x.State is "Available" or "Remote" or "AreaOnly");
            run.Status = ticket.Mode == "Validate" ? validation == "Valid" ? "Succeeded" : "Failed" :
                success == output.Count ? "Succeeded" : success == 0 ? "Failed" : "Partial";
            run.CompletedAt = Now;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            if (diagnostics.Active) diagnostics.Write(ticket.Id, validation);
            ticket.Reply.TrySetResult(new(CommuteWorker.View(run), ticket.Jobs.Select(id => output[id]).ToArray(), validation, ticket.Mode == "Validate" ? reasons : null));
        }
        finally { worker.Gate.Release(); }
    }
}
