using System.Data;
using System.Text.Json;
using JobPilot.Application.Discovery;
using JobPilot.Application.Explorer;
using JobPilot.Application.PersonalJobs;
using JobPilot.Domain.PersonalJobs;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Explorer;

internal sealed class JobExplorer(JobPilotDbContext db, JobLifecycle lifecycle, ApplicationLinks links,
    TimeProvider clock) : IJobExplorer
{
    private const int Batch = 256;
    private sealed record Row(JobSourceListing Listing, string Code);
    private sealed record Match(Guid Id, DateTimeOffset Latest, DateTimeOffset Discovered,
        DateTimeOffset? Verified, Availability State, int Rank, decimal? Amount);

    public async Task<ExplorerOptions> Options(CancellationToken token) => ExplorerOptions.Create(
        await db.JobSources.AsNoTracking().Where(s => s.Code != "google_jobs").OrderBy(s => s.Code)
            .Select(s => new PlatformOption(s.Code, s.Name)).ToArrayAsync(token));

    private async Task<ILookup<Guid, Row>> Listings(Guid[] ids, bool salary, bool application, CancellationToken token)
    {
        var rows = await (from l in db.JobSourceListings.AsNoTracking()
                          join s in db.JobSources on l.JobSourceId equals s.Id
                          where ids.Contains(l.JobId)
                          orderby s.Code, l.Id
                          select new Row(new JobSourceListing
                          {
                              Id = l.Id, JobSourceId = l.JobSourceId, JobId = l.JobId,
                              OriginalTitle = "", OriginalCompanyName = "", ContentHash = "",
                              SourcePublishedAt = l.SourcePublishedAt, SourceExpiresAt = l.SourceExpiresAt,
                              LastVerifiedAt = l.LastVerifiedAt, SourceStatus = l.SourceStatus,
                              DiscoveryChannel = l.DiscoveryChannel, LastSeenAt = l.LastSeenAt,
                              SalaryEvidenceJson = salary ? l.SalaryEvidenceJson : null,
                              OriginalSalaryText = salary ? l.OriginalSalaryText : null,
                              ApplicationUrlsJson = application ? l.ApplicationUrlsJson : null,
                              OriginalUrl = application ? l.OriginalUrl : ""
                          }, s.Code)).ToListAsync(token);
        return rows.ToLookup(r => r.Listing.JobId);
    }

    private static JobPay Pay(IEnumerable<Row> rows, bool cached, DateTimeOffset now)
    {
        try
        {
            var selection = ListingSalaryEvidence.Select(rows.Select(r => r.Listing), now);
            var e = selection.Evidence;
            if (!cached || selection.ListingId != null || e.Quality != SalaryQuality.NotDisclosed)
                return new(e.Minimum, e.Maximum, e.Currency, e.Period, e.Quality,
                    selection.Winner?.PublishedText ?? rows.FirstOrDefault(r => r.Listing.Id == selection.ListingId &&
                        r.Listing.SalaryEvidenceJson == null)?.Listing.OriginalSalaryText, e.Reasons);
        }
        catch (JsonException) { /* Unreadable evidence must never pass numeric or undisclosed filters. */ }
        return new(null, null, null, null, SalaryQuality.Unknown, null, [SalaryReason.LegacyEvidenceIncomplete]);
    }

    private ApplyLink? SelectLink(Guid id, IEnumerable<Row> rows, DateTimeOffset now)
    {
        var option = links.Select(id, rows.Select(r => (r.Listing, r.Code)), now).Selected;
        return option?.Url is { } url ? new(url, option.SourceCode, option.Category, option.Availability, option.Verified) : null;
    }

    private JobDetail Project(Job j, IEnumerable<Row> rows, DateTimeOffset now, PersonalState personal, Availability? state = null)
    {
        var listings = state.HasValue ? Array.Empty<ListingInfo>() : rows.Select(r => new ListingInfo(r.Code,
            lifecycle.Evaluate(r.Listing, r.Code, now), r.Listing.SourceExpiresAt?.UtcDateTime)).ToArray();
        var link = SelectLink(j.Id, rows, now);
        var item = new JobItem(j.Id, j.Title, j.CompanyName, j.Location, j.EmploymentType,
            j.WorkArrangement ?? JobWorkArrangement.Unknown, Pay(rows, j.SalaryMin != null || j.SalaryMax != null, now),
            state ?? JobLifecycle.Rollup(listings.Select(l => l.Availability)),
            rows.Max(r => r.Listing.SourcePublishedAt)?.UtcDateTime, j.FirstDiscoveredAt.UtcDateTime,
            rows.Max(r => r.Listing.LastVerifiedAt)?.UtcDateTime, rows.Select(r => r.Code).Distinct().ToArray(), link != null, personal,
            j.CompanyLink?.CompanyId, j.CompanyLink?.Company.Report?.PublishedAt);
        return new(item, j.Description?.Replace('<', '＜').Replace('>', '＞'), listings, link);
    }

    private Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> Snapshot(CancellationToken token) =>
        db.Database.BeginTransactionAsync(db.Database.IsSqlite() ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead, token);

    private IQueryable<UserJob> Owned(string owner) => db.UserJobs.AsNoTracking().Where(u => u.UserId == owner);

    public async Task<JobDetail?> Detail(string owner, Guid id, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        await using var snapshot = await Snapshot(token);
        var job = await db.Jobs.AsNoTracking().Include(x => x.CompanyLink!.Company.Report).SingleOrDefaultAsync(j => j.Id == id, token);
        if (job == null) return null;
        var rows = await Listings([id], true, true, token);
        var personal = await Owned(owner).Where(u => u.JobId == id).Select(u => new PersonalState(
            u.IsSaved, u.IsIgnored, u.Application == null ? ApplicationStatus.NotApplied : u.Application.Status,
            u.Application != null)).SingleOrDefaultAsync(token);
        return Project(job, rows[id], now, personal ?? new(false, false, ApplicationStatus.NotApplied, false));
    }

    private IQueryable<Job> Candidates(ExplorerQuery q)
    {
        var jobs = db.Jobs.AsNoTracking();
        if (q.CompanyId is Guid companyId) jobs = jobs.Where(j => j.CompanyLink!.CompanyId == companyId);
        if (q.Phrase is { } phrase && phrase.All(char.IsAscii))
        {
            var term = phrase.ToLowerInvariant();
            jobs = jobs.Where(j => j.Title.ToLower().Contains(term) || j.CompanyName.ToLower().Contains(term)
                || j.Description != null && j.Description.ToLower().Contains(term));
        }
        if (q.Company is { } company)
        {
            var term = company.ToLowerInvariant();
            jobs = jobs.Where(j => j.NormalizedCompanyName.Contains(term) || j.CompanyName.ToLower().Contains(term));
        }
        if (q.Location is { } location)
        {
            var term = location.ToLowerInvariant();
            jobs = jobs.Where(j => j.NormalizedLocation != null && j.NormalizedLocation.Contains(term)
                || j.Location != null && j.Location.ToLower().Contains(term));
        }
        if (q.Sources.Length > 0)
            jobs = jobs.Where(j => (from l in db.JobSourceListings join s in db.JobSources on l.JobSourceId equals s.Id
                                    where l.JobId == j.Id && q.Sources.Contains(s.Code) select l.Id).Any());
        if (q.Employment.Length > 0)
        {
            var types = q.Employment.Where(t => t != "Unknown").Select(Enum.Parse<JobEmploymentType>).ToArray();
            var unknown = q.Employment.Contains("Unknown");
            jobs = jobs.Where(j => j.EmploymentType == null ? unknown : types.Contains(j.EmploymentType.Value));
        }
        if (q.Work.Length > 0)
        {
            var work = q.Work.Select(Enum.Parse<JobWorkArrangement>).ToArray();
            jobs = jobs.Where(j => work.Contains(j.WorkArrangement ?? JobWorkArrangement.Unknown));
        }
        return jobs;
    }

    public async Task<JobPage> Browse(string owner, ExplorerQuery query, bool includeIgnored, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        await using var snapshot = await Snapshot(token);
        var matches = new List<Match>();
        var jobs = Candidates(query);
        if (!includeIgnored) jobs = jobs.Where(j => !db.UserJobs.Any(u => u.UserId == owner && u.JobId == j.Id && u.IsIgnored));
        var unicode = query.Phrase != null && !query.Phrase.All(char.IsAscii);
        var rank = query.Sort == "relevance" && query.Phrase != null;
        Guid? cursor = null;
        while (true)
        {
            var batch = await (cursor is Guid after ? jobs.Where(j => j.Id.CompareTo(after) > 0) : jobs)
                .OrderBy(j => j.Id).Take(Batch).Select(j => new
                {
                    j.Id, j.FirstDiscoveredAt, Cached = j.SalaryMin != null || j.SalaryMax != null,
                    Title = unicode || rank ? j.Title : null, Company = unicode || rank ? j.CompanyName : null,
                    Description = unicode ? j.Description : null
                }).ToArrayAsync(token);
            if (batch.Length == 0) break;
            var rows = await Listings(batch.Select(j => j.Id).ToArray(), query.NeedsSalary, query.Eligible.HasValue, token);
            foreach (var j in batch)
            {
                token.ThrowIfCancellationRequested();
                bool Contains(string? value) => value?.Contains(query.Phrase!, StringComparison.OrdinalIgnoreCase) == true;
                var score = Contains(j.Title) ? 2 : Contains(j.Company) ? 1 : 0;
                if (unicode && score == 0 && !Contains(j.Description)) continue;
                var group = rows[j.Id];
                var published = group.Max(r => r.Listing.SourcePublishedAt);
                var date = published.HasValue ? DateOnly.FromDateTime(published.Value.UtcDateTime) : (DateOnly?)null;
                if (query.From.HasValue && !(date >= query.From) || query.To.HasValue && !(date <= query.To)) continue;
                var state = JobLifecycle.Rollup(group.Select(r => lifecycle.Evaluate(r.Listing, r.Code, now)));
                if (!query.States.Contains(state.ToString())) continue;
                decimal? amount = null;
                if (query.NeedsSalary)
                {
                    var pay = Pay(group, j.Cached, now);
                    if (!query.Matches(pay)) continue;
                    amount = query.Comparable(pay);
                }
                if (query.Eligible is bool eligible && (SelectLink(j.Id, group, now) != null) != eligible) continue;
                matches.Add(new(j.Id, published ?? j.FirstDiscoveredAt, j.FirstDiscoveredAt,
                    group.Max(r => r.Listing.LastVerifiedAt), state, score, amount));
            }
            if (batch.Length < Batch) break;
            cursor = batch[^1].Id;
        }

        var pages = (int)Math.Ceiling((double)matches.Count / query.Size);
        var pagination = new Pagination(query.Page, query.Size, matches.Count, pages, query.Page < pages, query.Page > 1);
        if (query.Page > pages) return new([], pagination);
        var ordered = query.Sort switch
        {
            "recentlyDiscovered" => matches.OrderByDescending(m => m.Discovered),
            "recentlyVerified" => matches.OrderByDescending(m => m.Verified),
            "salaryHighToLow" => matches.OrderByDescending(m => m.Amount),
            "salaryLowToHigh" => matches.OrderBy(m => m.Amount == null).ThenBy(m => m.Amount),
            "relevance" => matches.OrderByDescending(m => m.Rank),
            _ => matches.OrderByDescending(m => m.Latest)
        };
        var page = ordered.ThenByDescending(m => m.Latest).ThenBy(m => m.Id)
            .Skip((query.Page - 1) * query.Size).Take(query.Size).ToArray();
        var items = await Load(owner, page.Select(m => m.Id).ToArray(), now, page.ToDictionary(m => m.Id, m => m.State), token);
        return new(page.Select(m => items[m.Id]).ToArray(), pagination);
    }

    public Task<Dictionary<Guid, JobItem>> Summaries(string owner, Guid[] ids, DateTimeOffset now, CancellationToken token) =>
        Load(owner, ids, now, null, token);

    private async Task<Dictionary<Guid, JobItem>> Load(string owner, Guid[] ids, DateTimeOffset now,
        Dictionary<Guid, Availability>? states, CancellationToken token)
    {
        var data = await (from j in db.Jobs.AsNoTracking()
            join mine in Owned(owner) on j.Id equals mine.JobId into matches
            from u in matches.DefaultIfEmpty()
            where ids.Contains(j.Id)
            select new { CompanyId = (Guid?)j.CompanyLink!.CompanyId, Published = (DateTime?)j.CompanyLink.Company.Report!.PublishedAt,
                Personal = new PersonalState(u != null && u.IsSaved, u != null && u.IsIgnored,
                u == null || u.Application == null ? ApplicationStatus.NotApplied : u.Application.Status,
                u != null && u.Application != null), Job = new Job
        {
            Id = j.Id, Title = j.Title, CompanyName = j.CompanyName, Location = j.Location,
            EmploymentType = j.EmploymentType, WorkArrangement = j.WorkArrangement, SalaryMin = j.SalaryMin,
            SalaryMax = j.SalaryMax, FirstDiscoveredAt = j.FirstDiscoveredAt, NormalizedTitle = "", NormalizedCompanyName = ""
        }}).ToArrayAsync(token);
        var evidence = await Listings(ids, true, true, token);
        return data.ToDictionary(x => x.Job.Id, x => Project(x.Job, evidence[x.Job.Id], now,
            x.Personal, states?[x.Job.Id]).Job with { CompanyId = x.CompanyId, CompanyReportAt = x.Published });
    }
}
