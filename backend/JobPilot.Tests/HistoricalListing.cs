using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Tests;

// Old migration targets lack WorkplaceEvidenceJson. Use their actual columns during setup.
internal static class HistoricalListing
{
    public static Task Insert(JobPilotDbContext db, JobSourceListing row) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO JobSourceListings (Id,JobId,JobSourceId,OriginalTitle,OriginalCompanyName,
                OriginalLocation,OriginalUrl,ContentHash,FirstSeenAt,LastSeenAt,CreatedAt,UpdatedAt,
                SourceStatus,SalaryEvidenceJson,ApplicationUrlsJson)
            VALUES ({row.Id},{row.JobId},{row.JobSourceId},{row.OriginalTitle},{row.OriginalCompanyName},
                {row.OriginalLocation},{row.OriginalUrl},{row.ContentHash},0,0,0,0,0,{row.SalaryEvidenceJson},{row.ApplicationUrlsJson})
            """);

    public static IQueryable<JobSourceListing> BeforeUpgrade(JobPilotDbContext db) =>
        db.JobSourceListings.FromSqlRaw("SELECT *, NULL AS WorkplaceEvidenceJson FROM JobSourceListings").AsNoTracking();
}
