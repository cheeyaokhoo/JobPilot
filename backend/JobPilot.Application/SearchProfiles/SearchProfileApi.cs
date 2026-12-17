namespace JobPilot.Application.SearchProfiles;

public static class SearchProfileApi
{
    public static SearchProfileResponse ToSearchProfileResponse(JobPilot.Domain.SearchProfiles.SearchProfile profile) => new(
        profile.Id, profile.IsEnabled, profile.MinimumSalary, profile.MaximumSalary, profile.SalaryCurrency, profile.SalaryPeriod,
        profile.HighestEducation, profile.FieldOfStudy, profile.YearsOfExperience,
        // Timestamps are stored as UTC; SQLite reads them back with an unspecified kind, so mark them UTC for JSON ("Z").
        DateTime.SpecifyKind(profile.CreatedAt, DateTimeKind.Utc), DateTime.SpecifyKind(profile.UpdatedAt, DateTimeKind.Utc),
        profile.Keywords.Select(x => new SearchKeywordResponse(x.Keyword, x.Type)).ToArray(),
        profile.Locations.Select(x => new SearchLocationResponse(x.CountryCode, x.State, x.City)).ToArray(),
        profile.Skills.Select(x => x.SkillName).ToArray(), profile.EmploymentTypes.Select(x => x.Type).ToArray(), profile.WorkArrangements.Select(x => x.Type).ToArray());

    public static Dictionary<string, string[]> ValidateSearchProfile(SearchProfileRequest? request)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string field, string message) { if (!errors.TryGetValue(field, out var list)) errors[field] = list = []; list.Add(message); }
        if (request is null)
        {
            Add("request", "A Search Profile request body is required.");
            return errors.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.Ordinal);
        }
        var prefs = request.JobPreferences;
        var background = request.ProfessionalBackground;
        if (prefs is null) Add("jobPreferences", "Job preferences are required.");
        if (background is null) Add("professionalBackground", "Professional background is required.");
        if (prefs is not null)
        {
            ValidateSalary(prefs.MinimumSalary, "jobPreferences.minimumSalary", Add);
            ValidateSalary(prefs.MaximumSalary, "jobPreferences.maximumSalary", Add);
            if (prefs.MinimumSalary.HasValue && prefs.MaximumSalary.HasValue && prefs.MinimumSalary > prefs.MaximumSalary) Add("jobPreferences.maximumSalary", "Maximum salary must be at least minimum salary.");
            var currency = prefs.SalaryCurrency ?? "MYR";
            if (!System.Text.RegularExpressions.Regex.IsMatch(currency, "^[A-Za-z]{3}$")) Add("jobPreferences.salaryCurrency", "Currency must be three letters.");
            if (prefs.SalaryPeriod.HasValue && !Enum.IsDefined(prefs.SalaryPeriod.Value)) Add("jobPreferences.salaryPeriod", "Salary period is invalid.");
            foreach (var value in prefs.EmploymentTypes ?? []) if (!Enum.IsDefined(value)) Add("jobPreferences.employmentTypes", "Employment type is invalid.");
            foreach (var value in prefs.WorkArrangements ?? []) if (!Enum.IsDefined(value)) Add("jobPreferences.workArrangements", "Work arrangement is invalid.");
        }
        if (background is not null)
        {
            if (background.HighestEducation.HasValue && !Enum.IsDefined(background.HighestEducation.Value)) Add("professionalBackground.highestEducation", "Education value is invalid.");
            if (background.FieldOfStudy?.Length > 120) Add("professionalBackground.fieldOfStudy", "Field of study cannot exceed 120 characters.");
            if (background.YearsOfExperience is < 0 or > MaximumYearsOfExperience) Add("professionalBackground.yearsOfExperience", "Experience must be between 0 and 60.");
            else if (background.YearsOfExperience is { } years && !HasAtMostDecimalPlaces(years, 1)) Add("professionalBackground.yearsOfExperience", "Experience can have at most 1 decimal place.");
            var skills = (background.Skills ?? []).Select(x => x?.Trim() ?? "").ToArray();
            if (skills.Any(string.IsNullOrWhiteSpace)) Add("professionalBackground.skills", "Skills cannot be empty.");
            if (skills.Any(x => x.Length > 80)) Add("professionalBackground.skills", "Skills cannot exceed 80 characters.");
            if (skills.Where(x => x.Length > 0).GroupBy(x => x, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) Add("professionalBackground.skills", "Skills must be unique.");
        }
        if (request.Keywords?.Any(x => x is null) == true) Add("keywords", "Keywords cannot contain null entries.");
        var keywords = (request.Keywords ?? []).Where(x => x is not null).Select(x => (Keyword: x.Keyword?.Trim() ?? "", x.Type)).ToArray();
        if (keywords.Any(x => x.Keyword.Length == 0 || x.Keyword.Length > 100 || !Enum.IsDefined(x.Type))) Add("keywords", "Keywords must be 1 to 100 characters and use a valid type.");
        if (keywords.Where(x => x.Keyword.Length > 0).GroupBy(x => x.Keyword, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) Add("keywords", "Keywords must be unique across Include and Exclude.");
        if (request.Locations?.Any(x => x is null) == true) Add("locations", "Locations cannot contain null entries.");
        var locations = (request.Locations ?? []).Where(x => x is not null).Select(x => (Country: x.CountryCode?.Trim().ToUpperInvariant() ?? "", State: x.State?.Trim() ?? "", City: x.City?.Trim() ?? "")).ToArray();
        if (locations.Any(x => !IsIsoCountryCode(x.Country) || (x.State.Length == 0 && x.City.Length == 0) || x.State.Length > 120 || x.City.Length > 120)) Add("locations", "Each location needs a valid ISO alpha-2 country code and a state or city within field limits.");
        if (locations.GroupBy(x => $"{x.Country}|{x.State}|{x.City}", StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) Add("locations", "Locations must be unique.");
        if (prefs?.EmploymentTypes?.GroupBy(x => x).Any(g => g.Count() > 1) == true) Add("jobPreferences.employmentTypes", "Employment types must be unique.");
        if (prefs?.WorkArrangements?.GroupBy(x => x).Any(g => g.Count() > 1) == true) Add("jobPreferences.workArrangements", "Work arrangements must be unique.");
        return errors.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.Ordinal);
    }

    // Matches the database columns: salary decimal(12,2), experience decimal(4,1). SQLite stores decimals as TEXT and
    // does not enforce precision, and PostgreSQL silently rounds extra decimal places, so the API must reject them.
    public const decimal MaximumSalary = 9_999_999_999.99m;
    public const decimal MaximumYearsOfExperience = 60m;

    private static void ValidateSalary(decimal? salary, string field, Action<string, string> add)
    {
        if (salary is not { } value) return;
        if (value < 0) add(field, "Salary cannot be negative.");
        else if (value > MaximumSalary) add(field, "Salary cannot exceed 9,999,999,999.99.");
        else if (!HasAtMostDecimalPlaces(value, 2)) add(field, "Salary can have at most 2 decimal places.");
    }

    // Compares numerically, so trailing zeros such as 5000.000 are accepted as 5000.
    private static bool HasAtMostDecimalPlaces(decimal value, int places) => decimal.Round(value, places) == value;

    private static bool IsIsoCountryCode(string value)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(value, "^[A-Z]{2}$")) return false;
        try { _ = new System.Globalization.RegionInfo(value); return true; }
        catch (ArgumentException) { return false; }
    }
}
