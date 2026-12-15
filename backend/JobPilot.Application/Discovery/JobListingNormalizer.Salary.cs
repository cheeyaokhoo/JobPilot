using System.Globalization;
using System.Text.RegularExpressions;
using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public static partial class JobListingNormalizer
{
    private const string PayNumber = @"(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d{1,2})?[kK]?";
    private const string CurrencyToken = @"(?<![A-Za-z])(?:MYR|RM|USD|SGD|EUR|GBP|AUD|CNY|JPY|INR|CAD|HKD|IDR|THB)(?![A-Za-z])|[$€£¥]";
    private const string PeriodToken = @"\b(?:hourly|hours?|hrs?|monthly|months?|annually|annual|yearly|years?|day|daily|week|weekly)\b";
    private const RegexOptions Flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    public static SalaryEvidence ParseSalary(string? text, StructuredSalary? fields = null,
        bool legacy = false, decimal? monthlyReviewBelow = null)
    {
        var reasons = new HashSet<SalaryReason>();
        var value = text?.Trim() ?? "";
        if (legacy) reasons.Add(SalaryReason.LegacyEvidenceIncomplete);
        decimal? Number(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            raw = raw.Trim();
            var scale = raw.EndsWith("k", StringComparison.OrdinalIgnoreCase) ? 1000m : 1m;
            if (Regex.IsMatch(raw, "^[-+]?" + PayNumber + "$", Flags) &&
                decimal.TryParse(raw.TrimEnd('k','K'), NumberStyles.Number, CultureInfo.InvariantCulture, out var n) &&
                Math.Abs(n) < 1000000000000m / scale) return n * scale;
            reasons.Add(SalaryReason.InvalidAmount);
            return null;
        }
        string? Currency(string? code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;
            var token = code.Trim().ToUpperInvariant();
            if (token == "RM") return "MYR";
            if (token is "MYR" or "SGD" or "USD") return token;
            reasons.Add(SalaryReason.UnsupportedCurrency);
            return token.Length == 3 ? token : null;
        }
        static JobSalaryPeriod? Period(string? token) => token?.ToLowerInvariant() switch
        {
            "hour" or "hours" or "hourly" or "hr" or "hrs" => JobSalaryPeriod.Hourly,
            "month" or "months" or "monthly" => JobSalaryPeriod.Monthly,
            "year" or "years" or "yearly" or "annual" or "annually" => JobSalaryPeriod.Annual,
            _ => null
        };

        var currencies = Regex.Matches(value, CurrencyToken, Flags).Select(m => Currency(m.Value)).Distinct().ToArray();
        var periods = Regex.Matches(value, PeriodToken, Flags).Select(m => Period(m.Value)).Distinct().ToArray();
        if (currencies.Length > 1) reasons.Add(SalaryReason.MixedCurrency);
        if (periods.Length > 1) reasons.Add(SalaryReason.ConflictingPeriod);
        var currency = currencies.Length == 1 ? currencies[0] : null;
        var period = periods.Length == 1 ? periods[0] : null;
        decimal? min = null, max = null;
        var supplement = Regex.IsMatch(value, @"\b(?:allowances?|bonuses|bonus|commissions?|incentives?)\b", Flags);
        if (supplement) reasons.Add(SalaryReason.PossibleSupplement);
        if (value.Length > 0)
        {
            var body = Regex.Replace(value, CurrencyToken, " ", Flags);
            body = Regex.Replace(body, @"(?:(?:\bper|\ba|\ban|/)\s*)?" + PeriodToken, " ", Flags).Trim();
            var match = Regex.Match(body,
                @"^(?:(?<lower>from|starting at|at least|min(?:imum)?|>=)|(?<upper>up to|upto|at most|max(?:imum)?|<=))?\s*" +
                @"(?<first>-?\s*" + PayNumber + @")\s*(?:(?:[-–—]|\bto\b)\s*(?<last>-?\s*" + PayNumber +
                @")|(?<lower>\+|and above|or more|onwards))?$", Flags);
            if (match.Success && !supplement)
            {
                var first = Number(match.Groups["first"].Value.Replace(" ", ""));
                var lower = match.Groups["lower"].Success;
                var upper = match.Groups["upper"].Success;
                if (match.Groups["last"].Success && (lower || upper) || lower && upper)
                    reasons.Add(SalaryReason.AmbiguousSalary);
                else
                {
                    min = upper ? null : first;
                    max = lower ? null : match.Groups["last"].Success
                        ? Number(match.Groups["last"].Value.Replace(" ", "")) : first;
                }
            }
            else if (Regex.IsMatch(body, @"\d"))
            {
                if (Regex.IsMatch(body, @"\d\s*(?:m|mil|p\.?m\.?|pa)\b", Flags))
                    reasons.Add(SalaryReason.AmbiguousSalary);
                else
                {
                    if (Regex.Matches(body, @"\d[\d,.]*").Count > 1) reasons.Add(SalaryReason.MultipleNumbers);
                    reasons.Add(SalaryReason.InvalidAmount);
                }
            }
            else if (fields is null) reasons.Add(SalaryReason.AmbiguousSalary);
        }
        if (fields is not null)
        {
            var unit = Period(fields.Unit?.Trim());
            var code = Currency(fields.Currency);
            // A schema.org point value alongside a range is not a missing endpoint.
            var fixedOnly = string.IsNullOrWhiteSpace(fields.Min) && string.IsNullOrWhiteSpace(fields.Max);
            var low = Number(fixedOnly ? fields.Fixed : fields.Min);
            var high = fixedOnly ? low : Number(fields.Max);
            if (periods.Length == 1 && fields.Unit is not null && period != unit ||
                currencies.Length == 1 && fields.Currency != null && code != currency ||
                min.HasValue && low.HasValue && min != low || max.HasValue && high.HasValue && max != high)
                reasons.Add(SalaryReason.StructuredTextConflict);
            (min, max, currency, period) = (low, high, code, unit);
        }
        return SalaryEvidence.Evaluate(min, max, currency, period, fields != null || value.Length > 0,
            reasons, monthlyReviewBelow);
    }
}
