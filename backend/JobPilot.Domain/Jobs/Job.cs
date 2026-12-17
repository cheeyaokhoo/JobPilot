namespace JobPilot.Domain.Jobs;

public sealed class Job
{
    public Companies.JobCompany? CompanyLink { get; set; }
    public Guid Id { get; set; }
    public required string Title { get; set; }
    public required string NormalizedTitle { get; set; }
    public required string CompanyName { get; set; }
    public required string NormalizedCompanyName { get; set; }
    public string? Description { get; set; }
    public string? NormalizedDescription { get; set; }
    public string? Location { get; set; }
    public string? NormalizedLocation { get; set; }
    public JobEmploymentType? EmploymentType { get; set; }
    public JobWorkArrangement? WorkArrangement { get; set; }
    public decimal? SalaryMin { get; set; }
    public decimal? SalaryMax { get; set; }
    public string? SalaryCurrency { get; set; }
    public JobSalaryPeriod? SalaryPeriod { get; set; }
    public string? ExperienceLevel { get; set; }
    public string? Category { get; set; }
    public JobStatus Status { get; set; } = JobStatus.Unknown;
    public DateTimeOffset FirstDiscoveredAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum JobStatus { Unknown, Active, Expired, Closed }
public enum JobEmploymentType { FullTime, PartTime, Contract, Internship, Temporary, Freelance }
public enum JobWorkArrangement { Unknown, OnSite, Hybrid, Remote }
public enum JobSalaryPeriod { Monthly, Annual, Hourly }
