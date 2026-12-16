using System.Globalization;
using System.Text.RegularExpressions;
using JobPilot.Application.Explorer;

internal static class ExplorerEndpoints
{
    public static void MapExplorer(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/jobs").WithTags("Job Explorer").RequireAuthorization();
        group.MapGet("", Browse).WithName("BrowseJobs").Produces<JobPage>().ProducesValidationProblem().ProducesProblem(401);
        group.MapGet("/filter-options", async (HttpRequest request, IJobExplorer reader, CancellationToken token) =>
            request.Query.Count > 0 ? Invalid("query") : Results.Ok(await reader.Options(token)))
            .WithName("JobFilterOptions").Produces<ExplorerOptions>().ProducesValidationProblem().ProducesProblem(401);
        group.MapGet("/{id}", async (string id, HttpRequest request, IJobExplorer reader,
            JobPilot.Infrastructure.Commute.Commutes commute, CancellationToken token) =>
        {
            if (request.Query.Count > 0) return Invalid("query");
            if (!Guid.TryParseExact(id, "D", out var key)) return Invalid("id");
            return await reader.Detail(request.Owner(), key, token) is { } result ? Results.Ok(result with
            {
                Commute = (await commute.States(request.Owner(), [key], token)).GetValueOrDefault(key, "Unavailable")
            }) :
                Results.Problem(statusCode: 404, title: "Job not found.",
                    extensions: new Dictionary<string, object?> { ["code"] = "JOB_NOT_FOUND" });
        }).WithName("JobDetail").Produces<JobDetail>().ProducesValidationProblem().ProducesProblem(401).ProducesProblem(404);
    }

    private static IResult Invalid(string key) => Results.ValidationProblem(new Dictionary<string, string[]>
        { [key] = ["Invalid or unsupported value."] });

    public sealed record Parameters(string? q,
        string? company,
        string? location,
        string? employmentType,
        string? workArrangement,
        string? source,
        string? availability,
        string? publishedFrom,
        string? publishedTo,
        string? hasApplicationUrl,
        string? salaryQuality,
        string? minSalary,
        string? maxSalary,
        string? salaryCurrency,
        string? salaryPeriod,
        string? includeUndisclosedSalary,
        string? includeIgnored,
        string? sort,
        string? page,
        string? pageSize);

    private static async Task<IResult> Browse([AsParameters] Parameters p, HttpRequest request,
        IJobExplorer reader, CancellationToken token)
    {
        var options = await reader.Options(token);
        var errors = new Dictionary<string, string[]>();
        foreach (var (name, values) in request.Query)
            if (typeof(Parameters).GetProperty(name) == null || values.Count != 1 ||
                values[0] is not { Length: > 0 and <= 1300 } value || value.Any(char.IsControl))
                return Invalid("query");

        string? Text(string key, string? value)
        {
            if (value?.Length > 200) errors[key] = ["Maximum 200 characters."];
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        string[] Values(string key, string? raw, string[] choices, bool single = false)
        {
            if (raw == null) return [];
            var parts = raw.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length > (single ? 1 : 20)) errors[key] = ["Too many values."];
            return parts.Select(part =>
            {
                var match = choices.FirstOrDefault(x => x.Equals(part, StringComparison.OrdinalIgnoreCase));
                if (part.Length > 64 || match == null) errors[key] = ["Select supported options."];
                return match ?? "";
            }).Distinct().ToArray();
        }
        bool? Flag(string key, string? raw)
        {
            if (raw == null) return null;
            if (bool.TryParse(raw, out var flag)) return flag;
            errors[key] = ["Expected true or false."];
            return null;
        }
        DateOnly? Day(string key, string? raw)
        {
            if (raw == null) return null;
            if (DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return day;
            errors[key] = ["Expected YYYY-MM-DD."];
            return null;
        }
        decimal? Amount(string key, string? raw)
        {
            if (raw == null) return null;
            if (Regex.IsMatch(raw, @"^[0-9]{1,10}(\.[0-9]{1,2})?$")) return decimal.Parse(raw, CultureInfo.InvariantCulture);
            errors[key] = ["Expected 0 to 9999999999.99 with at most two decimals."];
            return null;
        }
        int Positive(string key, string? raw, int fallback, int limit)
        {
            if (raw == null) return fallback;
            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 && n <= limit) return n;
            errors[key] = [$"Expected 1 to {limit}."];
            return fallback;
        }

        var query = new ExplorerQuery(Text("q", p.q), Text("company", p.company), Text("location", p.location),
            Values("employmentType", p.employmentType, options.EmploymentTypes),
            Values("workArrangement", p.workArrangement, options.WorkArrangements),
            Values("source", p.source, options.Sources.Select(x => x.Code).ToArray()),
            Values("availability", p.availability ?? "Active,Candidate", options.Availability),
            Day("publishedFrom", p.publishedFrom), Day("publishedTo", p.publishedTo),
            Flag("hasApplicationUrl", p.hasApplicationUrl), Values("salaryQuality", p.salaryQuality, options.SalaryQualities),
            Amount("minSalary", p.minSalary), Amount("maxSalary", p.maxSalary),
            Values("salaryCurrency", p.salaryCurrency ?? "MYR", options.SalaryCurrencies, true)[0],
            Values("salaryPeriod", p.salaryPeriod ?? "Monthly", options.SalaryPeriods, true)[0],
            Flag("includeUndisclosedSalary", p.includeUndisclosedSalary) ?? false,
            Values("sort", p.sort ?? "latest", options.Sorts, true)[0],
            Positive("page", p.page, 1, int.MaxValue), Positive("pageSize", p.pageSize, options.DefaultPageSize, options.MaxPageSize));
        if (query.From > query.To) errors["publishedTo"] = ["End precedes start."];
        if (query.Min > query.Max) errors["maxSalary"] = ["Maximum below minimum."];
        var includeIgnored = Flag("includeIgnored", p.includeIgnored) ?? false;
        return errors.Count > 0 ? Results.ValidationProblem(errors) : Results.Ok(await reader.Browse(request.Owner(), query, includeIgnored, token));
    }
}
