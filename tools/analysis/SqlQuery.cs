// Development helper: runs one read-only SQL statement against the SQLite development database.
//   dotnet run --file tools/analysis/SqlQuery.cs -- backend/JobPilot.API/App_Data/jobpilot.db "SELECT ..."
#:package Microsoft.Data.Sqlite@10.0.15
using Microsoft.Data.Sqlite;

if (args.Length < 2) { Console.Error.WriteLine("Usage: <sqlite-db-path> <sql>"); return 2; }
using var connection = new SqliteConnection($"Data Source={Path.GetFullPath(args[0])};Mode=ReadOnly");
connection.Open();
using var command = connection.CreateCommand();
command.CommandText = args[1];
using var reader = command.ExecuteReader();
var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
Console.WriteLine(string.Join(" | ", columns));
while (reader.Read())
    Console.WriteLine(string.Join(" | ", columns.Select((_, i) => reader.IsDBNull(i) ? "NULL" : Convert.ToString(reader.GetValue(i)))));
return 0;
