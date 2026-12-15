using JobPilot.Application.Discovery;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Discovery;

public sealed record ApplicationLinkReport(int Jobs, int Listings, int ExcludedListings, int EligibleJobs,
    int OnlyExcluded, int OnlyUnknown, int WithInvalid, int BlockedByLifecycle)
{
    public static async Task<ApplicationLinkReport> ReadAsync(JobPilotDbContext db, ApplicationLinks policy,
        DateTimeOffset now, CancellationToken token)
    {
        var ids = await db.Jobs.Select(job => job.Id).ToListAsync(token);
        var rows = await (from listing in db.JobSourceListings.AsNoTracking()
                          join source in db.JobSources on listing.JobSourceId equals source.Id
                          select new { Listing = listing, source.Code }).ToListAsync(token);
        var lookup = rows.ToLookup(x => x.Listing.JobId);
        int eligible = 0, excluded = 0, unknown = 0, invalid = 0, blocked = 0, excludedListings = 0;
        foreach (var id in ids)
        {
            var result = policy.Select(id, lookup[id].Select(x => (x.Listing, x.Code)), now);
            var options = result.Options;
            if (options.Count == 0) continue;
            excludedListings += options.Where(x => x.Reason == LinkReason.Excluded).Select(x => x.ListingId).Distinct().Count();
            if (result.Selected != null) eligible++;
            else if (options.All(x => x.Reason == LinkReason.Excluded)) excluded++;
            else if (options.All(x => x.Reason == LinkReason.UnknownDestination)) unknown++;
            else if (options.Any(x => x.Reason == LinkReason.Lifecycle)) blocked++;
            if (options.Any(x => x.Reason == LinkReason.Invalid)) invalid++;
        }
        return new(ids.Count, rows.Count, excludedListings, eligible, excluded, unknown, invalid, blocked);
    }
}
