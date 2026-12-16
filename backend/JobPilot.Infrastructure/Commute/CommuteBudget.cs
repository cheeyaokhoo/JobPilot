using System.Text.Json;
using JobPilot.Application.Commute;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobPilot.Infrastructure.Commute;

public sealed class LimitReached : Exception;
public sealed record Debit(DateTime At, string Service, int Units);

public sealed class CommuteBudget(IServiceScopeFactory scopes, TimeProvider clock)
{
    private readonly SemaphoreSlim gate = new(1);
    private static bool Routing(string service) => service is "Routes" or "Matrix" or "Preview";

    public static bool Allowed(IEnumerable<(bool Mine, Debit Charge)> history, DateTime utc, string service, int units)
    {
        DateTime Local(DateTime at) => TimeZoneInfo.ConvertTimeFromUtc(at, CommutePolicy.Malaysia);
        var day = Local(utc).Date;
        var month = day.AddDays(1 - day.Day);
        var ledger = history.ToArray();
        if (ledger.Any(x => x.Charge.At == default || x.Charge.At.Kind != DateTimeKind.Utc ||
            x.Charge.Units < 1 || x.Charge.Service == "Preview" && x.Charge.Units != 1 ||
             x.Charge.Service is not ("Geocode" or "Search" or "Details" or "Routes" or "Matrix" or "Preview" or "Research")))
            return false;
        var rows = ledger.Where(x => Local(x.Charge.At) >= month).ToArray();
        var today = rows.Where(x => Local(x.Charge.At) >= day).ToArray();
        if (!Routing(service))
        {
            var cap = service switch { "Geocode" or "Search" or "Details" => 30, "Research" => 10, _ => 0 };
            return units == 1 && today.Where(x => x.Charge.Service == service).Sum(x => x.Charge.Units) < cap;
        }
        var routes = today.Where(x => Routing(x.Charge.Service)).ToArray();

        var preview = service == "Preview";
        var withinAllowance = preview
            ? routes.Count(x => x.Mine && x.Charge.Service == "Preview") < 3
              && routes.Count(x => x.Charge.Service == "Preview") < 30
              && rows.Count(x => x.Charge.Service == "Preview") < 660
            : routes.Where(x => x.Mine && x.Charge.Service != "Preview").Sum(x => x.Charge.Units) + units <= 20;
        return units is >= 1 and <= 20 && (service == "Matrix" || units == 1) && withinAllowance
            && routes.Sum(x => x.Charge.Units) + units <= 200
            && rows.Where(x => Routing(x.Charge.Service)).Sum(x => x.Charge.Units) + units <= 4500;
    }

    public async Task Reserve(Guid id, string service, int units, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            var now = clock.GetUtcNow().UtcDateTime;
            var run = await db.CommuteRuns.SingleAsync(x => x.Id == id && x.Status == "Running" && x.UserId != null, ct);
            if (!await db.UserCommuteSettings.AnyAsync(x => x.UserId == run.UserId && x.Version == run.Version && x.IsEnabled, ct))
                throw new OperationCanceledException();
            var cutoff = now.AddDays(-32);
            var rows = await db.CommuteRuns.AsNoTracking().Where(x => x.LastAttemptAt >= cutoff)
                .Select(x => new { x.UserId, x.Attempts }).ToArrayAsync(ct);
            var history = rows.SelectMany(x => JsonSerializer.Deserialize<Debit[]>(x.Attempts)!.Select(d => (x.UserId == run.UserId, d)));
            if (!Allowed(history, now, service, units)) throw new LimitReached();
            var debits = JsonSerializer.Deserialize<List<Debit>>(run.Attempts)!;
            debits.Add(new(now, service, units));
            run.Attempts = JsonSerializer.Serialize(debits);
            run.LastAttemptAt = now;
            await db.SaveChangesAsync(ct);
        }
        finally { gate.Release(); }
    }
}
