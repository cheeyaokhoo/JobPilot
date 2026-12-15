using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public sealed record StructuredSalary(string? Min, string? Max, string? Currency, string? Unit, string? Fixed = null)
{
    public static StructuredSalary? Create(string? min, string? max, string? currency, string? unit, string? fixedValue = null) =>
        new[] { min, max, currency, unit, fixedValue }.All(string.IsNullOrWhiteSpace) ? null : new(min, max, currency, unit, fixedValue);
}

public enum SalaryQuality { NotDisclosed, Unknown, Suspicious, Reliable, Conflicting }
public enum SalaryReason
{
    StructuredTextConflict, MixedCurrency, ConflictingPeriod, CrossSourceConflict, AmbiguousSalary,
    MissingCurrency, UnsupportedCurrency, MissingPeriod, InvalidRange, InvalidAmount, MultipleNumbers,
    PossibleSupplement, LegacyEvidenceIncomplete, SuspiciousMonthlyAmount
}

public sealed record SalaryEvidence(decimal? Minimum, decimal? Maximum, string? Currency, JobSalaryPeriod? Period,
    SalaryQuality Quality, IReadOnlyList<SalaryReason> Reasons)
{
    public bool ComparableTo(SalaryEvidence other) => Quality == SalaryQuality.Reliable &&
        other.Quality == SalaryQuality.Reliable && Currency == other.Currency && Period == other.Period;

    public static SalaryEvidence Evaluate(decimal? min, decimal? max, string? currency, JobSalaryPeriod? period,
        bool disclosed, HashSet<SalaryReason> reasons, decimal? monthlyReviewBelow = null)
    {
        if (min > max) reasons.Add(SalaryReason.InvalidRange);
        if (min <= 0 || max <= 0) reasons.Add(SalaryReason.InvalidAmount);
        var amount = min.HasValue || max.HasValue || reasons.Contains(SalaryReason.InvalidAmount);
        if (amount && currency == null) reasons.Add(SalaryReason.MissingCurrency);
        if (amount && period == null) reasons.Add(SalaryReason.MissingPeriod);
        if (currency == "MYR" && period == JobSalaryPeriod.Monthly && (min ?? max) < monthlyReviewBelow)
            reasons.Add(SalaryReason.SuspiciousMonthlyAmount);
        var quality = !disclosed ? SalaryQuality.NotDisclosed
            : reasons.Overlaps([SalaryReason.MixedCurrency, SalaryReason.ConflictingPeriod, SalaryReason.StructuredTextConflict])
                ? SalaryQuality.Conflicting
            : !amount ? SalaryQuality.Unknown
            : reasons.Count != 0 ? SalaryQuality.Suspicious : SalaryQuality.Reliable;
        return new(min, max, currency, period, quality, reasons.Order().ToArray());
    }
}

public sealed record SalaryCandidate(string Key, Guid ListingId, SalaryEvidence Evidence, bool Detail, bool Current,
    string? PublishedText = null, StructuredSalary? Structured = null, string? Origin = null);
public sealed record SalarySelection(SalaryEvidence Evidence, Guid? ListingId, SalaryCandidate? Winner = null)
{
    public static SalarySelection Select(IEnumerable<SalaryCandidate> candidates)
    {
        var rows = candidates.OrderByDescending(x => x.Evidence.Quality == SalaryQuality.Conflicting ? -1 : (int)x.Evidence.Quality)
            .ThenByDescending(x => x.Detail).ThenByDescending(x => x.Current)
            .ThenBy(x => x.Key, StringComparer.Ordinal).ToArray();
        if (rows.Length == 0) return new(JobListingNormalizer.ParseSalary(null), null);
        var best = rows[0];
        var reliable = rows.Where(x => x.Evidence.Quality == SalaryQuality.Reliable).ToArray();
        static bool Conflict(SalaryEvidence a, SalaryEvidence b) =>
            !a.ComparableTo(b) || a.Maximum < b.Minimum || b.Maximum < a.Minimum;
        var conflicts = from a in reliable from b in reliable
                        where Conflict(a.Evidence, b.Evidence) select (a, b);
        bool Preferred(SalaryCandidate x) => x.Detail == best.Detail && x.Current == best.Current;
        if (conflicts.Any(pair => Preferred(pair.a) && Preferred(pair.b)))
            return new(new(null, null, null, null, SalaryQuality.Conflicting, [SalaryReason.CrossSourceConflict]), null);
        return new(conflicts.Any() ? best.Evidence with { Reasons = [SalaryReason.CrossSourceConflict] }
            : best.Evidence, best.ListingId, best);
    }
}
