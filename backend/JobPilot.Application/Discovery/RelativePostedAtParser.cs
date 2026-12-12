using System.Globalization;
using System.Text.RegularExpressions;

namespace JobPilot.Application.Discovery;

/// <summary>
/// Converts SerpApi/Google Jobs relative posting ages ("3 days ago", "just posted", "30+ days ago")
/// into a UTC timestamp. The raw text is retained separately by the caller; values that cannot be
/// converted return null instead of being guessed.
/// </summary>
public static partial class RelativePostedAtParser
{
    public static DateTimeOffset? Parse(string? text, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = text.Trim();

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var absolute))
            return absolute;

        var normalized = value.ToLowerInvariant();
        if (normalized is "just posted" or "just now" or "today" or "posted today" or "new")
            return nowUtc;
        if (normalized is "yesterday" or "posted yesterday")
            return nowUtc.AddDays(-1);

        var match = RelativePattern().Match(normalized);
        if (!match.Success) return null;
        var amount = int.Parse(match.Groups["amount"].Value, CultureInfo.InvariantCulture);
        var unit = match.Groups["unit"].Value;
        return unit switch
        {
            "minute" => nowUtc.AddMinutes(-amount),
            "hour" => nowUtc.AddHours(-amount),
            "day" => nowUtc.AddDays(-amount),
            "week" => nowUtc.AddDays(-7 * amount),
            "month" => nowUtc.AddDays(-30 * amount),
            "year" => nowUtc.AddDays(-365 * amount),
            _ => null
        };
    }

    [GeneratedRegex(@"(?<amount>\d+)\s*\+?\s*(?<unit>minute|hour|day|week|month|year)s?\s+ago", RegexOptions.CultureInvariant)]
    private static partial Regex RelativePattern();
}
