using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace JobPilot.Infrastructure.Discovery;

/// <summary>
/// Persistence for the Google Jobs discovery channel. One SerpApi result is one logical job; each of
/// its application links becomes a <see cref="JobSourceListing"/> under the real source row. The
/// grouping is deterministic: a link that already exists, or a listing discovered with the same
/// SerpApi job id, reuses the same <see cref="Job"/>.
/// </summary>
public sealed partial class JobDiscoveryRepository : IGoogleJobsDiscoveryRepository
{
    private const string DiscoveryChannelName = SerpApiGoogleJobsAdapter.DiscoveryChannelName;
    private const int ChannelIdLimit = 200;
    private const string HashPrefix = "sha256:v1:";

    private static string? StoredGoogleId(string? raw)
    {
        if (raw is null) return null;
        // A provider value shaped like a stored digest must never alias that digest.
        var reserved = raw.Length == HashPrefix.Length + 64 && raw.StartsWith(HashPrefix, StringComparison.Ordinal)
            && raw.AsSpan(HashPrefix.Length).IndexOfAnyExcept("0123456789abcdef") < 0;
        if (raw.Length <= ChannelIdLimit && !reserved && !raw.Contains('\0')) return raw;
        return HashPrefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    private static string GooglePersistenceError(Exception error, Guid runId)
    {
        var root = error.GetBaseException();
        var details = new StringBuilder($"google_jobs run={runId} {error.GetType().Name}");
        if (root != error) details.Append($" inner={root.GetType().Name}");
        if (root is PostgresException pg)
        {
            details.Append($" SQLSTATE={pg.SqlState}");
            // Only schema identifiers, never Detail, SQL text, parameter values or exception messages.
            foreach (var (label, name) in new[] { ("table", pg.TableName), ("column", pg.ColumnName), ("constraint", pg.ConstraintName) })
                if (name is { Length: > 0 and <= 63 } && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
                    details.Append($" pg.{label}={name}");
        }
        if (error is DbUpdateException update)
        {
            foreach (var entry in update.Entries)
            {
                var entity = entry.Metadata.ClrType.Name;
                details.Append($" EF entity={entity}");
                foreach (var property in entry.Properties)
                {
                    if (property.Metadata.GetMaxLength() is not int limit || property.CurrentValue is not string value) continue;
                    var length = value.EnumerateRunes().Count();
                    if (length > limit)
                        details.Append($" EF length {entity}.{property.Metadata.Name}={length}/{limit}");
                }
                if (details.Length >= 500) break;
            }
        }
        return details.ToString();
    }

    public Task<JobSource?> GetChannelSourceAsync(string channelCode, CancellationToken cancellationToken) =>
        db.JobSources.AsNoTracking().SingleOrDefaultAsync(source => source.Code == channelCode, cancellationToken);

    public async Task<GoogleJobsChannelResult> RecordSkippedChannelRunAsync(JobSource channelSource, string reason, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var run = new DiscoveryRun
        {
            Id = Guid.NewGuid(),
            JobSourceId = channelSource.Id,
            StartedAt = now,
            CompletedAt = now,
            Status = DiscoveryRunStatus.Skipped,
            RequestCount = 0,
            ErrorSummary = Truncate(SecretRedaction.Redact(reason, null))
        };
        db.DiscoveryRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        return ToChannelResult(channelSource.Code, run, 0, null);
    }

    public async Task<GoogleJobsChannelResult> RunChannelAsync(
        JobSource channelSource,
        IGoogleJobsSourceAdapter adapter,
        GoogleJobsRunSettings settings,
        CancellationToken cancellationToken)
    {
        var run = new DiscoveryRun { Id = Guid.NewGuid(), JobSourceId = channelSource.Id, StartedAt = DateTimeOffset.UtcNow };
        db.DiscoveryRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        var excludedLinks = 0;
        try
        {
            var sourcesByCode = (await db.JobSources.AsNoTracking().ToListAsync(cancellationToken))
                .ToDictionary(source => source.Code, StringComparer.OrdinalIgnoreCase);
            await foreach (var group in adapter.DiscoverAsync(settings, cancellationToken).WithCancellation(cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (run.JobsDiscovered >= MaximumListingsPerRun)
                {
                    run.ErrorCount++;
                    run.ErrorSummary = AppendError(run.ErrorSummary, "Google Jobs result limit of 500 postings reached.");
                    break;
                }

                run.JobsDiscovered++;
                if (string.IsNullOrWhiteSpace(group.Title) || string.IsNullOrWhiteSpace(group.CompanyName) || group.ApplicationLinks.Count == 0)
                {
                    run.JobsSkipped++;
                    await db.SaveChangesAsync(cancellationToken);
                    continue;
                }

                // The observation count survives a rollback of this result.
                await db.SaveChangesAsync(cancellationToken);
                try
                {
                    var (outcome, duplicates, excluded) = await PersistGoogleJobAsync(sourcesByCode, group, settings.ExcludedApplicationDomains, cancellationToken);
                    excludedLinks += excluded;
                    switch (outcome)
                    {
                        case ChannelPersistOutcome.Created: run.JobsCreated++; break;
                        case ChannelPersistOutcome.Updated: run.JobsUpdated++; break;
                        default: run.JobsSkipped++; break;
                    }
                    run.DuplicatesDetected += duplicates;
                }
                catch (DbUpdateException exception) when (IsUniqueConstraint(exception))
                {
                    db.ChangeTracker.Clear();
                    run = await ReloadRunAsync(run.Id, cancellationToken);
                    run.JobsSkipped++;
                    run.DuplicatesDetected++;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    var diagnostic = GooglePersistenceError(exception, run.Id);
                    db.ChangeTracker.Clear();
                    run = await ReloadRunAsync(run.Id, cancellationToken);
                    run.ErrorCount++;
                    run.ErrorSummary = AppendError(run.ErrorSummary, diagnostic);
                }

                await db.SaveChangesAsync(cancellationToken);
            }

            if (adapter.BudgetStopReason is { } stop)
                run.ErrorSummary = AppendError(run.ErrorSummary, stop);
            run.Status = run.ErrorCount == 0 ? DiscoveryRunStatus.Succeeded
                : run.JobsCreated + run.JobsUpdated > 0 ? DiscoveryRunStatus.PartialFailure
                : DiscoveryRunStatus.Failed;
        }
        catch (SourceBlockedException exception)
        {
            db.ChangeTracker.Clear();
            run = await ReloadRunAsync(run.Id, CancellationToken.None);
            run.ErrorCount++;
            run.ErrorSummary = AppendError(run.ErrorSummary, "Source blocked: " + (SecretRedaction.Redact(exception.Message, null) ?? "unknown"));
            run.Status = run.JobsCreated + run.JobsUpdated > 0 ? DiscoveryRunStatus.PartialFailure : DiscoveryRunStatus.Failed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            db.ChangeTracker.Clear();
            run = await ReloadRunAsync(run.Id, CancellationToken.None);
            run.Status = DiscoveryRunStatus.Cancelled;
            run.RequestCount = adapter.SearchesUsed;
            run.ExcludedLinkCount = excludedLinks;
            run.ErrorSummary = AppendError(run.ErrorSummary, "Google Jobs discovery cancelled.");
            run.CompletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        catch (Exception exception)
        {
            var diagnostic = GooglePersistenceError(exception, run.Id);
            db.ChangeTracker.Clear();
            run = await ReloadRunAsync(run.Id, CancellationToken.None);
            run.ErrorCount++;
            run.ErrorSummary = AppendError(run.ErrorSummary, diagnostic);
            run.Status = run.JobsCreated + run.JobsUpdated > 0 ? DiscoveryRunStatus.PartialFailure : DiscoveryRunStatus.Failed;
        }

        run.CompletedAt = DateTimeOffset.UtcNow;
        run.RequestCount = adapter.SearchesUsed;
        run.ExcludedLinkCount = excludedLinks;
        await db.SaveChangesAsync(CancellationToken.None);
        return ToChannelResult(channelSource.Code, run, adapter.SearchesUsed, null) with { ExcludedLinks = excludedLinks };
    }

    private async Task<DiscoveryRun> ReloadRunAsync(Guid runId, CancellationToken cancellationToken) =>
        await db.DiscoveryRuns.SingleAsync(item => item.Id == runId, cancellationToken);

    private async Task<(ChannelPersistOutcome Outcome, int Duplicates, int ExcludedLinks)> PersistGoogleJobAsync(
        IReadOnlyDictionary<string, JobSource> sourcesByCode,
        RawGoogleJob group,
        IReadOnlyList<string> excludedDomains,
        CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var raw = new RawJobListing
        {
            Title = group.Title,
            CompanyName = group.CompanyName,
            Url = group.SourceLink ?? group.ApplicationLinks[0].Url,
            Location = group.Location,
            DescriptionHtml = group.Description,
            SalaryText = group.SalaryText,
            EmploymentType = group.EmploymentType,
            WorkArrangement = group.WorkArrangement,

            PublishedAt = group.PublishedAt
        };
        var normalized = JobListingNormalizer.Normalize(raw);

        var links = new List<ResolvedApplicationLink>();
        var routes = new Dictionary<string, List<ApplicationObservation>>(StringComparer.Ordinal);
        var excluded = 0;
        foreach (var link in group.ApplicationLinks.OrderBy(x => x.FromSourceLink)
            .ThenByDescending(x => (x.ObservedUrl ?? x.Url).StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            .ThenBy(x => x.ObservedUrl ?? x.Url, StringComparer.Ordinal))
        {
            // Aggregator/repost sites (jobleads, jooble, linkedin, ...) are not sources of their own:
            // they never become a listing; only the count is reported on the DiscoveryRun.
            var observed = link.ObservedUrl ?? link.Url;
            if (!ApplicationEvidence.IsNavigationUrl(observed)) continue;
            if (JobSourceUrlMapper.IsExcludedDomain(observed, excludedDomains))
            {
                excluded++;
                continue;
            }
            var uri = JobSourceUrlMapper.NormalizeApplicationUrl(observed);
            if (uri is null) continue;
            var sourceCode = JobSourceUrlMapper.ResolveSourceCode(observed);
            if (!sourcesByCode.ContainsKey(sourceCode)) sourceCode = JobSourceUrlMapper.OtherSourceCode;
            if (!sourcesByCode.TryGetValue(sourceCode, out var source)) continue;
            var externalId = (sourceCode == link.SourceCode ? link.ExternalJobId : null) ?? JobSourceUrlMapper.ExtractExternalJobId(uri, sourceCode);
            var canonical = JobListingNormalizer.CanonicalizeUrl(uri.AbsoluteUri);
            if (canonical is null) continue;
            var key = externalId is null ? sourceCode + "|" + canonical : sourceCode + "|" + externalId;
            if (!routes.TryGetValue(key, out var observations))
            {
                routes[key] = observations = [];
                links.Add(new ResolvedApplicationLink(source, uri.AbsoluteUri, canonical, externalId, observed, observations));
            }
            observations.Add(new(observed, link.FromSourceLink ? ApplicationOrigin.GoogleSource : ApplicationOrigin.GoogleOption, now));
        }

        // A result whose only links were excluded creates no Job.
        if (links.Count == 0) return (ChannelPersistOutcome.Skipped, 0, excluded);

        DetachJobData();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var rawId = NullIfWhitespace(group.GoogleJobId);
        var storedId = StoredGoogleId(rawId);
        var legacyId = db.Database.IsSqlite() && rawId?.Length > ChannelIdLimit ? rawId : null;
        var job = await FindExistingJobAsync(storedId, legacyId, links, cancellationToken);
        var created = job is null;
        if (job is null)
        {
            job = new Job
            {
                Id = Guid.NewGuid(),
                Title = normalized.Title,
                NormalizedTitle = normalized.NormalizedTitle,
                CompanyName = normalized.CompanyName,
                NormalizedCompanyName = normalized.NormalizedCompanyName,
                FirstDiscoveredAt = now,
                LastSeenAt = now,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Jobs.Add(job);
            ApplyNormalized(job, normalized, overwrite: true);
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            ApplyChannelUpdate(job, normalized, now);
            await db.SaveChangesAsync(cancellationToken);
        }

        var duplicates = 0;
        var observedListings = new List<JobSourceListing>();
        var existingListings = await db.JobSourceListings
            .Where(listing => listing.JobId == job.Id)
            .ToListAsync(cancellationToken);

        foreach (var link in links)
        {
            var hash = HashGroupLink(group, link.Url);
            var listing = existingListings.FirstOrDefault(candidate =>
                (link.ExternalId is not null && candidate.JobSourceId == link.Source.Id && candidate.ExternalJobId == link.ExternalId)
                || (candidate.JobSourceId == link.Source.Id && candidate.CanonicalUrl == link.Canonical));

            if (listing is null)
            {
                listing = new JobSourceListing
                {
                    Id = Guid.NewGuid(),
                    JobId = job.Id,
                    JobSourceId = link.Source.Id,
                    ExternalJobId = link.ExternalId,
                    OriginalUrl = link.Observed,
                    CanonicalUrl = link.Canonical,
                    OriginalTitle = normalized.OriginalTitle,
                    OriginalCompanyName = normalized.OriginalCompanyName,
                    OriginalLocation = NullIfWhitespace(normalized.Location),
                    OriginalDescription = NullIfWhitespace(group.Description),
                    SourcePostedText = NullIfWhitespace(group.PostedText),
                    SourcePublishedAt = group.PublishedAt,
                    FirstSeenAt = now,
                    LastSeenAt = now,

                    ContentHash = hash,
                    DiscoveryChannel = DiscoveryChannelName,
                    DiscoveryChannelJobId = storedId,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                db.JobSourceListings.Add(listing);
                existingListings.Add(listing);
            }
            else
            {
                duplicates++;
                var changed = !string.Equals(listing.ContentHash, hash, StringComparison.Ordinal);
                if (listing.LastVerifiedAt is null && listing.DetailEnrichedAt is null &&
                    ApplicationLinks.CanReplace(listing.OriginalUrl, link.Observed))
                {
                    listing.OriginalUrl = link.Observed;
                    listing.CanonicalUrl = link.Canonical;
                }
                listing.ExternalJobId = link.ExternalId ?? listing.ExternalJobId;
                listing.OriginalTitle = normalized.OriginalTitle;
                listing.OriginalCompanyName = normalized.OriginalCompanyName;
                listing.OriginalLocation = NullIfWhitespace(normalized.Location) ?? listing.OriginalLocation;
                if (!string.IsNullOrWhiteSpace(group.Description)
                    && (string.IsNullOrWhiteSpace(listing.OriginalDescription) || group.Description.Length > listing.OriginalDescription.Length))
                    listing.OriginalDescription = group.Description;
                listing.SourcePostedText ??= NullIfWhitespace(group.PostedText);
                listing.SourcePublishedAt ??= group.PublishedAt;
                listing.LastSeenAt = now;

                listing.ContentHash = hash;
                listing.DiscoveryChannel = DiscoveryChannelName;
                // Preserve the original channel identity even if another result shares this route.
                if (listing.DiscoveryChannelJobId is { Length: > ChannelIdLimit } previous)
                    listing.DiscoveryChannelJobId = StoredGoogleId(previous);
                listing.DiscoveryChannelJobId ??= storedId;
                listing.UpdatedAt = now;
                if (changed) listing.LastUpdatedAt = now;
            }
            ApplicationEvidence.Merge(listing, link.Observations, _destinationLimit);
            observedListings.Add(listing);
        }

        await SalaryWriter.ApplyAsync(db, job, observedListings, group.SalaryText,
            null, "google_jobs", now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await RecalculateJobStatusAsync(job, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await Companies.CompanyIdentity.Associate(db, job, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (created ? ChannelPersistOutcome.Created : ChannelPersistOutcome.Updated, duplicates, excluded);
    }

    private async Task<Job?> FindExistingJobAsync(string? googleJobId, string? legacyId,
        IReadOnlyList<ResolvedApplicationLink> links, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(googleJobId))
        {
            var byChannelId = await db.JobSourceListings.AsNoTracking()
                .Where(listing => listing.DiscoveryChannel == DiscoveryChannelName &&
                    (listing.DiscoveryChannelJobId == googleJobId ||
                     (legacyId != null && listing.DiscoveryChannelJobId == legacyId)))
                .Select(listing => (Guid?)listing.JobId)
                .FirstOrDefaultAsync(cancellationToken);
            if (byChannelId is not null) return await db.Jobs.SingleAsync(job => job.Id == byChannelId.Value, cancellationToken);
        }

        foreach (var link in links)
        {
            var jobId = await db.JobSourceListings.AsNoTracking()
                .Where(listing => listing.JobSourceId == link.Source.Id
                    && ((link.ExternalId != null && listing.ExternalJobId == link.ExternalId)
                        || (listing.CanonicalUrl != null && listing.CanonicalUrl == link.Canonical)))
                .Select(listing => (Guid?)listing.JobId)
                .FirstOrDefaultAsync(cancellationToken);
            if (jobId is not null) return await db.Jobs.SingleAsync(job => job.Id == jobId.Value, cancellationToken);
        }

        return null;
    }

    /// <summary>
    /// Refreshes shared job fields from the discovery channel without destroying richer detail data
    /// (for example a longer DeepSeek-enriched description). A description is only replaced by a
    /// longer one; empty values never erase stored values.
    /// </summary>
    private static void ApplyChannelUpdate(Job job, NormalizedJobListing listing, DateTimeOffset now)
    {
        job.Title = Select(job.Title, listing.Title, overwrite: true)!;
        job.NormalizedTitle = Select(job.NormalizedTitle, listing.NormalizedTitle, overwrite: true)!;
        job.CompanyName = Select(job.CompanyName, listing.CompanyName, overwrite: true)!;
        job.NormalizedCompanyName = Select(job.NormalizedCompanyName, listing.NormalizedCompanyName, overwrite: true)!;
        job.Location = Select(job.Location, listing.Location, overwrite: true);
        job.NormalizedLocation = Select(job.NormalizedLocation, listing.NormalizedLocation, overwrite: true);

        if (!string.IsNullOrWhiteSpace(listing.Description)
            && (string.IsNullOrWhiteSpace(job.Description) || listing.Description.Length > job.Description.Length))
        {
            job.Description = listing.Description;
            job.NormalizedDescription = listing.NormalizedDescription;
        }

        job.EmploymentType = listing.EmploymentType ?? job.EmploymentType;
        job.WorkArrangement = listing.WorkArrangement ?? job.WorkArrangement;
        job.ExperienceLevel ??= listing.ExperienceLevel;
        job.Category ??= listing.Category;
        job.LastSeenAt = now;
        job.UpdatedAt = now;
    }

    private static string HashGroupLink(RawGoogleJob group, string url)
    {
        var payload = JsonSerializer.Serialize(new
        {
            group.Title,
            group.CompanyName,
            group.Location,
            group.Description,
            group.SalaryText,
            group.EmploymentType,
            group.WorkArrangement,
            group.PostedText,
            group.GoogleJobId,
            url
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }

    private static GoogleJobsChannelResult ToChannelResult(string channelCode, DiscoveryRun run, int searchesUsed, SerpApiQuota? quota) =>
        new(channelCode, run.JobsDiscovered, run.JobsCreated, run.JobsUpdated, run.DuplicatesDetected,
            run.JobsSkipped, run.ErrorCount, run.ErrorSummary, run.Status, searchesUsed, quota);

    private static string? Truncate(string? value) => value is null || value.Length <= 1900 ? value : value[..1900];

    private sealed record ResolvedApplicationLink(JobSource Source, string Url, string Canonical, string? ExternalId,
        string Observed, List<ApplicationObservation> Observations);

    private enum ChannelPersistOutcome { Created, Updated, Skipped }
}

