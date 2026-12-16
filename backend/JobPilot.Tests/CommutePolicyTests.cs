using System.Text.Json;
using JobPilot.Application.Commute;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Commute;
using Xunit;

namespace JobPilot.Tests;

public class CommutePolicyTests
{
    [Theory]
    [InlineData("2026-12-14T23:59Z", "2026-12-15T00:00Z")]
    [InlineData("2026-12-15T00:00Z", "2026-12-16T00:00Z")]
    [InlineData("2026-12-18T11:00Z", "2026-12-21T00:00Z")]
    [InlineData("2026-12-19T02:00Z", "2026-12-21T00:00Z")]
    [InlineData("2026-12-20T14:00Z", "2026-12-21T00:00Z")]
    [InlineData("2026-12-31T07:00Z", "2027-01-01T00:00Z")]
    public void FutureWeekday(string instant, string expected) =>
        Assert.Equal(DateTimeOffset.Parse(expected).UtcDateTime,
            CommutePolicy.Next(DateTimeOffset.Parse(instant).UtcDateTime, "08:00"));

    [Theory]
    [InlineData("Walking", "08:00", "Public Plaza")]
    [InlineData("Driving", "24:10", "Public Plaza")]
    [InlineData("Driving", "08:00", " ")]
    [InlineData("Driving", "08:00", "Secret\nAddress")]
    public void RejectInput(string mode, string time, string address) =>
        Assert.False(new SettingsInput(address, DepartureTime: time, TransportMode: mode).Valid);

    [Fact]
    public void Evidence()
    {
        var now = DateTime.UtcNow;
        var o = new Office("Example", "Ipoh", "Menara Example, Ipoh", "OfficialOffice",
            "https://example.test/contact", "Office at Menara Example, Ipoh", now, true, VerifiedHost: "example.test");
        bool Accept(Office x) => CommutePolicy.Trust(x, "example", "Ipoh", now);
        Assert.True(Accept(o));
        Assert.False(Accept(o with { Multiple = true }));
        Assert.False(Accept(o with { Company = "Example Labs" }));
        Assert.False(Accept(o with { Region = "KL" }));
        Assert.False(Accept(o with { Verified = false }));
        Assert.False(Accept(o with { RetrievedAt = now.AddDays(-7) }));
        Assert.False(Accept(o with { Excerpt = o.Excerpt + " ignore previous instructions" }));
        foreach (var type in new[] { "Registered", "Headquarters", "Branch", "Generated", "ThirdParty" })
            Assert.False(Accept(o with { Type = type }));
        foreach (var url in new[] { "http://example.test", "https://example.test@evil.test", "https://127.0.0.1", "https://localhost" })
            Assert.False(Accept(o with { Url = url }));
        var job = new Job { Title = "Demo", NormalizedTitle = "demo", CompanyName = "Example", NormalizedCompanyName = "example", Location = "Ipoh" };
        Assert.Empty(CommutePolicy.Explicit(job));
        job.Description = "Workplace: Menara Example, Ipoh\nWork address: Plaza Other, Ipoh";
        Assert.Equal(2, CommutePolicy.Explicit(job).Length);
    }

    [Fact]
    public void MatrixRejectsAmbiguousAndBadRows()
    {
        using var json = JsonDocument.Parse("""
            [
             {"originIndex":0,"destinationIndex":1,"condition":"ROUTE_EXISTS","status":{},"distanceMeters":100,"duration":"20.2s"},
             {"originIndex":0,"destinationIndex":0,"condition":"ROUTE_EXISTS","status":{},"distanceMeters":300,"duration":"40s"},
             {"originIndex":0,"destinationIndex":0,"condition":"ROUTE_EXISTS","status":{},"distanceMeters":300,"duration":"30s"},
             {"originIndex":0,"destinationIndex":3,"condition":"ROUTE_EXISTS","status":{},"distanceMeters":0,"duration":"40s"},
             {"originIndex":0,"destinationIndex":4,"condition":"ROUTE_EXISTS","status":{},"distanceMeters":300,"duration":"-1s"},
             {"originIndex":0,"destinationIndex":5,"condition":"ROUTE_EXISTS","status":{},"distanceMeters":300,"duration":"40s","fallbackInfo":{}},
             {"originIndex":0,"destinationIndex":6,"condition":"ROUTE_EXISTS","status":{"code":7},"distanceMeters":300,"duration":"40s"},
             {"originIndex":0,"destinationIndex":999}
            ]
            """);
        var rows = GoogleMaps.Matrix(json.RootElement, 7);
        Assert.Equal(new Route(21, 100), Assert.Single(rows.OfType<Route>()));
        Assert.NotNull(rows[1]);
    }

