using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Data;
using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Discovery;

public sealed partial class JobDiscoveryRepository(JobPilotDbContext db, JobLifecycle? lifecycle = null, TimeProvider? clock = null,
    Microsoft.Extensions.Options.IOptions<ApplicationEvidenceOptions>? evidenceOptions = null, DiscoveryExecution? execution = null) : IJobDiscoveryRepository
{
    private readonly DiscoveryExecution _execution = execution ?? new();

    // Re-read evidence inside each transaction. Keep the tracked DiscoveryRun and its counters.
    private void DetachJobData()
    {
        foreach (var entry in db.ChangeTracker.Entries().Where(e => e.Entity is Job or JobSourceListing).ToArray())
            entry.State = EntityState.Detached;
    }

    private readonly int _destinationLimit = (evidenceOptions?.Value ?? new ApplicationEvidenceOptions()).MaxDestinations;
    private readonly JobLifecycle _lifecycle = lifecycle ?? new(new LifecycleOptions());
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private const int MaximumListingsPerRun = 500;

    public async Task<IReadOnlyList<JobSource>> GetEnabledSourcesAsync(CancellationToken cancellationToken) =>
        await db.JobSources.AsNoTracking().Where(source => source.IsEnabled).OrderBy(source => source.Code).ToListAsync(cancellationToken);

    public async Task<JobDiscoverySourceResult> RunSourceAsync(JobSource source, IJobSourceAdapter adapter, CancellationToken cancellationToken)
    {
        using var lease = _execution.TryEnter(source.Code, cancellationToken);
        if (lease is null || !await _execution.CanStartAsync(source.Code, this, cancellationToken))
            return new(source.Code, 0, 0, 0, 0, 0, 0, DiscoveryExecution.Busy, DiscoveryRunStatus.Skipped);
        var run = new DiscoveryRun { Id = Guid.NewGuid(), JobSourceId = source.Id, StartedAt = DateTimeOffset.UtcNow };
        db.DiscoveryRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        if (!adapter.IsOperational)
        {
            run.Status = DiscoveryRunStatus.Skipped;
            run.ErrorSummary = adapter.UnavailableReason;
            run.CompletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return ToResult(source.Code, run);
        }

        try
        {
            await foreach (var raw in adapter.DiscoverAsync(cancellationToken).WithCancellation(cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (run.JobsDiscovered >= MaximumListingsPerRun)
                {
                    run.ErrorCount++;
                    run.ErrorSummary = "Source result limit of 500 listings reached.";
                    break;
                }
                run.JobsDiscovered++;
                if (string.IsNullOrWhiteSpace(raw.Title) || string.IsNullOrWhiteSpace(raw.CompanyName) || string.IsNullOrWhiteSpace(raw.Url))
                {
                    run.JobsSkipped++;
                    continue;
                }

                await db.SaveChangesAsync(cancellationToken);
                try
                {
                    switch (await PersistListingAsync(source, raw, cancellationToken))
                    {
                        case PersistOutcome.Created: run.JobsCreated++; break;
                        case PersistOutcome.Updated: run.JobsUpdated++; break;
                        case PersistOutcome.Duplicate: run.DuplicatesDetected++; break;
                        default: run.JobsSkipped++; break;
                    }
                }
                catch (DbUpdateException exception) when (IsUniqueConstraint(exception))
                {
                    db.ChangeTracker.Clear();
                    run = await db.DiscoveryRuns.SingleAsync(item => item.Id == run.Id, cancellationToken);
                    run.JobsSkipped++;
                    run.DuplicatesDetected++;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    db.ChangeTracker.Clear();
                    run = await db.DiscoveryRuns.SingleAsync(item => item.Id == run.Id, cancellationToken);
                    run.ErrorCount++;
                    run.ErrorSummary = AppendError(run.ErrorSummary, exception.Message);
                }
                await db.SaveChangesAsync(cancellationToken);
            }
            run.Status = run.ErrorCount == 0 ? DiscoveryRunStatus.Succeeded
                : run.JobsCreated + run.JobsUpdated > 0 ? DiscoveryRunStatus.PartialFailure : DiscoveryRunStatus.Failed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            db.ChangeTracker.Clear();
            run = await db.DiscoveryRuns.SingleAsync(item => item.Id == run.Id, CancellationToken.None);
            run.Status = DiscoveryRunStatus.Cancelled;
            run.CompletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        catch (Exception exception)
        {
            db.ChangeTracker.Clear();
            run = await db.DiscoveryRuns.SingleAsync(item => item.Id == run.Id, CancellationToken.None);
            run.Status = run.JobsCreated + run.JobsUpdated > 0 ? DiscoveryRunStatus.PartialFailure : DiscoveryRunStatus.Failed;
            run.ErrorCount++;
            run.ErrorSummary = AppendError(run.ErrorSummary, exception.Message);
        }

        run.CompletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);
        return ToResult(source.Code, run);
    }

    private async Task<PersistOutcome> PersistListingAsync(
        JobSource source,
        RawJobListing raw,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sharedIdentitySourceIds = null,
        bool matchLegacySlugIds = false,
        bool directDetailFetched = false)
    {
        DetachJobData();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var canonicalUrl = JobListingNormalizer.CanonicalizeUrl(raw.Url);
        var externalId = NullIfWhitespace(raw.ExternalJobId);
        var listing = externalId is not null
            ? await db.JobSourceListings.SingleOrDefaultAsync(item => item.JobSourceId == source.Id && item.ExternalJobId == externalId, cancellationToken)
            : null;
        if (listing is null && externalId is not null && matchLegacySlugIds)
            listing = await FindLegacySlugListingAsync([source.Id], externalId, cancellationToken);
        if (listing is null && canonicalUrl is not null)
            listing = await db.JobSourceListings.SingleOrDefaultAsync(item => item.JobSourceId == source.Id && item.CanonicalUrl == canonicalUrl, cancellationToken);

        if (listing?.LastVerifiedAt is { } verified && raw.Verification is { } incoming && incoming.At < verified)
            return PersistOutcome.Skipped;

        var normalized = JobListingNormalizer.Normalize(raw);
        var existingListing = listing is not null;
        Job? job;
        if (listing is not null)
        {
            job = await db.Jobs.SingleAsync(item => item.Id == listing.JobId, cancellationToken);
        }
        else
        {
            // Sources that share one job database (Ricebowl/MauKerja) publish the same id in different
            // languages; an exact title match would miss them, so the shared id links them first.
            job = await FindSharedIdentityJobAsync(sharedIdentitySourceIds, externalId, matchLegacySlugIds, cancellationToken)
                ?? await FindCrossSourceMatchAsync(normalized, source.Id, cancellationToken, sharedIdentitySourceIds);
        }
        var crossSourceDuplicate = listing is null && job is not null;
        var now = _clock.GetUtcNow();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(raw)))).ToLowerInvariant();

        if (job is null)
        {
            job = new Job
            {
                Id = Guid.NewGuid(), Title = normalized.Title, NormalizedTitle = normalized.NormalizedTitle,
                CompanyName = normalized.CompanyName, NormalizedCompanyName = normalized.NormalizedCompanyName,
                FirstDiscoveredAt = now, LastSeenAt = now, CreatedAt = now, UpdatedAt = now
            };
            db.Jobs.Add(job);
            ApplyNormalized(job, normalized, overwrite: true);
        }
        else
        {
            ApplyNormalized(job, normalized, overwrite: existingListing);
            job.LastSeenAt = now;
            job.UpdatedAt = now;
        }

        if (listing is null)
        {
            listing = new JobSourceListing
            {
                Id = Guid.NewGuid(), JobId = job.Id, JobSourceId = source.Id, ExternalJobId = NullIfWhitespace(raw.ExternalJobId),
                OriginalUrl = raw.Url!, CanonicalUrl = canonicalUrl, OriginalTitle = normalized.OriginalTitle,
                OriginalCompanyName = normalized.OriginalCompanyName, OriginalLocation = NullIfWhitespace(raw.Location),
                OriginalDescription = NullIfWhitespace(raw.DescriptionHtml), SourcePublishedAt = raw.PublishedAt,
                FirstSeenAt = now, LastSeenAt = now, ContentHash = hash,
                CreatedAt = now, UpdatedAt = now
            };
            db.JobSourceListings.Add(listing);
        }
        else
        {
            var changed = !string.Equals(listing.ContentHash, hash, StringComparison.Ordinal);
            if ((directDetailFetched || raw.Verification is not null) &&
                (listing.LastVerifiedAt is null || raw.Verification?.At > listing.LastVerifiedAt) ||
                (listing.LastVerifiedAt is null && listing.DetailEnrichedAt is null &&
                 ApplicationLinks.CanReplace(listing.OriginalUrl, raw.Url!)))
            {
                listing.OriginalUrl = raw.Url!;
                listing.CanonicalUrl = canonicalUrl;
            }
            listing.OriginalTitle = normalized.OriginalTitle;
            listing.OriginalCompanyName = normalized.OriginalCompanyName;
            listing.OriginalLocation = NullIfWhitespace(raw.Location);
            listing.OriginalDescription = NullIfWhitespace(raw.DescriptionHtml);
            listing.ExternalJobId = NullIfWhitespace(raw.ExternalJobId) ?? listing.ExternalJobId;
            listing.SourcePublishedAt = raw.PublishedAt ?? listing.SourcePublishedAt;
            listing.LastSeenAt = now;
            listing.ContentHash = hash;
            listing.UpdatedAt = now;
            if (changed) listing.LastUpdatedAt = now;
        }
        if (raw.Workplace != null)
            listing.WorkplaceEvidenceJson = WorkplaceEvidence.Merge(listing.WorkplaceEvidenceJson, raw.Workplace);
        if (directDetailFetched) listing.DetailEnrichedAt = now;
        var destinations = new List<ApplicationObservation>();
        if (raw.CardApplicationUrl is { } card)
            destinations.Add(new(card, ApplicationOrigin.SourceCard, now));
        if (raw.DetailApplicationUrl is { } detail)
            destinations.Add(new(detail, ApplicationOrigin.Detail, now));
        ApplicationEvidence.Merge(listing, destinations, _destinationLimit);
        // The non-incremental adapter path can also yield verified detail evidence.
        JobLifecycle.Apply(listing, raw.Verification);
        await SalaryWriter.ApplyAsync(db, job, [listing], raw.OriginalSalary,
            raw.StructuredSalary, directDetailFetched || raw.Verification != null ? "direct" : "generic", now, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await RecalculateJobStatusAsync(job, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await Companies.CompanyIdentity.Associate(db, job, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return existingListing ? PersistOutcome.Updated : crossSourceDuplicate ? PersistOutcome.Duplicate : PersistOutcome.Created;
    }

    /// <summary>
    /// Finds a listing whose external id is the legacy "{id}-{slug}" form for <paramref name="externalId"/>.
    /// The prefix is compared ordinally in memory because SQLite LIKE is case-insensitive and these ids are case-sensitive.
    /// </summary>
    private async Task<JobSourceListing?> FindLegacySlugListingAsync(IReadOnlyCollection<Guid> sourceIds, string externalId, CancellationToken cancellationToken)
    {
        var prefix = externalId + "-";
        var candidates = await db.JobSourceListings
            .Where(item => sourceIds.Contains(item.JobSourceId) && item.ExternalJobId != null && item.ExternalJobId.StartsWith(prefix))
            .ToListAsync(cancellationToken);
        return candidates.FirstOrDefault(item => item.ExternalJobId!.StartsWith(prefix, StringComparison.Ordinal));
    }

    private async Task<Job?> FindSharedIdentityJobAsync(IReadOnlyCollection<Guid>? sourceIds, string? externalId, bool matchLegacySlugIds, CancellationToken cancellationToken)
    {
        if (sourceIds is null || sourceIds.Count == 0 || externalId is null) return null;
        var jobId = await db.JobSourceListings
            .Where(item => sourceIds.Contains(item.JobSourceId) && item.ExternalJobId == externalId)
            .OrderBy(item => item.FirstSeenAt)
            .Select(item => (Guid?)item.JobId)
            .FirstOrDefaultAsync(cancellationToken);
        if (jobId is null && matchLegacySlugIds)
            jobId = (await FindLegacySlugListingAsync(sourceIds, externalId, cancellationToken))?.JobId;
        return jobId is null ? null : await db.Jobs.SingleAsync(item => item.Id == jobId.Value, cancellationToken);
    }

    private async Task<Job?> FindCrossSourceMatchAsync(NormalizedJobListing normalized, Guid sourceId, CancellationToken cancellationToken, IReadOnlyCollection<Guid>? sharedIds)
    {
        if (normalized.NormalizedTitle.Length == 0 || normalized.NormalizedCompanyName.Length == 0 || normalized.NormalizedLocation is null)
            return null;
        var candidates = db.Jobs.AsQueryable();
        // An unmatched sister ID must not fall back to a title match against another strong ID.
        if (sharedIds is { Count: > 0 })
            candidates = candidates.Where(job => !db.JobSourceListings.Any(link => link.JobId == job.Id &&
                (link.JobSourceId == sourceId || sharedIds.Contains(link.JobSourceId)) && link.ExternalJobId != null));
        var matches = await candidates.Where(job => job.NormalizedTitle == normalized.NormalizedTitle
                && job.NormalizedCompanyName == normalized.NormalizedCompanyName
                && job.NormalizedLocation == normalized.NormalizedLocation
                && db.JobSourceListings.Any(listing => listing.JobId == job.Id && listing.JobSourceId != sourceId))
            .Take(2).ToListAsync(cancellationToken);
        return matches.Count == 1 ? matches[0] : null;
    }

    private Task RecalculateJobStatusAsync(Job job, CancellationToken cancellationToken) =>
        RecalculateJobStatusesAsync([job], cancellationToken);

    private async Task RecalculateJobStatusesAsync(IReadOnlyList<Job> jobs, CancellationToken cancellationToken)
    {
        var ids = jobs.Select(job => job.Id).ToArray();
        var rows = await (from listing in db.JobSourceListings
                          join source in db.JobSources on listing.JobSourceId equals source.Id
                          where ids.Contains(listing.JobId)
                          select new { Listing = listing, source.Code }).ToListAsync(cancellationToken);
        var now = _clock.GetUtcNow();
        var states = rows.ToLookup(row => row.Listing.JobId, row => _lifecycle.Evaluate(row.Listing, row.Code, now));
        foreach (var job in jobs)
            job.Status = JobLifecycle.CachedStatus(JobLifecycle.Rollup(states[job.Id]));
    }

    private static void ApplyNormalized(Job job, NormalizedJobListing listing, bool overwrite)
    {
        job.Title = Select(job.Title, listing.Title, overwrite)!;
        job.NormalizedTitle = Select(job.NormalizedTitle, listing.NormalizedTitle, overwrite)!;
        job.CompanyName = Select(job.CompanyName, listing.CompanyName, overwrite)!;
        job.NormalizedCompanyName = Select(job.NormalizedCompanyName, listing.NormalizedCompanyName, overwrite)!;
        job.Description = Select(job.Description, listing.Description, overwrite);
        job.NormalizedDescription = Select(job.NormalizedDescription, listing.NormalizedDescription, overwrite);
        job.Location = Select(job.Location, listing.Location, overwrite);
        job.NormalizedLocation = Select(job.NormalizedLocation, listing.NormalizedLocation, overwrite);
        job.EmploymentType = listing.EmploymentType ?? job.EmploymentType;
        job.WorkArrangement = listing.WorkArrangement ?? job.WorkArrangement;
        job.ExperienceLevel = Select(job.ExperienceLevel, listing.ExperienceLevel, overwrite);
        job.Category = Select(job.Category, listing.Category, overwrite);
    }

    private static string? Select(string? existing, string? incoming, bool overwrite) => !string.IsNullOrWhiteSpace(incoming) && (overwrite || string.IsNullOrWhiteSpace(existing)) ? incoming : existing;
    private static string? NullIfWhitespace(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static JobDiscoverySourceResult ToResult(string code, DiscoveryRun run) => new(code, run.JobsDiscovered, run.JobsCreated, run.JobsUpdated, run.DuplicatesDetected, run.JobsSkipped, run.ErrorCount, run.ErrorSummary, run.Status);
    private static string AppendError(string? existing, string message)
    {
        var fragment = message[..Math.Min(message.Length, 500)];
        var combined = string.IsNullOrWhiteSpace(existing) ? fragment : $"{existing}; {fragment}";
        return combined[..Math.Min(combined.Length, 1900)];
    }
    private static bool IsUniqueConstraint(DbUpdateException exception) =>
        exception.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true
        || exception.InnerException?.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) == true;

    private enum PersistOutcome { Created, Updated, Duplicate, Skipped }
}
