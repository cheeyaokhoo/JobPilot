using System.Text.Json;
using System.Text.Json.Serialization;
using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public sealed record SalaryObservation(string Origin, string SourceKey, string? PublishedText, StructuredSalary? Structured);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ListingSalaryEvidence(int Version, SalaryObservation? Detail, SalaryObservation? Search)
{
    public static ListingSalaryEvidence Read(string? json)
    {
        if (json is null) return new(1, null, null);
        var data = JsonSerializer.Deserialize<ListingSalaryEvidence>(json);
        if (data is not { Version: 1 } || data.Detail is null && data.Search is null ||
            !Valid(data.Detail) || !Valid(data.Search))
            throw new JsonException("Invalid or unsupported listing salary evidence.");
        return data;
    }

    private static bool Valid(SalaryObservation? item) => item is null ||
        (!string.IsNullOrWhiteSpace(item.SourceKey) && !string.IsNullOrWhiteSpace(item.Origin) &&
         (!string.IsNullOrWhiteSpace(item.PublishedText) || item.Structured is not null));

    public static SalarySelection Select(IEnumerable<JobSourceListing> listings, DateTimeOffset now)
    {
        var candidates = new List<SalaryCandidate>();
        foreach (var row in listings)
        {
            var data = Read(row.SalaryEvidenceJson);
            var current = !(row.SourceExpiresAt <= now ||
                row.LastVerifiedAt.HasValue && row.SourceStatus is JobSourceStatus.Expired or JobSourceStatus.Closed);
            if (row.SalaryEvidenceJson is null && !string.IsNullOrWhiteSpace(row.OriginalSalaryText))
                candidates.Add(new(row.Id.ToString(), row.Id,
                    JobListingNormalizer.ParseSalary(row.OriginalSalaryText, legacy: true), false, current));
            void Add(SalaryObservation? observation, bool detail)
            {
                if (observation is null) return;
                var result = JobListingNormalizer.ParseSalary(observation.PublishedText, observation.Structured);
                candidates.Add(new(observation.SourceKey, row.Id, result, detail, current,
                    observation.PublishedText, observation.Structured, observation.Origin));
            }
            Add(data.Detail, true);
            Add(data.Search, false);
        }
        return SalarySelection.Select(candidates);
    }
}
