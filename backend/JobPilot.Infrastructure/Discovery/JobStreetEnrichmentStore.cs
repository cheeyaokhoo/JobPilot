using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Discovery;

/// <summary>
/// Candidate selection and non-destructive persistence for the DeepSeek Fetch enrichment of
/// JobStreet listings. Empty fetched values never erase an existing value and a longer description
/// is preferred over a shorter one.
/// </summary>
public sealed class JobStreetEnrichmentStore(JobPilotDbContext db) : IJobStreetEnrichmentStore
{
    public Task<JobSource?> GetSourceAsync(string sourceCode, CancellationToken cancellationToken) =>
        db.JobSources.AsNoTracking().SingleOrDefaultAsync(source => source.Code == sourceCode, cancellationToken);

    public async Task<IReadOnlyList<EnrichmentCandidate>> GetCandidatesAsync(
        string sourceCode,
        int maximum,
        int minimumDescriptionLength,
        DateTimeOffset notEnrichedSince,
        CancellationToken cancellationToken)
    {
        // SQLite cannot translate string.Length reliably, so the description-length filter runs in
        // memory over a bounded batch of enrichment candidates.
        var rows = await (from listing in db.JobSourceListings
                          join source in db.JobSources on listing.JobSourceId equals source.Id
                          where source.Code == sourceCode
                              && (listing.DetailEnrichedAt == null || listing.DetailEnrichedAt < notEnrichedSince)
                          orderby listing.LastSeenAt descending
                          select new { listing.Id, listing.JobId, listing.OriginalDescription, listing.CanonicalUrl, listing.OriginalUrl })
            .Take(Math.Max(maximum * 5, maximum))
            .ToListAsync(cancellationToken);

        return rows
            .Where(row => string.IsNullOrWhiteSpace(row.OriginalDescription) || row.OriginalDescription.Length < minimumDescriptionLength)
            .Take(maximum)
            .Select(row => new EnrichmentCandidate(row.Id, row.JobId, row.CanonicalUrl ?? row.OriginalUrl, row.OriginalDescription))
            .ToList();
    }

    public async Task<Guid> StartRunAsync(Guid jobSourceId, CancellationToken cancellationToken)
    {
        var run = new DiscoveryRun { Id = Guid.NewGuid(), JobSourceId = jobSourceId, StartedAt = DateTimeOffset.UtcNow };
        db.DiscoveryRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        return run.Id;
    }

    public async Task ApplyAsync(EnrichmentCandidate candidate, JobDetailExtraction extraction, string contentHash, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var listing = await db.JobSourceListings.SingleAsync(item => item.Id == candidate.ListingId, cancellationToken);
        if (listing.DetailEnrichedAt > nowUtc) return;
        var job = await db.Jobs.SingleAsync(item => item.Id == listing.JobId, cancellationToken);
        var changed = !string.Equals(listing.DetailContentHash, contentHash, StringComparison.Ordinal);

        if (!string.IsNullOrWhiteSpace(extraction.Description)
            && (string.IsNullOrWhiteSpace(listing.OriginalDescription) || extraction.Description.Length > listing.OriginalDescription.Length))
            listing.OriginalDescription = extraction.Description;
        listing.SourcePostedText = NullIfWhitespace(extraction.PostedText) ?? listing.SourcePostedText;
        listing.SourcePublishedAt ??= extraction.PublishedAt;
        listing.DetailContentHash = contentHash;
        listing.DetailEnrichedAt = nowUtc;
        listing.UpdatedAt = nowUtc;
        if (changed) listing.LastUpdatedAt = nowUtc;

        var normalized = JobListingNormalizer.Normalize(new RawJobListing
        {
            Title = listing.OriginalTitle,
            CompanyName = listing.OriginalCompanyName,
            Url = listing.CanonicalUrl ?? listing.OriginalUrl,
            Location = extraction.Location ?? listing.OriginalLocation,
            DescriptionHtml = extraction.Description,
            SalaryText = extraction.SalaryText,
            EmploymentType = extraction.EmploymentType,
            WorkArrangement = extraction.WorkArrangement,
            PublishedAt = extraction.PublishedAt
        });

        if (!string.IsNullOrWhiteSpace(normalized.Description)
            && (string.IsNullOrWhiteSpace(job.Description) || normalized.Description.Length > job.Description.Length))
        {
            job.Description = normalized.Description;
            job.NormalizedDescription = normalized.NormalizedDescription;
        }
        job.Location ??= normalized.Location;
        job.NormalizedLocation ??= normalized.NormalizedLocation;
        job.EmploymentType ??= normalized.EmploymentType;
        job.WorkArrangement ??= normalized.WorkArrangement;
        job.ExperienceLevel ??= normalized.ExperienceLevel;
        job.Category ??= normalized.Category;
        job.UpdatedAt = nowUtc;
        await SalaryWriter.ApplyAsync(db, job, [listing], extraction.SalaryText,
            null, "enrichment", nowUtc, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task MarkAttemptAsync(Guid listingId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var listing = await db.JobSourceListings.SingleAsync(item => item.Id == listingId, cancellationToken);
        if (listing.DetailEnrichedAt > nowUtc) return;
        listing.DetailEnrichedAt = nowUtc;
        listing.UpdatedAt = nowUtc;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task FinishRunAsync(Guid runId, int discovered, int updated, int errors, string? errorSummary, DiscoveryRunStatus status, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var run = await db.DiscoveryRuns.SingleAsync(item => item.Id == runId, cancellationToken);
        run.JobsDiscovered = discovered;
        run.JobsUpdated = updated;
        run.ErrorCount = errors;
        run.ErrorSummary = errorSummary is null || errorSummary.Length <= 1900 ? errorSummary : errorSummary[..1900];
        run.Status = status;
        run.CompletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string? NullIfWhitespace(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
