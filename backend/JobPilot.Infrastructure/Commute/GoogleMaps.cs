using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobPilot.Application.Commute;
using Microsoft.Extensions.Options;

namespace JobPilot.Infrastructure.Commute;

public sealed class MapsOptions
{
    public bool Enabled { get; set; }
    public bool PreviewEnabled { get; set; }
    public string? ApiKey { get; set; }
}

public sealed class MapsFailure(string code) : Exception
{
    public string Code { get; } = code;
}

internal sealed class LocationRejected(params string[] reasons) : Exception
{
    public string[] Reasons { get; } = reasons;
}

public sealed class GoogleMaps(IHttpClientFactory factory, IOptions<MapsOptions> options, CommuteBudget budget, TimeProvider clock) : IMaps
{
    public bool Enabled => options.Value.Enabled && !string.IsNullOrWhiteSpace(options.Value.ApiKey);
    public bool PreviewEnabled => Enabled && options.Value.PreviewEnabled;
    private const string Places = "https://places.googleapis.com/v1/places";
    private const string Routes = "https://routes.googleapis.com/directions/v2:";
    private static string? Text(JsonElement x, string key) => x.ValueKind == JsonValueKind.Object &&
        x.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private async Task<JsonElement> Request(Guid run, string service, int units, string url, object? body,
        string? fields, CancellationToken ct, DateTime? departure = null)
    {
        if (!Enabled) throw new MapsFailure("Disabled");
        using var message = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, url);
        if (body != null) message.Content = JsonContent.Create(body);
        if (fields != null)
        {
            message.Headers.Add("X-Goog-Api-Key", options.Value.ApiKey);
            message.Headers.Add("X-Goog-FieldMask", fields);
        }
        using var client = factory.CreateClient("commute-google");
        await budget.Reserve(run, service, units, ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            if (departure <= clock.GetUtcNow().UtcDateTime) throw new MapsFailure("PastDeparture");
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) throw new MapsFailure((int)response.StatusCode switch
            {
                401 or 403 => "Denied", 429 => "Quota", _ => "Provider"
            });
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var buffer = new byte[262145];
            var n = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, timeout.Token);
            if (n == buffer.Length) throw new MapsFailure("Oversized");
            return JsonSerializer.Deserialize<JsonElement>(buffer.AsSpan(0, n));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        catch (OperationCanceledException) { throw new MapsFailure("Timeout"); }
        catch (MapsFailure) { throw; }
        catch { throw new MapsFailure("Provider"); }
    }

    private static bool Malaysian(JsonElement row, string components, string code) =>
        row.TryGetProperty(components, out var parts) && parts.ValueKind == JsonValueKind.Array &&
        parts.EnumerateArray().Any(x => Text(x, code) == "MY" && x.GetProperty("types").EnumerateArray().Any(y => y.GetString() == "country"));

    private static string Key(string value) =>
        Regex.Replace(value.ToUpperInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();

    private static bool Has(JsonElement item, params string[] types) =>
        item.TryGetProperty("types", out var tags) && tags.EnumerateArray().Any(t => types.Contains(t.GetString()));

    private static string[] Names(JsonElement parts, params string[] types) =>
        parts.EnumerateArray().Where(c => Has(c, types))
            .SelectMany(c => new[] { "short_name", "long_name", "shortText", "longText" }.Select(k => Text(c, k)))
            .OfType<string>().Select(Key).Where(s => s.Length > 0).Distinct().ToArray();

    private static bool SamePlace(string input, string? name, string[] areas)
    {
        if (string.IsNullOrWhiteSpace(name) || areas.Contains(input) ||
            !Regex.IsMatch(input, @"\b(?!(?:TOWER|MENARA|PLAZA|BUILDING|MALL|WISMA|KOMPLEKS)\b)\p{L}{2,}")) return false;
        var label = Regex.Match(name, @"^(.+?)\s*(?:\(([^()]+)\)|,\s*([^,]+))$");
        if (label.Success && areas.Contains(Key(label.Groups[2].Value + label.Groups[3].Value)))
            name = label.Groups[1].Value;
        static string Canonical(string s) => Regex.Replace(s, @"^MENARA (.+)$", "$1 TOWER");
        return Canonical(input) == Canonical(Key(name));
    }

    private static bool Geography(string[] query, string[] areas) =>
        query.Length >= 2 && query.Skip(1).Any(areas.Contains) &&
        query.Skip(1).All(q => q is "MY" or "MALAYSIA" || areas.Contains(q));
    public async Task<string?> Geocode(Guid run, string address, CancellationToken ct, string kind = "Workplace")
    {
        var json = await Request(run, "Geocode", 1,
            "https://maps.googleapis.com/maps/api/geocode/json?components=country:MY&address=" +
            Uri.EscapeDataString(address) + "&key=" + Uri.EscapeDataString(options.Value.ApiKey ?? ""), null, null, ct);
        var status = Text(json, "status");
        if (status == "ZERO_RESULTS") throw new LocationRejected("NoCandidates");
        if (status != "OK") throw new MapsFailure(status switch
        {
            "OVER_QUERY_LIMIT" or "OVER_DAILY_LIMIT" => "Quota", "REQUEST_DENIED" => "Denied", _ => "Provider"
        });
        var rows = json.GetProperty("results");
        if (rows.GetArrayLength() != 1) throw new LocationRejected(rows.GetArrayLength() == 0 ? "NoCandidates" : "MultipleCandidates");
        var row = rows[0];
        List<string> failures = [];
        if (row.TryGetProperty("partial_match", out var partial) && partial.ValueKind != JsonValueKind.False)
            failures.Add("AddressComponentMismatch");
        if (!Malaysian(row, "address_components", "short_name")) failures.Add("GeographicMismatch");
        var id = Text(row, "place_id");
        if (id == null || !Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,256}\z")) failures.Add("IdentityMismatch");
        var parts = row.GetProperty("address_components");
        var areas = Names(parts, "locality", "administrative_area_level_1", "administrative_area_level_2");
        var query = address.Split(',').Select(Key).ToArray();
        if (!Geography(query, areas)) failures.Add("GeographicMismatch");
        var precision = Text(row.GetProperty("geometry"), "location_type");
        bool street = kind != "Landmark" && Has(row, "street_address", "premise", "subpremise") &&
            (precision == "ROOFTOP" || kind == "Address" && precision == "RANGE_INTERPOLATED") &&
            Names(parts, "street_number").Any(n => Names(parts, "route").Any(r => query[0] == $"{n} {r}"));
        string[] buildings = ["premise", "subpremise", "apartment_building", "condominium_complex"];
        string[] targets = kind == "Landmark"
            ? [.. buildings, "shopping_mall", "train_station", "transit_station", "subway_station",
               "tourist_attraction", "point_of_interest", "establishment", "museum"] : buildings;
        if (!street && (kind == "Workplace" || kind == "Address" && Has(row, "street_address") && !Has(row, targets)))
        {
            if (!Has(row, "street_address", "premise", "subpremise")) failures.Add("UnsupportedLocationType");
            if (precision != "ROOFTOP" && !(kind == "Address" && precision == "RANGE_INTERPOLATED"))
                failures.Add("InsufficientPrecision");
            if (!Names(parts, "street_number").Any(n => Names(parts, "route").Any(r => query[0] == $"{n} {r}")))
                failures.Add("AddressComponentMismatch");
        }
        else if (!street)
        {
            if (precision is not ("ROOFTOP" or "GEOMETRIC_CENTER")) failures.Add("InsufficientPrecision");
            if (!Has(row, targets) || Has(row, "political", "locality", "route", "postal_code"))
                failures.Add("UnsupportedLocationType");
            if (!Names(parts, targets).Any(n => SamePlace(query[0], n, areas))) failures.Add("IdentityMismatch");
        }
        if (failures.Count > 0) throw new LocationRejected(failures.Distinct().ToArray());
        return id;
    }
    public async Task<string?> Place(Guid run, string building, CancellationToken ct)
    {
        var search = await Request(run, "Search", 1, Places + ":searchText",
            new { textQuery = building, regionCode = "MY", pageSize = 2 }, "places.id,nextPageToken", ct);
        if (!search.TryGetProperty("places", out var rows) || rows.GetArrayLength() == 0) throw new LocationRejected("NoCandidates");
        if (rows.GetArrayLength() != 1 || search.TryGetProperty("nextPageToken", out _))
            throw new LocationRejected("MultipleCandidates");
        var id = Text(rows[0], "id");
        if (id == null || !Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,256}\z")) throw new LocationRejected("IdentityMismatch");
        var detail = await Request(run, "Details", 1, Places + "/" + id, null, "addressComponents,types,displayName", ct);
        var name = detail.TryGetProperty("displayName", out var display) ? Text(display, "text") : null;
        var query = building.Split(',').Select(Key).ToArray();
        var areas = detail.TryGetProperty("addressComponents", out var components)
            ? Names(components, "locality", "administrative_area_level_1") : [];
        List<string> failures = [];
        if (!Malaysian(detail, "addressComponents", "shortText") || !Geography(query, areas))
            failures.Add("GeographicMismatch");
        if (!SamePlace(query[0], name, areas)) failures.Add("IdentityMismatch");
        if (!Has(detail, "premise", "subpremise", "establishment", "point_of_interest"))
            failures.Add("UnsupportedLocationType");
        if (failures.Count > 0) throw new LocationRejected(failures.ToArray());
        return id;
    }
    private static Route? Parse(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || item.TryGetProperty("fallbackInfo", out _) ||
            !item.TryGetProperty("distanceMeters", out var meters) || meters.ValueKind != JsonValueKind.Number ||
            !meters.TryGetInt32(out var m) || m <= 0 || Text(item, "duration") is not string s ||
            !Regex.IsMatch(s, @"\A\d{1,10}(\.\d{1,9})?s\z") ||
            !decimal.TryParse(s[..^1], CultureInfo.InvariantCulture, out var seconds) || seconds <= 0 || seconds > int.MaxValue) return null;
        return new((int)Math.Ceiling(seconds), m);
    }

    public static Route?[] Matrix(JsonElement rows, int count)
    {
        var results = new Route?[count];
        HashSet<int> seen = [];
        if (rows.ValueKind != JsonValueKind.Array) return results;
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("destinationIndex", out var index) ||
                index.ValueKind != JsonValueKind.Number || !index.TryGetInt32(out var i) || i < 0 || i >= count) continue;
            if (!seen.Add(i) || !row.TryGetProperty("originIndex", out var origin) || origin.ValueKind != JsonValueKind.Number ||
                !origin.TryGetInt32(out var o) || o != 0 || Text(row, "condition") != "ROUTE_EXISTS" ||
                !row.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.Object ||
                status.TryGetProperty("code", out var code) && code.GetRawText() != "0")
            {
                results[i] = null;
                continue;
            }
            results[i] = Parse(row);
        }
        return results;
    }

    public async Task<Route?> Preview(Guid run, string origin, string destination, DateTime utc, CancellationToken ct)
    {
        if (!PreviewEnabled) throw new MapsFailure("Disabled");
        if (utc.Kind != DateTimeKind.Utc || utc <= clock.GetUtcNow().UtcDateTime ||
            string.IsNullOrWhiteSpace(origin) || string.IsNullOrWhiteSpace(destination)) throw new MapsFailure("Input");
        var json = await Request(run, "Preview", 1, Routes + "computeRoutes", new
        {
            origin = new { placeId = origin }, destination = new { placeId = destination },
            travelMode = "DRIVE", routingPreference = "TRAFFIC_AWARE", departureTime = utc,
            polylineQuality = "OVERVIEW", polylineEncoding = "ENCODED_POLYLINE"
        }, "routes.duration,routes.distanceMeters,routes.polyline.encodedPolyline,fallbackInfo", ct, utc);
        if (json.ValueKind != JsonValueKind.Object || json.TryGetProperty("fallbackInfo", out _) ||
            !json.TryGetProperty("routes", out var routes) || routes.ValueKind != JsonValueKind.Array ||
            routes.GetArrayLength() != 1 || Parse(routes[0]) is not { } route ||
            route.Meters > 100L * route.Seconds) throw new MapsFailure("InvalidRoute");
        var encoded = routes[0].TryGetProperty("polyline", out var shape) ? Text(shape, "encodedPolyline") : null;
        return ValidGeometry(encoded, route.Meters) ? route with { EncodedPolyline = encoded } : route;
    }

    public static bool ValidGeometry(string? encoded, int meters)
    {
        if (encoded is not { Length: >= 4 and <= 65536 } || meters <= 0) return false;
        int index = 0, count = 0, lat = 0, lng = 0;
        double length = 0;
        bool Delta(out int value)
        {
            value = 0;
            for (int shift = 0; shift <= 25 && index < encoded.Length; shift += 5)
            {
                int b = encoded[index++] - 63;
                if (b is < 0 or > 63) return false;
                value |= (b & 31) << shift;
                if (b >= 32) continue;
                if (shift > 0 && b == 0) return false;
                value = (value >> 1) ^ -(value & 1);
                return true;
            }
            return false;
        }

        const double radians = Math.PI / 18000000;
        while (index < encoded.Length)
        {
            if (++count > 10000 || !Delta(out int dy) || !Delta(out int dx)) return false;
            int previous = lat;
            lat += dy;
            lng += dx;
            if (Math.Abs(lat) > 9000000 || Math.Abs(lng) > 18000000) return false;
            if (count == 1) continue;
            var h = Math.Pow(Math.Sin(dy * radians / 2), 2) +
                Math.Cos(previous * radians) * Math.Cos(lat * radians) * Math.Pow(Math.Sin(dx * radians / 2), 2);
            length += 12742000 * Math.Asin(Math.Sqrt(Math.Min(1, h)));
        }
        // Overview geometry can cut corners. Reject gross disagreement in either direction.
        return count >= 2 && length > 0 && length <= meters * 1.2 + 30 && meters <= length * 5 + 100;
    }

    public async Task<Route?[]> Drive(Guid run, string origin, string[] destinations, DateTime utc, CancellationToken ct)
    {
        if (destinations.Length is < 1 or > 20 || utc.Kind != DateTimeKind.Utc || utc <= clock.GetUtcNow().UtcDateTime ||
            string.IsNullOrWhiteSpace(origin) || destinations.Any(string.IsNullOrWhiteSpace)) throw new MapsFailure("Input");
        const string travelMode = "DRIVE", routingPreference = "TRAFFIC_AWARE";
        if (destinations.Length == 1)
        {
            var json = await Request(run, "Routes", 1, Routes + "computeRoutes",
                new { origin = new { placeId = origin }, destination = new { placeId = destinations[0] },
                    travelMode, routingPreference, departureTime = utc },
                "routes.duration,routes.distanceMeters,fallbackInfo", ct, utc);
            return [!json.TryGetProperty("fallbackInfo", out _) && json.TryGetProperty("routes", out var routes)
                && routes.GetArrayLength() == 1 ? Parse(routes[0]) : null];
        }
        var rows = await Request(run, "Matrix", destinations.Length, "https://routes.googleapis.com/distanceMatrix/v2:computeRouteMatrix",
            new { origins = new[] { new { waypoint = new { placeId = origin } } },
                destinations = destinations.Select(id => new { waypoint = new { placeId = id } }),
                travelMode, routingPreference, departureTime = utc },
            "originIndex,destinationIndex,status,condition,duration,distanceMeters,fallbackInfo", ct, utc);
        return Matrix(rows, destinations.Length);
    }
}
