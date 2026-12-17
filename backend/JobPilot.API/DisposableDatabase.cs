using Microsoft.Data.Sqlite;

public static class DisposableDatabase
{
    public static string? Validate(IConfiguration config, string root)
    {
        var expected = Environment.GetEnvironmentVariable("JOBPILOT_EXPECTED_DISPOSABLE_DB");
        if (expected == null) return null;
        var connection = config.GetConnectionString("Default");
        if (config["Database:Provider"] != "Sqlite" || connection != Environment.GetEnvironmentVariable("ConnectionStrings__Default"))
            throw new InvalidOperationException("Missing disposable database environment override.");
        return Check(new SqliteConnectionStringBuilder(connection).DataSource, expected, root);
    }

    public static string Check(string actual, string expected, string root)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!Path.IsPathFullyQualified(actual) || !Path.IsPathFullyQualified(expected) ||
            !Path.GetFullPath(actual).Equals(Path.GetFullPath(expected), comparison) ||
            Path.GetFullPath(actual).StartsWith(Path.Combine(root, "App_Data") + Path.DirectorySeparatorChar, comparison) ||
            !File.Exists(actual))
            throw new InvalidOperationException("Unsafe disposable database target.");
        for (FileSystemInfo? f = new FileInfo(actual); f != null; f = f is FileInfo file ? file.Directory : ((DirectoryInfo)f).Parent)
            if (f.LinkTarget != null) throw new InvalidOperationException("Linked disposable path.");
        return Path.GetFullPath(actual);
    }

    public static async Task Verify(SqliteConnection connection, string expected, string root)
    {
        Check(new SqliteConnectionStringBuilder(connection.ConnectionString).DataSource, expected, root);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT file FROM pragma_database_list WHERE name='main'";
        Check((string)(await command.ExecuteScalarAsync())!, expected, root);
        await connection.CloseAsync();
    }
}
