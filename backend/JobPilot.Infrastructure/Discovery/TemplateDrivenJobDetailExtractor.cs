using System.Text.RegularExpressions;
using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.Templates;
using Microsoft.Extensions.Options;

namespace JobPilot.Infrastructure.Discovery;

/// <summary>
/// Template-driven extraction of fetched Markdown (the second consumer of the offline templates,
/// next to the future browser extension). Uses the versioned <c>jobstreet.deepseek.v1.json</c>
/// template; values come only from the fetched text. The template is unverified against real
/// JobStreet Markdown because DeepSeek Fetch to JobStreet currently returns HTTP 404.
/// </summary>
public sealed class TemplateDrivenJobDetailExtractor : IJobDetailContentExtractor
{
    private readonly TemplateDrivenExtractor _extractor;

    public TemplateDrivenJobDetailExtractor(IOptions<TemplateOptions> options)
    {
        var configured = options.Value.Directory;
        var directory = Path.IsPathRooted(configured) ? configured : Path.Combine(AppContext.BaseDirectory, configured);
        var catalog = TemplateCatalog.LoadFromDirectory(directory);
        var template = catalog.Values.FirstOrDefault(candidate =>
            candidate.SourceCode == "jobstreet" && candidate.DocumentType == "markdown")
            ?? throw new InvalidOperationException("No jobstreet markdown template was found in " + directory);
        _extractor = new TemplateDrivenExtractor(template);
    }

    public JobDetailExtraction Extract(string markdown, string url, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return new JobDetailExtraction(null, null, null, null, null, null, null, null);

        var document = _extractor.ExtractDetail(markdown);
        var description = document?.Get("description");
        if (!string.IsNullOrWhiteSpace(description)) description = ToPlainText(description);

        return new JobDetailExtraction(
            Description: description,
            SalaryText: document?.Get("salaryText"),
            EmploymentType: document?.Get("employmentType"),
            WorkArrangement: document?.Get("workArrangement"),
            Location: document?.Get("location"),
            PostedText: document?.Get("postedText"),
            PublishedAt: RelativePostedAtParser.Parse(document?.Get("postedText"), nowUtc),
            Category: document?.Get("category"));
    }

    private static string? ToPlainText(string markdown)
    {
        var text = Regex.Replace(markdown, @"!\[[^\]]*\]\([^)]*\)", " ");
        text = Regex.Replace(text, @"\[(?<text>[^\]]*)\]\([^)]*\)", "${text}");
        text = Regex.Replace(text, @"(?m)^\s{0,3}#{1,6}\s*", "");
        text = Regex.Replace(text, @"(?m)^\s*[-*+]\s+", "");
        text = Regex.Replace(text, @"\*\*(?<text>[^*]+)\*\*", "${text}");
        text = Regex.Replace(text, @"\*(?<text>[^*\n]+)\*", "${text}");
        text = Regex.Replace(text, @"`{1,3}(?<text>[^`]*)`{1,3}", "${text}");
        text = Regex.Replace(text, @"<[^>]+>", " ");
        text = Regex.Replace(text, @"[ \t]+", " ");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");

        // Strip the JobStreet page chrome that the fetch provider keeps in the Markdown and stop
        // before the boilerplate sections (observed in the two real JobStreet samples).
        var lines = text.Split('\n').Select(line => line.TrimEnd()).ToList();
        var boilerplate = new[] { "Employer questions", "Company profile", "Company information", "Report this job advert" };
        var start = 0;
        while (start < lines.Count && (string.IsNullOrWhiteSpace(lines[start])
            || lines[start].Trim().Equals("Skip to content", StringComparison.OrdinalIgnoreCase)
            || lines[start].Trim().Equals("Responsive hirer", StringComparison.OrdinalIgnoreCase)))
            start++;
        var end = lines.Count;
        for (var index = start; index < lines.Count; index++)
        {
            if (boilerplate.Any(marker => lines[index].Trim().StartsWith(marker, StringComparison.OrdinalIgnoreCase)))
            {
                end = index;
                break;
            }
        }
        var body = string.Join('\n', lines.Skip(start).Take(Math.Max(0, end - start))).Trim();
        return body.Length == 0 ? null : body;
    }
}

/// <summary>Location of the hosted extraction templates (configuration section Discovery:Templates).</summary>
public sealed class TemplateOptions
{
    public string Directory { get; set; } = "Discovery/Templates";
}
