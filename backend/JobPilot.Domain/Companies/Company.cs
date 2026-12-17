namespace JobPilot.Domain.Companies;

public sealed class Company
{
    public Guid Id { get; set; }
    public required string IdentityKey { get; set; }
    public required string Name { get; set; }
    public CompanyResearchReport? Report { get; set; }
}

public sealed class JobCompany
{
    public Guid JobId { get; set; }
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;
}

public sealed class CompanyResearchReport
{
    public Guid CompanyId { get; set; }
    public Guid RunId { get; set; }
    public DateTime PublishedAt { get; set; }
    public bool Limited { get; set; }
    public required string Content { get; set; }
    public List<CompanyResearchSource> Sources { get; set; } = [];
}

public sealed class CompanyResearchSource
{
    public Guid CompanyId { get; set; }
    public required string EvidenceId { get; set; }
    public required string Metadata { get; set; }
}

public sealed class CompanyResearchRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public required string Initiator { get; set; }
    public string State { get; set; } = "Running";
    public string? Failure { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int Searches { get; set; }
    public int Fetches { get; set; }
    public int Analyses { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public decimal EstimatedUsd { get; set; }
}
