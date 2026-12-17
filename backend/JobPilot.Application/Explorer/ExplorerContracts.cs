using JobPilot.Application.Discovery;
using JobPilot.Application.PersonalJobs;
using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Explorer;

public sealed record PlatformOption(string Code, string Name);
public sealed record ExplorerOptions(PlatformOption[] Sources, string[] EmploymentTypes, string[] WorkArrangements,
    string[] Availability, string[] SalaryCurrencies, string[] SalaryPeriods, string[] SalaryQualities,
    string[] Sorts, int DefaultPageSize = 20, int MaxPageSize = 100)
{
    public static ExplorerOptions Create(PlatformOption[] sources) => new(sources,
        [.. Enum.GetNames<JobEmploymentType>(), "Unknown"], Enum.GetNames<JobWorkArrangement>(),
        Enum.GetNames<Discovery.Availability>(), ["MYR", "USD", "SGD"], Enum.GetNames<JobSalaryPeriod>(),
        Enum.GetNames<SalaryQuality>(), ["latest", "recentlyDiscovered", "recentlyVerified",
            "salaryHighToLow", "salaryLowToHigh", "relevance"]);
}

public sealed record ExplorerQuery(string? Phrase, string? Company, string? Location,
    string[] Employment, string[] Work, string[] Sources, string[] States, DateOnly? From, DateOnly? To,
    bool? Eligible, string[] Qualities, decimal? Min, decimal? Max, string Currency, string Period,
    bool IncludeUndisclosed, string Sort, int Page, int Size, Guid? CompanyId = null)
{
    public bool Numeric => Min.HasValue || Max.HasValue;
    public bool NeedsSalary => Numeric || Qualities.Length > 0 || Sort is "salaryHighToLow" or "salaryLowToHigh";

    public decimal? Comparable(JobPay pay) =>
        pay.Quality == SalaryQuality.Reliable && pay.Currency == Currency && pay.Period?.ToString() == Period
            ? pay.Minimum ?? pay.Maximum : null;

    public bool Matches(JobPay pay)
    {
        if (Qualities.Length > 0 && !Qualities.Contains(pay.Quality.ToString())) return false;
        if (!Numeric) return true;
        if (pay.Quality == SalaryQuality.NotDisclosed) return IncludeUndisclosed;
        return Comparable(pay) != null && !((pay.Maximum ?? pay.Minimum) < Min || (pay.Minimum ?? pay.Maximum) > Max);
    }
}

public sealed record JobPay(decimal? Minimum, decimal? Maximum, string? Currency, JobSalaryPeriod? Period,
    SalaryQuality Quality, string? OriginalText, IReadOnlyList<SalaryReason> Reasons);
public sealed record JobItem(Guid Id, string Title, string CompanyName, string? Location,
    JobEmploymentType? EmploymentType, JobWorkArrangement WorkArrangement, JobPay Salary, Availability Availability,
    DateTime? PublishedAt, DateTime FirstDiscoveredAt, DateTime? LastVerifiedAt, string[] Sources, bool HasEligibleApplicationUrl,
    PersonalState Personal, Guid? CompanyId = null, DateTime? CompanyReportAt = null);
public sealed record ListingInfo(string Source, Availability Availability, DateTime? ExpiresAt);
public sealed record ApplyLink(string Url, string Source, Destination Category, Availability Availability, bool Verified);
public sealed record JobDetail(JobItem Job, string? Description, ListingInfo[] Listings, ApplyLink? Application,
    string Commute = "NotCalculated");
public sealed record Pagination(int Page, int PageSize, int TotalItems, int TotalPages, bool HasNextPage, bool HasPreviousPage);
public sealed record JobPage(JobItem[] Items, Pagination Pagination);

public interface IJobExplorer
{
    Task<ExplorerOptions> Options(CancellationToken token);
    Task<JobDetail?> Detail(string owner, Guid id, CancellationToken token);
    Task<JobPage> Browse(string owner, ExplorerQuery query, bool includeIgnored, CancellationToken token);
    Task<Dictionary<Guid, JobItem>> Summaries(string owner, Guid[] ids, DateTimeOffset now, CancellationToken token);
}
