using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Application.Discovery.Scheduling;
using JobPilot.Domain.Jobs;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Discovery;

/// <summary>
/// Persistence for direct-source crawling (Phase 2G). Listings go through the same
/// <see cref="PersistListingAsync"/> path as every Phase 2F adapter; this file only adds run
/// bookkeeping, incremental "seen recently" handling and the database-backed run guard.
/// </summary>
public sealed partial class JobDiscoveryRepository : IDirectSourceDiscoveryRepository, IDiscoveryRunGuard
{
    public Task<JobSource?> GetSourceAsync(string sourceCode, CancellationToken cancellationToken) =>
        db.JobSources.AsNoTracking().SingleOrDefaultAsync(source => source.Code == sourceCode, cancellationToken);

    public async Task<Guid> StartRunAsync(JobSource source, CancellationToken cancellationToken)
    {
        var run = new DiscoveryRun { Id = Guid.NewGuid(), JobSourceId = source.Id, StartedAt = DateTimeOffset.UtcNow, Status = DiscoveryRunStatus.Running };
        db.DiscoveryRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
        return run.Id;
    }

    public async Task<IReadOnlySet<DirectSourceCandidate>> TouchRecentlySeenAsync(
        JobSource source, IReadOnlyList<DirectSourceCandidate> candidates, DateTimeOffset seenSince, CancellationToken cancellationToken)
    {
        var matched = new HashSet<DirectSourceCandidate>();
        if (candidates.Count == 0) return matched;
        DetachJobData();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var externalIds = candidates.Select(candidate => candidate.ExternalJobId).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var canonicalUrls = candidates.Select(candidate => candidate.CanonicalUrl).OfType<string>().Distinct(StringComparer.Ordinal).ToList();

        var listings = await db.JobSourceListings
            .Where(listing => listing.JobSourceId == source.Id
                && ((listing.ExternalJobId != null && externalIds.Contains(listing.ExternalJobId))
                    || (listing.CanonicalUrl != null && canonicalUrls.Contains(listing.CanonicalUrl))))
            .ToListAsync(cancellationToken);
        // Only listings whose own detail page was fetched recently count; a listing known only from a
        // SerpApi link (short text, possibly a legacy id) is fetched once so the direct data replaces it.
        var recent = listings.Where(listing => listing.DetailEnrichedAt is { } fetched && fetched >= seenSince).ToList();
        if (recent.Count == 0) return matched;

        var byExternalId = recent.Where(listing => listing.ExternalJobId is not null).ToLookup(listing => listing.ExternalJobId!, StringComparer.Ordinal);
        var byCanonical = recent.Where(listing => listing.CanonicalUrl is not null).ToLookup(listing => listing.CanonicalUrl!, StringComparer.Ordinal);
        var now = _clock.GetUtcNow();
        var touchedJobIds = new HashSet<Guid>();
        foreach (var candidate in candidates)
        {
            var hit = (candidate.ExternalJobId is not null ? byExternalId[candidate.ExternalJobId].FirstOrDefault() : null)
                ?? (candidate.CanonicalUrl is not null ? byCanonical[candidate.CanonicalUrl].FirstOrDefault() : null);
            if (hit is null) continue;
            if (source.Code is "ricebowl" or "maukerja" &&
                (candidate.CanonicalUrl != hit.CanonicalUrl || candidate.ExternalJobId != hit.ExternalJobId ||
                 candidate.LastModified > hit.DetailEnrichedAt || string.IsNullOrWhiteSpace(hit.OriginalDescription) ||
                 _lifecycle.Evaluate(hit, source.Code, now) != Availability.Active))
                continue;
            matched.Add(candidate);
            if (candidate.CardApplicationUrl is { } card)
                ApplicationEvidence.Merge(hit, [new(card, ApplicationOrigin.SourceCard, now)], _destinationLimit);
            hit.LastSeenAt = now;
            touchedJobIds.Add(hit.JobId);
        }

        if (touchedJobIds.Count > 0)
        {
            var jobs = await db.Jobs.Where(job => touchedJobIds.Contains(job.Id)).ToListAsync(cancellationToken);
            foreach (var job in jobs) job.LastSeenAt = now;
            await RecalculateJobStatusesAsync(jobs, cancellationToken);
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        db.ChangeTracker.Clear();
        return matched;
    }

    public async Task<DirectPersistResult> PersistAsync(
        JobSource source,
        IReadOnlyList<RawJobListing> listings,
        IReadOnlyCollection<string> sharedIdentitySourceCodes,
        bool matchLegacySlugIds,
        CancellationToken cancellationToken)
    {
        var sharedIds = sharedIdentitySourceCodes.Count == 0
            ? []
            : await db.JobSources.AsNoTracking()
                .Where(item => sharedIdentitySourceCodes.Contains(item.Code) && item.Id != source.Id)
                .Select(item => item.Id)
                .ToListAsync(cancellationToken);

        int created = 0, updated = 0, duplicates = 0, skipped = 0, errors = 0;
        string? summary = null;
        foreach (var raw in listings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(raw.Title) || string.IsNullOrWhiteSpace(raw.CompanyName) || string.IsNullOrWhiteSpace(raw.Url))
            {
                skipped++;
                continue;
            }

            try
            {
                switch (await PersistListingAsync(source, raw, cancellationToken, sharedIds, matchLegacySlugIds, directDetailFetched: true))
                {
                    case PersistOutcome.Created: created++; break;
                    case PersistOutcome.Updated: updated++; break;
                    case PersistOutcome.Duplicate: duplicates++; break;
                    default: skipped++; break;
                }
            }
            catch (DbUpdateException exception) when (IsUniqueConstraint(exception))
            {
                db.ChangeTracker.Clear();
                skipped++;
                duplicates++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                errors++;
                summary = AppendError(summary, exception.Message);
            }
            db.ChangeTracker.Clear();
        }
        return new DirectPersistResult(created, updated, duplicates, skipped, errors, summary);
    }

