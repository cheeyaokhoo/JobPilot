using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace JobPilot.Infrastructure.Persistence;

/// <summary>A Search Profile save lost a race with another save for the same user; retrying can succeed.</summary>
public sealed class SearchProfileConflictException(Exception innerException)
    : Exception("A Search Profile save conflicted with another save for the same user.", innerException);

/// <summary>
/// Decides which persistence failures during a Search Profile save are genuine conflicts. Everything else is an
/// unexpected failure and must propagate to the global exception handler as a 500. Provider-specific rules live here only.
/// </summary>
internal static class SearchProfileConflict
{
    // The unique index on SearchProfiles.UserId, which is what a concurrent first save for the same user violates.
    private const string OwnerIndexName = "IX_SearchProfiles_UserId";
    private const string SqliteOwnerConstraint = "SearchProfiles.UserId";

    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const int SqliteConstraintUnique = 2067;

    public static bool IsConflict(Exception exception)
    {
        if (exception is DbUpdateConcurrencyException) return true;
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case SqliteException sqlite when sqlite.SqliteErrorCode is SqliteBusy or SqliteLocked:
                    return true;
                case SqliteException sqlite when sqlite.SqliteExtendedErrorCode == SqliteConstraintUnique:
                    // SQLite reports the violated columns only in the message, as "UNIQUE constraint failed: Table.Column".
                    return sqlite.Message.Contains(SqliteOwnerConstraint, StringComparison.Ordinal);
                case PostgresException postgres when postgres.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected:
                    return true;
                case PostgresException postgres when postgres.SqlState == PostgresErrorCodes.UniqueViolation:
                    return postgres.ConstraintName == OwnerIndexName;
            }
        }
        return false;
    }
}
