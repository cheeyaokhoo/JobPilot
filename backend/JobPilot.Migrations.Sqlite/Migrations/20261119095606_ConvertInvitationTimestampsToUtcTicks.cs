using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPilot.Migrations.Sqlite.Migrations
{
    /// <summary>
    /// Converts invitation timestamps from EF's SQLite TEXT format ("yyyy-MM-dd HH:mm:ss.FFFFFFFzzz")
    /// to UTC ticks stored as INTEGER, so ordering and range comparisons can be translated to SQL.
    /// The represented instant and full 100 ns precision are preserved; offsets are normalized to UTC.
    /// </summary>
    public partial class ConvertInvitationTimestampsToUtcTicks : Migration
    {
        private static readonly string[] Columns = ["CreatedAt", "ExpiresAt", "RedeemedAt", "RevokedAt"];

        // DateTimeOffset ticks at 1970-01-01T00:00:00Z, and that value in seconds.
        private const long UnixEpochTicks = 621355968000000000;
        private const long UnixEpochSeconds = 62135596800;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Ordering note: the SQLite migrations SQL generator always emits table rebuilds (AlterColumn) at the END of
            // the migration, after every Sql() call below. Up therefore converts while the columns still have TEXT
            // affinity, which stores the ticks as digit strings; the rebuild's INSERT ... SELECT into INTEGER columns
            // then coerces those well-formed integer strings to INTEGER storage.
            migrationBuilder.AlterColumn<long>(
                name: "RevokedAt",
                table: "Invitations",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.AlterColumn<long>(
                name: "RedeemedAt",
                table: "Invitations",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.AlterColumn<long>(
                name: "ExpiresAt",
                table: "Invitations",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT");

            migrationBuilder.AlterColumn<long>(
                name: "CreatedAt",
                table: "Invitations",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT");

            foreach (var column in Columns)
            {
                // Unparseable values are left unchanged so the guard below aborts the migration instead of losing data.
                // Values that are already tick digit strings do not parse as timestamps and are kept as they are.
                migrationBuilder.Sql(
                    $"UPDATE \"Invitations\" SET \"{column}\" = COALESCE({TextToUtcTicks($"\"{column}\"")}, \"{column}\") " +
                    $"WHERE typeof(\"{column}\") = 'text';");
            }

            // Every value must now be an exact integer string, which the deferred rebuild coerces to INTEGER.
            AbortIfAny(migrationBuilder, column => $"CAST(CAST({column} AS INTEGER) AS TEXT) IS NOT CAST({column} AS TEXT)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // These Sql() calls run before the deferred rebuild (see Up), i.e. while the columns still have INTEGER
            // affinity; the formatted text is not numeric, so it stays TEXT and is copied unchanged into TEXT columns.
            foreach (var column in Columns)
            {
                migrationBuilder.Sql(
                    $"UPDATE \"Invitations\" SET \"{column}\" = {UtcTicksToText($"\"{column}\"")} " +
                    $"WHERE typeof(\"{column}\") = 'integer';");
            }

            AbortIfAny(migrationBuilder, column => $"typeof({column}) <> 'text'");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "RevokedAt",
                table: "Invitations",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "INTEGER",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "RedeemedAt",
                table: "Invitations",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "INTEGER",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "ExpiresAt",
                table: "Invitations",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "Invitations",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER");
        }

        /// <summary>
        /// Parses "yyyy-MM-dd HH:mm:ss[.F{1,7}](+|-)HH:mm" into UTC ticks, or NULL when the value has another shape.
        /// strftime applies the offset; the fractional digits are read as text so no precision is lost.
        /// </summary>
        private static string TextToUtcTicks(string v) =>
            $"(CASE WHEN length({v}) >= 25 AND substr({v}, -6, 1) IN ('+', '-') AND substr({v}, -3, 1) = ':' " +
            $"AND (length({v}) = 25 OR (substr({v}, 20, 1) = '.' AND length({v}) BETWEEN 27 AND 33)) " +
            $"AND strftime('%s', substr({v}, 1, 19) || substr({v}, -6)) IS NOT NULL " +
            $"THEN {UnixEpochTicks} + CAST(strftime('%s', substr({v}, 1, 19) || substr({v}, -6)) AS INTEGER) * 10000000 " +
            $"+ (CASE WHEN length({v}) = 25 THEN 0 ELSE CAST(substr(substr({v}, 21, length({v}) - 26) || '0000000', 1, 7) AS INTEGER) END) " +
            "END)";

        /// <summary>Formats UTC ticks as EF's SQLite DateTimeOffset text ("yyyy-MM-dd HH:mm:ss.FFFFFFF+00:00").</summary>
        private static string UtcTicksToText(string v) =>
            $"(strftime('%Y-%m-%d %H:%M:%S', {v} / 10000000 - {UnixEpochSeconds}, 'unixepoch') " +
            $"|| (CASE WHEN {v} % 10000000 = 0 THEN '' ELSE '.' || rtrim(printf('%07d', {v} % 10000000), '0') END) " +
            "|| '+00:00')";

        /// <summary>Aborts the migration (CHECK constraint failure) if any non-null timestamp matches the unconverted predicate.</summary>
        private static void AbortIfAny(MigrationBuilder migrationBuilder, Func<string, string> unconverted)
        {
            var mismatch = string.Join(" OR ", Columns.Select(column =>
                $"(\"{column}\" IS NOT NULL AND {unconverted($"\"{column}\"")})"));
            migrationBuilder.Sql("CREATE TEMP TABLE \"ef_guard_invitation_timestamps\" (\"Unconverted\" INTEGER NOT NULL CHECK (\"Unconverted\" = 0));");
            migrationBuilder.Sql($"INSERT INTO \"ef_guard_invitation_timestamps\" SELECT COUNT(*) FROM \"Invitations\" WHERE {mismatch};");
            migrationBuilder.Sql("DROP TABLE \"ef_guard_invitation_timestamps\";");
        }
    }
}