    public async Task CompleteRunAsync(Guid runId, DirectSourceRunResult result, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var run = await db.DiscoveryRuns.SingleAsync(item => item.Id == runId, cancellationToken);
        run.Status = result.Status;
        run.CompletedAt = DateTimeOffset.UtcNow;
        run.JobsDiscovered = result.Candidates;
        run.JobsCreated = result.Created;
        run.JobsUpdated = result.Updated;
        run.DuplicatesDetected = result.Duplicates;
        run.JobsSkipped = result.Skipped;
        run.ErrorCount = result.Errors;
        run.ErrorSummary = result.ErrorSummary is null ? null : result.ErrorSummary[..Math.Min(result.ErrorSummary.Length, 1900)];
        run.RequestCount = result.Requests;
        run.IncrementalSkipCount = result.IncrementalSkipped;
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    public async Task<RunGuardDecision> CheckBeforeRunAsync(string sourceCode, TimeSpan staleAfter, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var source = await db.JobSources.AsNoTracking().SingleOrDefaultAsync(item => item.Code == sourceCode, cancellationToken);
        if (source is null) return new RunGuardDecision(false, 0, $"JobSource '{sourceCode}' does not exist.");

        // No process identity or heartbeat is persisted. Age can end blocking, never prove abandonment.
        var cutoff = nowUtc - staleAfter;
        var counts = await db.DiscoveryRuns.AsNoTracking()
            .Where(run => run.JobSourceId == source.Id && run.Status == DiscoveryRunStatus.Running)
            .GroupBy(run => run.StartedAt >= cutoff)
            .Select(group => new { Fresh = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        if (counts.Any(x => x.Fresh)) return new(false, 0, DiscoveryExecution.Busy);
        return new(true, counts.Sum(x => x.Count), null);
    }
}
