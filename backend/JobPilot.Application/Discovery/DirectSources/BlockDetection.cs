namespace JobPilot.Application.Discovery.DirectSources;

public enum FetchClassification { Ok, Gone, Transient, Blocked, Failed }

/// <summary>
/// Classifies a direct-source response. 401/403/429, Cloudflare/bot challenge pages, CAPTCHA forms
/// and login redirects stop the source for this run (no bypass of any kind is attempted). 404/410
/// mean the job page is gone. 408/5xx are transient and may be retried with back-off.
/// </summary>
public static class BlockDetection
{
    private static readonly string[] ChallengeMarkers =
    [
        "Just a moment...",
        "cf-chl-",
        "__cf_chl_",
        "Attention Required! | Cloudflare",
        "Verify you are human",
        "verify you are human",
        "Additional Verification Required",
        "Enable JavaScript and cookies to continue",
        "class=\"g-recaptcha\"",
        "class=\"h-captcha\"",
        "cf-turnstile"
    ];

    private static readonly string[] LoginPathMarkers = ["/login", "/sign-in", "/signin", "/jobseeker-login", "/auth/"];

    public static (FetchClassification Classification, string? Reason) Classify(int statusCode, Uri requestedUri, Uri? finalUri, string? body)
    {
        if (statusCode is 401 or 403) return (FetchClassification.Blocked, $"HTTP {statusCode} from {requestedUri.Host}");
        if (statusCode == 429) return (FetchClassification.Blocked, $"HTTP 429 rate limit from {requestedUri.Host}");
        if (finalUri is not null && IsLoginRedirect(requestedUri, finalUri))
            return (FetchClassification.Blocked, $"redirected to a login page ({finalUri.AbsolutePath})");
        if (statusCode is 404 or 410) return (FetchClassification.Gone, $"HTTP {statusCode}");
        if (statusCode == 408 || statusCode >= 500) return (FetchClassification.Transient, $"HTTP {statusCode}");
        if (statusCode < 200 || statusCode >= 300) return (FetchClassification.Failed, $"HTTP {statusCode}");
        var marker = FindChallengeMarker(body);
        if (marker is not null) return (FetchClassification.Blocked, $"challenge/CAPTCHA page detected ({marker})");
        return (FetchClassification.Ok, null);
    }

    public static string? FindChallengeMarker(string? body)
    {
        if (string.IsNullOrEmpty(body)) return null;
        // Challenge interstitials are small; scanning only the head keeps large sitemaps cheap and
        // avoids matching unrelated script text deep inside normal pages.
        var head = body.Length > 20_000 ? body[..20_000] : body;
        foreach (var marker in ChallengeMarkers)
        {
            if (head.Contains(marker, StringComparison.Ordinal)) return marker;
        }
        return null;
    }

    private static bool IsLoginRedirect(Uri requested, Uri final)
    {
        if (Uri.Compare(requested, final, UriComponents.HttpRequestUrl, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0)
            return false;
        var path = final.AbsolutePath;
        return LoginPathMarkers.Any(marker => path.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}