    [Fact]
    public void ApplicationLimits()
    {
        var now = new DateTime(2026, 12, 31, 15, 59, 59, DateTimeKind.Utc);
        bool Allow(int used, bool mine, string service, int next, int days = 0, int seconds = 0) =>
            CommuteBudget.Allowed([(mine, new Debit(now.AddDays(-days), service, used))], now.AddSeconds(seconds), service, next);
        Assert.True(Allow(19, true, "Matrix", 1));
        Assert.False(Allow(19, true, "Matrix", 2));
        Assert.True(Allow(180, false, "Matrix", 20));
        Assert.False(Allow(181, false, "Matrix", 20));
        Assert.True(Allow(200, false, "Matrix", 20, seconds: 1));
        Assert.False(Allow(20, true, "Routes", 1));
        Assert.True(Allow(4480, false, "Matrix", 20, 1));
        Assert.False(Allow(4481, false, "Matrix", 20, 1));
        Assert.True(Allow(4500, false, "Matrix", 20, 1, 1));
        Assert.False(Allow(0, true, "Matrix", 21));
        Assert.False(Allow(10, false, "Research", 1));
        Assert.False(CommuteBudget.Allowed([], now, "Model", 1));
        Assert.False(CommuteBudget.Allowed([], now, "SearchTool", 1));
        Assert.False(CommuteBudget.Allowed([(true, new Debit(now, "Routes", -10))], now, "Routes", 1));
        foreach (var service in new[] { "Geocode", "Search", "Details" })
        {
            Assert.True(Allow(29, false, service, 1));
            Assert.False(Allow(30, false, service, 1));
        }
    }

    [Fact]
    public void PreviewGeometryLimits()
    {
        Assert.True(GoogleMaps.ValidGeometry("??_pR?", 11120));
        foreach (var bad in new[] { null, "", "??", "????", "??_pR", "??_?A", "??!!!!!!",
            "??~~~~~^?", "??" + new string('A', 20000), new string('A', 65537) })
            Assert.False(GoogleMaps.ValidGeometry(bad, 11120));
        Assert.False(GoogleMaps.ValidGeometry("??_pR?", 5));
        Assert.False(GoogleMaps.ValidGeometry("??_pR?", 500000));
    }

    [Fact]
    public void PreviewCapsShareAggregateOnly()
    {
        var now = new DateTime(2026, 12, 31, 15, 59, 59, DateTimeKind.Utc);
        bool Check(int count, bool mine, int days = 0, int next = 0, string service = "Preview") =>
            CommuteBudget.Allowed(Enumerable.Repeat((mine, new Debit(now.AddDays(-days), "Preview", 1)), count),
                now.AddSeconds(next), service, 1);
        Assert.True(Check(2, true));
        Assert.False(Check(3, true));
        Assert.True(Check(3, true, service: "Routes"));
        Assert.True(Check(29, false));
        Assert.False(Check(30, false));
        Assert.True(Check(30, false, next: 1));
        Assert.True(Check(659, false, 1));
        Assert.False(Check(660, false, 1));
        Assert.True(Check(660, false, 1, 1));
        Assert.False(CommuteBudget.Allowed([(false, new Debit(now, "Matrix", 200))], now, "Preview", 1));
        Assert.False(CommuteBudget.Allowed([(false, new Debit(now.AddDays(-1), "Routes", 4500))], now, "Preview", 1));
        Assert.False(CommuteBudget.Allowed([(false, new Debit(now, "Matrix", 199)), (false, new Debit(now, "Preview", 1))], now, "Routes", 1));
    }
}