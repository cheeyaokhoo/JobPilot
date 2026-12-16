namespace JobPilot.Domain.Commute;

public sealed class UserCommuteSettings
{
    public string UserId { get; set; } = "";
    public string ProtectedOrigin { get; set; } = "";
    public string DepartureTime { get; set; } = "08:00";
    public bool IsEnabled { get; set; }
    public Guid Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class CompanyLocationResearch
{
    public string Key { get; set; } = "";
    public string? Evidence { get; set; }
    public DateTime ExpiresAt { get; set; }
}

public sealed class JobWorkplaceLocation
{
    public Guid JobId { get; set; }
    public string Fingerprint { get; set; } = "";
    public string Source { get; set; } = "";
    public string Precision { get; set; } = "";
    public DateTime CheckedAt { get; set; }
}

public sealed class CommuteResult
{
    public string UserId { get; set; } = "";
    public Guid JobId { get; set; }
    public Guid Version { get; set; }
    public string Fingerprint { get; set; } = "";
    public string State { get; set; } = "";
    public DateTime CheckedAt { get; set; }
}

public sealed class CommuteRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? UserId { get; set; }
    public Guid Version { get; set; }
    public string Status { get; set; } = "Queued";
    public int Total { get; set; }
    public int Processed { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public string Attempts { get; set; } = "[]";
}
