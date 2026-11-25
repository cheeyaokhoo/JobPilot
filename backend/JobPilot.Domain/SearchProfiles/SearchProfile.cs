namespace JobPilot.Domain.SearchProfiles;

public sealed class SearchProfile
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public bool IsEnabled { get; set; } = true;
    public decimal? MinimumSalary { get; set; }
    public decimal? MaximumSalary { get; set; }
    public string SalaryCurrency { get; set; } = "MYR";
    public SalaryPeriod SalaryPeriod { get; set; } = SalaryPeriod.Monthly;
    public HighestEducation? HighestEducation { get; set; }
    public string? FieldOfStudy { get; set; }
    public decimal? YearsOfExperience { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<SearchKeyword> Keywords { get; set; } = [];
    public List<SearchLocation> Locations { get; set; } = [];
    public List<SearchSkill> Skills { get; set; } = [];
    public List<SearchEmploymentType> EmploymentTypes { get; set; } = [];
    public List<SearchWorkArrangement> WorkArrangements { get; set; } = [];
}

public sealed class SearchKeyword { public Guid Id { get; set; } public Guid SearchProfileId { get; set; } public required string Keyword { get; set; } public KeywordType Type { get; set; } }
public sealed class SearchLocation { public Guid Id { get; set; } public Guid SearchProfileId { get; set; } public required string CountryCode { get; set; } public string? State { get; set; } public string? City { get; set; } }
public sealed class SearchSkill { public Guid Id { get; set; } public Guid SearchProfileId { get; set; } public required string SkillName { get; set; } }
public sealed class SearchEmploymentType { public Guid Id { get; set; } public Guid SearchProfileId { get; set; } public EmploymentType Type { get; set; } }
public sealed class SearchWorkArrangement { public Guid Id { get; set; } public Guid SearchProfileId { get; set; } public WorkArrangement Type { get; set; } }

public enum SalaryPeriod { Monthly, Annual }
public enum HighestEducation { Secondary, Diploma, Bachelor, Master, Doctorate, Other }
public enum KeywordType { Include, Exclude }
public enum EmploymentType { FullTime, PartTime, Contract, Internship, Temporary, Freelance }
public enum WorkArrangement { OnSite, Hybrid, Remote }
