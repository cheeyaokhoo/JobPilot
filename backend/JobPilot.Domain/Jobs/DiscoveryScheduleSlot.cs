namespace JobPilot.Domain.Jobs;

public sealed class DiscoveryScheduleSlot
{
    public DateTime SlotUtc { get; set; }
    public DateTime ClaimedUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }
    public string Status { get; set; } = "Claimed";
    public int Eligible { get; set; }
    public int Skipped { get; set; }
}
