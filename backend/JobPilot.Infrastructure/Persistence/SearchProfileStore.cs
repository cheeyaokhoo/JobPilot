using System.Data;
using JobPilot.Application.SearchProfiles;
using JobPilot.Domain.SearchProfiles;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Persistence;

public sealed class SearchProfileStore(JobPilotDbContext db)
{
    public Task<SearchProfile?> GetAsync(string userId, CancellationToken cancellationToken = default) =>
        db.SearchProfiles.AsNoTracking().Include(x => x.Keywords).Include(x => x.Locations).Include(x => x.Skills)
            .Include(x => x.EmploymentTypes).Include(x => x.WorkArrangements)
            .SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);

    /// <summary>Creates or fully replaces the user's profile.</summary>
    /// <exception cref="SearchProfileConflictException">Another save for the same user won a race. Other failures propagate unchanged.</exception>
    public async Task<(SearchProfile Profile, bool Created)> ReplaceAsync(string userId, SearchProfileRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            return await ReplaceCoreAsync(userId, request, cancellationToken);
        }
        catch (Exception exception) when (SearchProfileConflict.IsConflict(exception))
        {
            throw new SearchProfileConflictException(exception);
        }
    }

    private async Task<(SearchProfile Profile, bool Created)> ReplaceCoreAsync(string userId, SearchProfileRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var profile = await db.SearchProfiles.Include(x => x.Keywords).Include(x => x.Locations).Include(x => x.Skills)
            .Include(x => x.EmploymentTypes).Include(x => x.WorkArrangements)
            .SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        var created = profile is null;
        var now = DateTime.UtcNow;
        profile ??= new SearchProfile { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
        profile.IsEnabled = request.IsEnabled ?? true;
        profile.MinimumSalary = request.JobPreferences!.MinimumSalary;
        profile.MaximumSalary = request.JobPreferences.MaximumSalary;
        profile.SalaryCurrency = (request.JobPreferences.SalaryCurrency ?? "MYR").Trim().ToUpperInvariant();
        profile.SalaryPeriod = request.JobPreferences.SalaryPeriod ?? SalaryPeriod.Monthly;
        profile.HighestEducation = request.ProfessionalBackground!.HighestEducation;
        profile.FieldOfStudy = Clean(request.ProfessionalBackground.FieldOfStudy);
        profile.YearsOfExperience = request.ProfessionalBackground.YearsOfExperience;
        profile.UpdatedAt = now;
        profile.Keywords = (request.Keywords ?? []).Select(x => new SearchKeyword { SearchProfileId = profile.Id, Keyword = x.Keyword!.Trim(), Type = x.Type }).ToList();
        profile.Locations = (request.Locations ?? []).Select(x => new SearchLocation { SearchProfileId = profile.Id, CountryCode = x.CountryCode!.Trim().ToUpperInvariant(), State = Clean(x.State), City = Clean(x.City) }).ToList();
        profile.Skills = (request.ProfessionalBackground.Skills ?? []).Select(x => new SearchSkill { SearchProfileId = profile.Id, SkillName = x.Trim() }).ToList();
        profile.EmploymentTypes = (request.JobPreferences.EmploymentTypes ?? []).Select(x => new SearchEmploymentType { SearchProfileId = profile.Id, Type = x }).ToList();
        profile.WorkArrangements = (request.JobPreferences.WorkArrangements ?? []).Select(x => new SearchWorkArrangement { SearchProfileId = profile.Id, Type = x }).ToList();
        if (created) db.SearchProfiles.Add(profile);
        await db.SaveChangesAsync(cancellationToken);
        // Read back inside the transaction, so a failure here can't be mistaken for a lost race after the save committed.
        var saved = (await GetAsync(userId, cancellationToken))!;
        await transaction.CommitAsync(cancellationToken);
        return (saved, created);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
