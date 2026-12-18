namespace JobPilot.Infrastructure.Persistence;

public sealed class Invitation
{
    public long Id { get; set; }
    public required string CodeHash { get; set; }
    public required string CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set => field = value.ToUniversalTime(); }
    public DateTimeOffset ExpiresAt { get; set => field = value.ToUniversalTime(); }
    public DateTimeOffset? RedeemedAt { get; set => field = value?.ToUniversalTime(); }
    public string? RedeemedByUserId { get; set; }
    public bool IsRevoked { get; set; }
    public DateTimeOffset? RevokedAt { get; set => field = value?.ToUniversalTime(); }
    public long RowVersion { get; set; }
}
