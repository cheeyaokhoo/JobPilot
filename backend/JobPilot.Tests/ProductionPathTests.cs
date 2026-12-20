using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobPilot.Tests;

public sealed class ProductionPathTests : IDisposable
{
    private readonly DirectoryInfo site = Directory.CreateTempSubdirectory("jp-path-");
    private readonly string password = Guid.NewGuid().ToString("N");
    private const string Pfx = "../private/certificates/jobpilot-dataprotection.pfx";

    private WebApplicationBuilder Settings(bool privateKey = true)
    {
        var root = site.CreateSubdirectory("wwwroot").FullName;
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            ContentRootPath = root, EnvironmentName = "Production", Args = []
        });
        var config = builder.Configuration;
        config["AllowedHosts"] = "localhost";
        config["Database:Provider"] = "PostgreSQL";
        config["ConnectionStrings:Default"] = "Host=127.0.0.1;Database=unused;Username=unused";
        config["DataProtection:CertificatePath"] = Pfx;
        config["DataProtection:CertificatePassword"] = password;
        site.CreateSubdirectory("private/certificates");
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=fixture", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
        using var publicOnly = X509CertificateLoader.LoadCertificate(cert.RawData);
        File.WriteAllBytes(Path.GetFullPath(Pfx, root), (privateKey ? cert : publicOnly).Export(X509ContentType.Pfx, password));
        return builder;
    }

    [Theory]
    [InlineData("default")]
    [InlineData("absolute")]
    [InlineData("relative")]
    public void UsesContentRootAndNormalizesBothPaths(string mode)
    {
        var builder = Settings();
        var root = builder.Environment.ContentRootPath;
        var keys = mode == "default" ? "../private/keys" : "../private/unused/../ring";
        if (mode != "default")
        {
            builder.Configuration["DataProtection:KeyDirectory"] = mode == "absolute" ? Path.GetFullPath(keys, root) : keys;
            builder.Configuration["DataProtection:CertificatePath"] = mode == "absolute" ? Path.GetFullPath(Pfx, root) : "./unused/../" + Pfx;
        }
        ProductionHosting.Configure(builder);
        Assert.True(Directory.Exists(Path.GetFullPath(keys, root)));
    }

    [Theory]
    [InlineData("CertificatePath", "../private/../wwwroot/test.pfx")]
    [InlineData("KeyDirectory", "../private/../wwwroot/keys")]
    [InlineData("KeyDirectory", ".")]
    [InlineData("KeyDirectory", "C:private")]
    [InlineData("KeyDirectory", "/private/keys")]
    [InlineData("CertificatePath", @"\private\file.pfx")]
    [InlineData("CertificatePath", " ")]
    public void RejectsUnsafePaths(string key, string value)
    {
        if (!OperatingSystem.IsWindows() && value.StartsWith('/')) return;
        var builder = Settings();
        builder.Configuration["DataProtection:" + key] = value;
        Assert.Throws<InvalidOperationException>(() => ProductionHosting.Configure(builder));
    }

    [Fact]
    public void RejectsLinkedParentEvenWhenLeafDoesNotExist()
    {
        var builder = Settings();
        var link = Path.Combine(site.FullName, "alias");
        if (OperatingSystem.IsWindows())
        {
            // Junctions do not need the Windows symbolic link privilege.
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                WorkingDirectory = site.FullName,
                Arguments = "/d /c mklink /J alias wwwroot",
                CreateNoWindow = true
            })!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }
        else Directory.CreateSymbolicLink(link, builder.Environment.ContentRootPath);
        try
        {
            builder.Configuration["DataProtection:KeyDirectory"] = "../alias/new/keys";
            Assert.Throws<InvalidOperationException>(() => ProductionHosting.Configure(builder));
            builder.Configuration["DataProtection:KeyDirectory"] = "../private/keys";
            builder.Configuration["DataProtection:CertificatePath"] = "../alias/test.pfx";
            Assert.Throws<InvalidOperationException>(() => ProductionHosting.Configure(builder));
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public void RejectsInvalidPfxBeforeCreatingRing()
    {
        var builder = Settings(false);
        Assert.Throws<InvalidOperationException>(() => ProductionHosting.Configure(builder));
        builder.Configuration["DataProtection:CertificatePassword"] = "wrong";
        var failure = Assert.ThrowsAny<CryptographicException>(() => ProductionHosting.Configure(builder));
        Assert.Contains("password", failure.Message);
        Assert.DoesNotContain("wrong", failure.Message);
        File.WriteAllText(Path.GetFullPath(Pfx, builder.Environment.ContentRootPath), "invalid");
        Assert.ThrowsAny<CryptographicException>(() => ProductionHosting.Configure(builder));
        Assert.False(Directory.Exists(Path.Combine(site.FullName, "private", "keys")));
    }

    [Fact]
    public void MissingCertificateReportsReadFailureWithoutPath()
    {
        var builder = Settings();
        File.Delete(Path.GetFullPath(Pfx, builder.Environment.ContentRootPath));
        var error = Assert.Throws<InvalidOperationException>(() => ProductionHosting.Configure(builder));
        Assert.Contains("read failed", error.Message);
        Assert.DoesNotContain(site.FullName, error.Message);
    }

    [Fact]
    public void EncryptedPemReopensPfxRingAndRejectsInvalidCredentials()
    {
        var first = Settings();
        var path = Path.GetFullPath(Pfx, first.Environment.ContentRootPath);
        using var cert = X509CertificateLoader.LoadPkcs12FromFile(path, password,
            X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);
        using var rsa = cert.GetRSAPrivateKey()!;
        var pem = cert.ExportCertificatePem() + Environment.NewLine +
            rsa.ExportEncryptedPkcs8PrivateKeyPem(password, new PbeParameters(
                PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 200000));
        File.WriteAllText(Path.ChangeExtension(path, ".pem"), pem);
        ProductionHosting.Configure(first);
        string protectedValue;
        using (var services = first.Services.BuildServiceProvider())
            protectedValue = services.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("compatibility").Protect("synthetic");

        var second = Settings();
        second.Configuration["DataProtection:CertificatePath"] = Path.ChangeExtension(Pfx, ".pem");
        second.Configuration["DataProtection:CertificatePassword"] = "wrong";
        Assert.ThrowsAny<CryptographicException>(() => ProductionHosting.Configure(second));
        second.Configuration["DataProtection:CertificatePassword"] = password;
        ProductionHosting.Configure(second);
        using var reopened = second.Services.BuildServiceProvider();
        Assert.Equal("synthetic", reopened.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("compatibility").Unprotect(protectedValue));
        var ring = Assert.Single(Directory.GetFiles(Path.Combine(site.FullName, "private", "keys"), "*.xml"));
        Assert.Contains("encryptedSecret", File.ReadAllText(ring));
        File.WriteAllText(Path.ChangeExtension(path, ".pem"), cert.ExportCertificatePem());
        Assert.ThrowsAny<CryptographicException>(() => ProductionHosting.Configure(second));
    }

    public void Dispose() => site.Delete(true);
}
