using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace JobPilot.Infrastructure;

public sealed class RuntimeIdentity
{
    public const int ValidationPolicyVersion = 3;
    public const int SchedulerPolicyVersion = 1;
    public Guid InstanceId { get; } = Guid.NewGuid();

    public void LogStartup(Assembly api, ILogger logger)
    {
        var tags = api.GetCustomAttributes<AssemblyMetadataAttribute>();
        var build = tags.FirstOrDefault(t => t.Key == "BuildId")?.Value;
        var utc = tags.FirstOrDefault(t => t.Key == "BuildUtc")?.Value;
        var version = api.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var commit = Regex.Match(version ?? "", @"\+([0-9a-f]{40,64})\z").Groups[1].Value;
        logger.LogInformation(6800, "Startup BuildId={BuildId} BuildUtc={BuildUtc} GitCommit={GitCommit} " +
            "ValidationPolicyVersion={ValidationPolicyVersion} SchedulerPolicyVersion={SchedulerPolicyVersion} InstanceId={InstanceId}",
            build, utc, commit.Length == 0 ? "Unknown" : commit, ValidationPolicyVersion, SchedulerPolicyVersion, InstanceId);
    }
}
