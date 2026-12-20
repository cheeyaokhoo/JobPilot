using Microsoft.AspNetCore.DataProtection;
using Npgsql;
using System.Security.Cryptography;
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

        string PrivatePath(string key, string? fallback = null)
        {
            var value = config["DataProtection:" + key] ?? fallback;
            if (string.IsNullOrWhiteSpace(value) ||
                (Path.IsPathRooted(value) && !Path.IsPathFullyQualified(value)) ||
                (!OperatingSystem.IsWindows() && (value.StartsWith('\\') || value.ElementAtOrDefault(1) == ':')))
                throw new InvalidOperationException("Configure an unambiguous Data Protection path.");

            // Windows device paths may bypass normal dot-segment processing.
            if (OperatingSystem.IsWindows())
            {
                var windowsPath = value.Replace('/', '\\');
                if (windowsPath.StartsWith(@"\\?\", StringComparison.Ordinal) ||
                    windowsPath.StartsWith(@"\\.\", StringComparison.Ordinal))
                    throw new InvalidOperationException("Device paths are not supported.");
            }

            var root = builder.Environment.ContentRootPath;
            var full = Path.GetFullPath(value, root);
            var relative = Path.GetRelativePath(root, full);
            if (!Path.IsPathRooted(relative) && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidOperationException("Keep Data Protection files outside the application.");
            for (var item = new DirectoryInfo(full); item != null; item = item.Parent)
            {
                if (OperatingSystem.IsWindows() && (item.Name.EndsWith('.') || item.Name.EndsWith(' ')))
                    throw new InvalidOperationException("Ambiguous Windows path component.");
                try
                {
                    if ((File.GetAttributes(item.FullName) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidOperationException("Use unlinked private paths.");
                }
                // A new key directory may not exist yet. Still inspect all its ancestors.
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
            return full;
        }

        var keys = new DirectoryInfo(PrivatePath("KeyDirectory", "../private/keys"));
        var certificate = LoadCertificate(PrivatePath("CertificatePath"), config["DataProtection:CertificatePassword"]);
        if (!certificate.HasPrivateKey) throw new InvalidOperationException("Data Protection needs a private key.");
        keys.Create();
        builder.Services.AddDataProtection().SetApplicationName("JobPilot.Production")
            .PersistKeysToFileSystem(keys).ProtectKeysWithCertificate(certificate)
            .UnprotectKeysWithAnyCertificate(certificate);
    }

    private static X509Certificate2 LoadCertificate(string path, string? password)
    {
        if (string.IsNullOrEmpty(password))
            throw new InvalidOperationException("Data Protection certificate password is missing.");

        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Data Protection certificate read failed (0x{error.HResult:X8}). Check path and read permission.");
        }

        // Explicit format selection only. Never downgrade to a plaintext or persisted key.
        if (Path.GetExtension(path).Equals(".pem", StringComparison.OrdinalIgnoreCase))
        {
            var pem = System.Text.Encoding.UTF8.GetString(bytes);
            if (!pem.Contains("-----BEGIN ENCRYPTED PRIVATE KEY-----", StringComparison.Ordinal) ||
                pem.Contains("-----BEGIN PRIVATE KEY-----", StringComparison.Ordinal) ||
                pem.Contains("-----BEGIN RSA PRIVATE KEY-----", StringComparison.Ordinal))
                throw new CryptographicException("Data Protection PEM requires an encrypted PKCS#8 private key.");
            try { return X509Certificate2.CreateFromEncryptedPem(pem, pem, password); }
            catch (CryptographicException error)
            {
                throw new CryptographicException($"Data Protection encrypted PEM import failed (0x{error.HResult:X8}). Check password, certificate/key match and RSA provider.");
            }
        }

        try
        {
            return X509CertificateLoader.LoadPkcs12(bytes, password, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (CryptographicException error)
        {
            var reason = error.HResult switch
            {
                unchecked((int)0x80070056) => "PFX password or integrity validation failed",
                unchecked((int)0x80070002) => "PFX file read succeeded but native private-key import failed",
                _ => "PFX decode or import failed. Check format, password and cryptographic provider"
            };
            throw new CryptographicException($"Data Protection: {reason} (0x{error.HResult:X8}).");
        }
    }

    public static void MapClient(WebApplication app)
    {
        // Only known client routes may fall back. API, diagnostic and missing asset paths stay 404/405.
        foreach (var path in new[] { "/", "/login", "/register", "/daily-digest", "/jobs", "/my-jobs",
            "/recommendations", "/companies/{companyId}", "/search-profile", "/commute-settings", "/admin" })
            app.MapFallbackToFile(path, "index.html");
    }
}
