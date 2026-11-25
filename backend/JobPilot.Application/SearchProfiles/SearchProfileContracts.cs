using JobPilot.Domain.SearchProfiles;

namespace JobPilot.Application.SearchProfiles;

public sealed record SearchProfileRequest(bool? IsEnabled, JobPreferencesRequest? JobPreferences, IReadOnlyList<SearchKeywordRequest>? Keywords, IReadOnlyList<SearchLocationRequest>? Locations, ProfessionalBackgroundRequest? ProfessionalBackground);
public sealed record JobPreferencesRequest(decimal? MinimumSalary, decimal? MaximumSalary, string? SalaryCurrency, SalaryPeriod? SalaryPeriod, IReadOnlyList<EmploymentType>? EmploymentTypes, IReadOnlyList<WorkArrangement>? WorkArrangements);
public sealed record SearchKeywordRequest(string? Keyword, KeywordType Type);
public sealed record SearchLocationRequest(string? CountryCode, string? State, string? City);
public sealed record ProfessionalBackgroundRequest(HighestEducation? HighestEducation, string? FieldOfStudy, decimal? YearsOfExperience, IReadOnlyList<string>? Skills);

public sealed record SearchProfileResponse(Guid Id, bool IsEnabled, decimal? MinimumSalary, decimal? MaximumSalary, string SalaryCurrency, SalaryPeriod SalaryPeriod, HighestEducation? HighestEducation, string? FieldOfStudy, decimal? YearsOfExperience, DateTime CreatedAt, DateTime UpdatedAt, IReadOnlyList<SearchKeywordResponse> Keywords, IReadOnlyList<SearchLocationResponse> Locations, IReadOnlyList<string> Skills, IReadOnlyList<EmploymentType> EmploymentTypes, IReadOnlyList<WorkArrangement> WorkArrangements);
public sealed record SearchKeywordResponse(string Keyword, KeywordType Type);
public sealed record SearchLocationResponse(string CountryCode, string? State, string? City);
