using Microsoft.AspNetCore.DataProtection;
using Npgsql;
using System.Security.Cryptography.X509Certificates;

internal static class ProductionHosting
{
    public static void Configure(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        if (!string.Equals(config["Database:Provider"], "PostgreSQL", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Production requires PostgreSQL.");
        NpgsqlConnectionStringBuilder db;
        try { db = new(config.GetConnectionString("Default") ?? ""); }
        catch (ArgumentException) { throw new InvalidOperationException("Invalid production database configuration."); }
        if (string.IsNullOrWhiteSpace(db.Host) || string.IsNullOrWhiteSpace(db.Database) ||
            string.IsNullOrWhiteSpace(db.Username) || db.IncludeErrorDetail || db.LogParameters || db.MaxAutoPrepare != 0)
            throw new InvalidOperationException("Supply a production database and disable sensitive diagnostics and automatic preparation.");
        if (db.Host != "127.0.0.1" && db.SslMode != SslMode.VerifyFull)
            throw new InvalidOperationException("Remote PostgreSQL requires certificate and hostname verification.");
        if (string.IsNullOrWhiteSpace(config["AllowedHosts"]) ||
            config["AllowedHosts"]!.Split(';').Any(h => Uri.CheckHostName(h.Trim()) == UriHostNameType.Unknown || h.Contains('*')))
            throw new InvalidOperationException("Configure explicit AllowedHosts.");
        if (config["FORWARDEDHEADERS_ENABLED"]?.Equals("true", StringComparison.OrdinalIgnoreCase) == true ||
            config["ASPNETCORE_FORWARDEDHEADERS_ENABLED"]?.Equals("true", StringComparison.OrdinalIgnoreCase) == true)
            throw new InvalidOperationException("Use only trusted IIS proxy integration.");

        string PrivatePath(string key)
        {
            var value = config["DataProtection:" + key];
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                throw new InvalidOperationException("Configure absolute Data Protection paths.");
            var relative = Path.GetRelativePath(builder.Environment.ContentRootPath, value);
            if (!Path.IsPathRooted(relative) && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidOperationException("Keep Data Protection files outside the application.");
            for (var item = new DirectoryInfo(value); item != null; item = item.Parent)
                if (item.LinkTarget != null) throw new InvalidOperationException("Use unlinked private paths.");
            return Path.GetFullPath(value);
        }

        var keys = new DirectoryInfo(PrivatePath("KeyDirectory"));
        if (!keys.Exists) throw new InvalidOperationException("Provision the private key directory before startup.");
        var certificate = X509CertificateLoader.LoadPkcs12FromFile(PrivatePath("CertificatePath"),
            config["DataProtection:CertificatePassword"], X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey) throw new InvalidOperationException("Data Protection needs a private key.");
        builder.Services.AddDataProtection().SetApplicationName("JobPilot.Production")
            .PersistKeysToFileSystem(keys).ProtectKeysWithCertificate(certificate)
            .UnprotectKeysWithAnyCertificate(certificate);
    }

    public static void MapClient(WebApplication app)
    {
        // Only known client routes may fall back. API, diagnostic and missing asset paths stay 404/405.
        foreach (var path in new[] { "/", "/login", "/register", "/daily-digest", "/jobs", "/my-jobs",
            "/recommendations", "/companies/{companyId}", "/search-profile", "/commute-settings", "/admin" })
            app.MapFallbackToFile(path, "index.html");
    }
}
