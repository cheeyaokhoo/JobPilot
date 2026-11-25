namespace JobPilot.Infrastructure.Identity;

public sealed record AdminCommandResult(bool Succeeded, string Message)
{
    public int ExitCode => Succeeded ? 0 : 1;

    public static AdminCommandResult Success(string message) => new(true, message);
    public static AdminCommandResult Failure(string message) => new(false, message);
}
