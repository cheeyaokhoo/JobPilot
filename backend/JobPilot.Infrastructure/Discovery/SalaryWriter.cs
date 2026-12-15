using System.Text.Json;
using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Discovery;

internal static class SalaryWriter
{
    public static async Task ApplyAsync(JobPilotDbContext db, Job job,
        IReadOnlyCollection<JobSourceListing> incoming, string? text, StructuredSalary? fields,
        string origin, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rows = await db.JobSourceListings.AsNoTracking().Where(x => x.JobId == job.Id)
            .ToListAsync(cancellationToken);
        if (fields is not null || !string.IsNullOrWhiteSpace(text))
        {
            var codes = await db.JobSources.ToDictionaryAsync(x => x.Id, x => x.Code, cancellationToken);
            foreach (var row in incoming)
            {
                var previous = ListingSalaryEvidence.Read(row.SalaryEvidenceJson);
                var key = codes[row.JobSourceId] + "/" + (row.ExternalJobId ?? row.CanonicalUrl ?? row.OriginalUrl);
                var observation = new SalaryObservation(origin, key, text, fields);
                var updated = origin is "direct" or "enrichment"
                    ? previous with { Detail = observation }
                    : previous with { Search = observation };
                row.SalaryEvidenceJson = JsonSerializer.Serialize(updated);
                var wording = updated.Detail?.PublishedText ?? updated.Search?.PublishedText;
                if (!string.IsNullOrWhiteSpace(wording) && wording.Length <= 500)
                    row.OriginalSalaryText = wording;
            }
        }

        // Include unsaved inserts and updated evidence ahead of the database versions.
        var selected = ListingSalaryEvidence.Select(incoming.Concat(rows).DistinctBy(row => row.Id), now);
        var salary = selected.Evidence.Quality == SalaryQuality.Reliable ? selected.Evidence : null;
        (job.SalaryMin, job.SalaryMax, job.SalaryCurrency, job.SalaryPeriod) =
            (salary?.Minimum, salary?.Maximum, salary?.Currency, salary?.Period);
    }
}
