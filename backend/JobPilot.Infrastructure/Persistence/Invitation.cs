namespace JobPilot.Infrastructure.Persistence;

public sealed class Invitation
{
    public long Id { get; set; }
    public required string CodeHash { get; set; }
    public required string CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RedeemedAt { get; set; }
    public string? RedeemedByUserId { get; set; }
    public bool IsRevoked { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public long RowVersion { get; set; }
}
