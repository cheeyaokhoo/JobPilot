// Development helper: prints discovery statistics from the SQLite development database.
//   dotnet run --file tools/analysis/QueryJobDb.cs -- backend/JobPilot.API/App_Data/jobpilot.db
#:package Microsoft.Data.Sqlite@10.0.15
using Microsoft.Data.Sqlite;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: dotnet run --file tools/analysis/QueryJobDb.cs -- <sqlite-db-path>");
    return 2;
}

var databasePath = Path.GetFullPath(args[0]);
using var connection = new SqliteConnection($"Data Source={databasePath}");
connection.Open();

long Scalar(string sql)
{
    using var command = connection.CreateCommand();
    command.CommandText = sql;
    var value = command.ExecuteScalar();
    return value is null or DBNull ? 0 : Convert.ToInt64(value);
}

void PrintSql(string title, string sql)
{
    Console.WriteLine("=== " + title + " ===");
    using var command = connection.CreateCommand();
    command.CommandText = sql;
    using var reader = command.ExecuteReader();
    var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
    Console.WriteLine(string.Join(" | ", columns));
    while (reader.Read())
        Console.WriteLine(string.Join(" | ", columns.Select((_, index) => reader.IsDBNull(index) ? "null" : reader.GetValue(index).ToString())));
    Console.WriteLine();
}

Console.WriteLine($"database: {databasePath}");
Console.WriteLine($"Jobs={Scalar("SELECT COUNT(*) FROM Jobs")} JobSourceListings={Scalar("SELECT COUNT(*) FROM JobSourceListings")} DiscoveryRuns={Scalar("SELECT COUNT(*) FROM DiscoveryRuns")}");
Console.WriteLine();

PrintSql("listings per source", """
    SELECT s.Code AS SourceCode, COUNT(*) AS Listings, SUM(CASE WHEN l.DiscoveryChannel IS NOT NULL THEN 1 ELSE 0 END) AS ViaChannel
    FROM JobSourceListings l JOIN JobSources s ON s.Id = l.JobSourceId
    GROUP BY s.Code ORDER BY Listings DESC
    """);

PrintSql("job field completeness", """
    SELECT COUNT(*) AS Jobs,
      SUM(CASE WHEN Location IS NOT NULL THEN 1 ELSE 0 END) AS WithLocation,
      SUM(CASE WHEN Description IS NOT NULL AND LENGTH(Description) > 0 THEN 1 ELSE 0 END) AS WithDescription,
      SUM(CASE WHEN SalaryMin IS NOT NULL THEN 1 ELSE 0 END) AS WithSalary,
      SUM(CASE WHEN EmploymentType IS NOT NULL THEN 1 ELSE 0 END) AS WithEmploymentType,
      SUM(CASE WHEN Status = 1 THEN 1 ELSE 0 END) AS Active
    FROM Jobs
    """);

PrintSql("listing provenance completeness", """
    SELECT COUNT(*) AS Listings,
      SUM(CASE WHEN ExternalJobId IS NOT NULL THEN 1 ELSE 0 END) AS WithExternalId,
      SUM(CASE WHEN CanonicalUrl IS NOT NULL THEN 1 ELSE 0 END) AS WithCanonicalUrl,
      SUM(CASE WHEN DiscoveryChannel IS NOT NULL THEN 1 ELSE 0 END) AS WithChannel,
      SUM(CASE WHEN DiscoveryChannelJobId IS NOT NULL THEN 1 ELSE 0 END) AS WithChannelJobId,
      SUM(CASE WHEN SourcePostedText IS NOT NULL THEN 1 ELSE 0 END) AS WithPostedText,
      SUM(CASE WHEN OriginalSalaryText IS NOT NULL THEN 1 ELSE 0 END) AS WithSalaryText,
      SUM(CASE WHEN DetailEnrichedAt IS NOT NULL THEN 1 ELSE 0 END) AS Enriched
    FROM JobSourceListings
    """);

PrintSql("discovery runs", """
    SELECT r.StartedAt AS StartedAtUtcTicks, s.Code AS SourceCode, r.Status, r.JobsDiscovered, r.JobsCreated, r.JobsUpdated,
           r.DuplicatesDetected, r.JobsSkipped, r.ErrorCount, substr(COALESCE(r.ErrorSummary,''),1,160) AS ErrorSummary
    FROM DiscoveryRuns r JOIN JobSources s ON s.Id = r.JobSourceId
    ORDER BY r.StartedAt DESC LIMIT 10
    """);

return 0;
