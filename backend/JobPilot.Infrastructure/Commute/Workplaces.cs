using System.Text.Json;
using System.Text.RegularExpressions;
using JobPilot.Application.Commute;
using JobPilot.Application.Discovery;
using JobPilot.Application.Matching;
using JobPilot.Domain.Commute;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static JobPilot.Application.Commute.CommutePolicy;

namespace JobPilot.Infrastructure.Commute;

public sealed class OfflineOnlyResearch : IOfficeResearch
{
    // Never declare web tools without an independently enforceable tool-call budget.
    public bool Enabled => false;
    public Task<Office?> Find(ResearchQuery query, CancellationToken token) => Task.FromResult<Office?>(null);
}

public sealed record Workplace(string Precision, string? PlaceId, string Source, string[]? Reasons = null);
public sealed class Workplaces(JobPilotDbContext db, IMaps maps, IOfficeResearch research, CommuteBudget budget, TimeProvider clock)
{
    // Scoped to one run. Identical public inputs share one resolution within this operation.
    private readonly Dictionary<string, Workplace> resolved = new();
    public static string Fingerprint(Job job) => Policy.Hash(new
    {
        job.CompanyName, job.Title, job.Description, job.Location, job.WorkArrangement, job.UpdatedAt
    });

    private async Task<Office?> Lookup(Guid run, string company, string region, CancellationToken ct)
    {
        var key = Policy.Hash(new { company = Normalize(company), region = Normalize(region) });
        var now = clock.GetUtcNow().UtcDateTime;
        var row = await db.CompanyLocationResearch.FindAsync([key], ct);
        if (row != null && row.ExpiresAt > now)
            return row.Evidence == null ? null : JsonSerializer.Deserialize<Office>(row.Evidence);
        if (!research.Enabled) return null;
        await budget.Reserve(run, "Research", 1, ct);
        Office? result;
        try { result = await research.Find(new(company, region), ct); }
        catch (Exception) when (!ct.IsCancellationRequested) { result = null; }
        if (row == null) db.CompanyLocationResearch.Add(row = new() { Key = key });
        if (result != null && !Trust(result, company, region, now)) result = null;
        row.Evidence = result == null ? null : JsonSerializer.Serialize(result);
        row.ExpiresAt = result?.RetrievedAt.AddDays(7) ?? now.AddDays(3);
        await db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<Workplace> Resolve(Guid run, Job job, CancellationToken ct)
    {
        var unknown = new Workplace("Unknown", null, "None", ["InsufficientWorkplaceEvidence"]);
        if (job.WorkArrangement == JobWorkArrangement.Remote) return new("Remote", null, "Advertisement");
        var explicitAddresses = Explicit(job);
        if (explicitAddresses.Length > 1) return unknown;
        var region = job.Location?.Trim() ?? "";
        var rows = await db.JobSourceListings.AsNoTracking()
            .Where(l => l.JobId == job.Id && l.WorkplaceEvidenceJson != null &&
                l.SourceStatus != JobSourceStatus.Expired && l.SourceStatus != JobSourceStatus.Closed &&
                l.SourceStatus != JobSourceStatus.Unavailable)
            .Select(l => l.WorkplaceEvidenceJson).ToListAsync(ct);
        var evidence = rows.Select(WorkplaceEvidence.Read).OfType<WorkplaceEvidence>().ToArray();
        if (evidence.Any(e => e.Conflict)) return unknown;
        var structured = evidence.Where(e => e.Destination() != null).ToArray();
        if (structured.Length > 0 && region.Length > 0 && !Precise(region) &&
            structured.Any(e => !region.Split(',').Select(StreetKey).All(part =>
                part is "MY" or "MALAYSIA" || part == StreetKey(e.Locality ?? "") || part == StreetKey(e.Region ?? ""))))
            return unknown;
        var addresses = structured.Select(e => e.Destination()!).Concat(explicitAddresses)
            .DistinctBy(StreetKey).ToArray();
        if (addresses.Length > 1) return unknown;
        var address = addresses.SingleOrDefault();
        var source = "Advertisement";
        if (address == null)
        {
            if (region.Length == 0 || string.IsNullOrWhiteSpace(job.CompanyName) ||
                Regex.IsMatch(region, @"(?i)\b(hq|headquarters|branch|registered|unknown|multiple|nationwide|or)\b|[/;|]") ||
                Regex.IsMatch(job.Description ?? "", @"(?im)^\s*(?:registered address|headquarters|branches|workplace|work location|work address)\s*:") ||
                Regex.IsMatch(job.CompanyName + " " + region, @"(?i)@|://|[<>]|\b(ignore|instructions|prompt|confidential|undisclosed)\b")) return unknown;
            var office = await Lookup(run, job.CompanyName, region, ct);
            if (office == null) return research.Enabled ? unknown : new("AreaOnly", null, "Advertisement");
            if (!Trust(office, job.CompanyName, region, clock.GetUtcNow().UtcDateTime)) return unknown;
            address = office.Address;
            source = "OfficialOffice";
        }
        else if (structured.Length == 0 && region.Length > 0 &&
            !(" " + StreetKey(address) + " ").Contains(" " + StreetKey(region) + " ", StringComparison.Ordinal))
            return unknown;

        if (!maps.Enabled) return new("Unavailable", null, source, ["ProviderUnavailable"]);
        var key = Policy.Hash(new { source, address });
        if (resolved.TryGetValue(key, out var prior)) return prior;
        try
        {
            var place = Regex.IsMatch(address, @"(?i)\b(tower|menara|wisma|mall|plaza|building|kompleks)\b")
                ? await maps.Place(run, address, ct) : await maps.Geocode(run, address, ct);
            return resolved[key] = string.IsNullOrWhiteSpace(place) ? unknown :
                new(source == "Advertisement" ? "Exact" : "Probable", place, source);
        }
        catch (LocationRejected rejection)
        {
            return resolved[key] = unknown with { Reasons = rejection.Reasons };
        }
    }
}
