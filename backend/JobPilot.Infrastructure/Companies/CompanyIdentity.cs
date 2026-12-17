using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Companies;

public static class CompanyIdentity
{
    // Keep in sync with the frozen backfill in both migrations.
    public static string Key(Job job)
    {
        var name = job.CompanyName.Trim(' ');
        if (job.Location?.Trim(' ') is { Length: > 0 } place && name.EndsWith(')') &&
            !name.Contains('|') && !place.Contains('|') &&
            new[] { " SDN. BHD. (", " SDN BHD (" }.Any(marker =>
                name.IndexOf(marker, StringComparison.OrdinalIgnoreCase) is var i && i >= 0 && i + marker.Length < name.Length - 1))
            return "trade:" + name + "|" + place;
        return new[] { " BHD", " BHD.", " BERHAD" }.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase))
            ? "legal:" + name : "job:" + job.Id.ToString("D");
    }

    public static async Task Associate(JobPilotDbContext db, Job job, CancellationToken ct)
    {
        var key = Key(job);
        var name = job.CompanyName.Trim(' ');
        var location = job.Location?.Trim(' ');
        if (key.StartsWith("trade:", StringComparison.Ordinal) && await db.JobSourceListings.AnyAsync(l =>
            l.JobId == job.Id && (l.OriginalCompanyName.Trim() != name ||
                (l.OriginalLocation != null && l.OriginalLocation.Trim() != location)), ct))
            key = "job:" + job.Id;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Companies" ("Id", "IdentityKey", "Name")
            VALUES ({Guid.NewGuid()}, {key}, {name}) ON CONFLICT ("IdentityKey") DO NOTHING
            """, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "JobCompanies" ("JobId", "CompanyId")
            SELECT {job.Id}, "Id" FROM "Companies" WHERE "IdentityKey" = {key}
            ON CONFLICT ("JobId") DO UPDATE SET "CompanyId" = excluded."CompanyId"
            """, ct);
    }
}
