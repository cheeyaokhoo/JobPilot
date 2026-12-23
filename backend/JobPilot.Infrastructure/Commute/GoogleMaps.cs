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

public sealed class GoogleMaps(IHttpClientFactory factory, IOptions<MapsOptions> options, CommuteBudget budget, TimeProvider clock, ValidationDiagnostics trace) : IMaps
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
            if (trace.Active) trace.Sent = true;
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (trace.Active) trace.Provider = (int)response.StatusCode switch
            {
                401 or 403 => "Denied", 429 => "Quota", _ => response.IsSuccessStatusCode ? "InvalidPayload" : "HttpError"
            };
            if (!response.IsSuccessStatusCode) throw new MapsFailure((int)response.StatusCode switch
            {
                401 or 403 => "Denied", 429 => "Quota", _ => "Provider"
            });
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var buffer = new byte[262145];
            var n = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, timeout.Token);
            if (n == buffer.Length) throw new MapsFailure("Oversized");
            var result = JsonSerializer.Deserialize<JsonElement>(buffer.AsSpan(0, n));
            if (trace.Active && service is "Search" or "Details") trace.Provider = "OK";
            return result;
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
    private void ObserveAreas(JsonElement parts, IEnumerable<string> labels)
    {
        trace.Present = AreaKind.None;
        var matched = labels.ToHashSet(StringComparer.Ordinal);
        void Mark(AreaKind kind, params string[] types)
        {
            var names = Names(parts, types);
            if (names.Length > 0) trace.Present |= kind;
            if (names.Any(matched.Contains)) trace.Matched |= kind;
        }
        Mark(AreaKind.Locality, "locality");
        Mark(AreaKind.Admin1, "administrative_area_level_1");
        Mark(AreaKind.Admin2, "administrative_area_level_2");
        Mark(AreaKind.Neighborhood, "neighborhood");
        Mark(AreaKind.Sublocality, "sublocality", "sublocality_level_1", "sublocality_level_2",
            "sublocality_level_3", "sublocality_level_4", "sublocality_level_5");
    }

    private bool MatchStreet(string address, JsonElement parts, string[] areas, List<string> failures)
    {
        // Match complete tokens against provider components, independent of comma placement.
        var input = CommutePolicy.StreetKey(address);
        static bool Starts(string value, string part) => value == part || value.StartsWith(part + " ", StringComparison.Ordinal);
        var numbers = Names(parts, "street_number");
        var number = numbers.OrderByDescending(s => s.Length).FirstOrDefault(n => Starts(input, n));
        var routes = Names(parts, "route").Select(CommutePolicy.StreetKey);
        var prefix = routes.Select(r => $"{number} {r}").OrderByDescending(s => s.Length)
            .FirstOrDefault(p => Starts(input, p));
        if (trace.Active)
        {
            trace.Number = ValidationDiagnostics.Check(numbers.Length > 0, number != null);
            trace.Road = !routes.Any() ? Comparison.Missing : number == null ? Comparison.NotEvaluated :
                ValidationDiagnostics.Check(true, prefix != null);
            if (number == null) trace.Reasons |= numbers.Length == 0 ? Rejection.StreetNumberMissing : Rejection.StreetNumberMismatch;
            else if (prefix == null) trace.Reasons |= trace.Road == Comparison.Missing ? Rejection.RoadMissing : Rejection.RoadMismatch;
        }
        if (number == null || prefix == null)
        {
            CommuteDiagnostics.Count(number == null ? Failure.StreetNumberMismatch : Failure.RoadMismatch);
            // Keep independent geographic evidence for malformed addresses.
            input = string.Join(" ", address.Split(',').Skip(1).Select(Key));
        }
        else input = input[prefix.Length..].Trim();

        var postcodes = Regex.Matches(input, @"\b[0-9]{5}\b");
        if (postcodes.Count > 1 || postcodes.Count == 1 && !Names(parts, "postal_code").Contains(postcodes[0].Value))
        {
            if (trace.Active) trace.Reasons |= trace.HasPostcode == true ? Rejection.PostalCodeMismatch : Rejection.PostalCodeMissing;
            CommuteDiagnostics.Count(Failure.PostalCodeMismatch);
            failures.Add("GeographicMismatch");
        }
        var neighborhoods = Names(parts, "neighborhood", "sublocality", "sublocality_level_1",
            "sublocality_level_2", "sublocality_level_3", "sublocality_level_4", "sublocality_level_5");
        var labels = areas.Concat(neighborhoods).Concat(["MY", "MALAYSIA"])
            .Concat(postcodes.Select(p => p.Value)).OrderByDescending(s => s.Length).ToArray();
        if (trace.Active && postcodes.Count > 0)
            trace.Postcode = ValidationDiagnostics.Check(trace.HasPostcode == true, !trace.Reasons.HasFlag(Rejection.PostalCodeMismatch));
        List<string>? consumed = trace.Active ? [] : null;
        bool region = false;
        while (input.Length > 0)
        {
            var label = labels.FirstOrDefault(s => Starts(input, s));
            if (label == null) break;
            consumed?.Add(label);
            region |= areas.Contains(label);
            input = input[label.Length..].TrimStart();
        }
        if (consumed != null)
        {
            ObserveAreas(parts, consumed);
            trace.Unmatched = input.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            trace.Geography = ValidationDiagnostics.Check(areas.Length > 0, region && input.Length == 0);
        }
        if (!region || input.Length != 0)
        {
            var neighborhood = Starts(input, "TAMAN") || areas.Any(a => input.EndsWith(" " + a, StringComparison.Ordinal));
            if (trace.Active) trace.Reasons |= neighborhood ? Rejection.NeighborhoodUnconfirmed : Rejection.AdministrativeAreaMismatch;
            CommuteDiagnostics.Count(neighborhood ? Failure.NeighborhoodUnconfirmed : Failure.AdministrativeAreaMismatch);
            failures.Add("GeographicMismatch");
        }
        return number != null && prefix != null;
    }

    public async Task<string?> Geocode(Guid run, string address, CancellationToken ct, string kind = "Workplace")
    {
        var json = await Request(run, "Geocode", 1,
            "https://maps.googleapis.com/maps/api/geocode/json?components=country:MY&address=" +
            Uri.EscapeDataString(address) + "&key=" + Uri.EscapeDataString(options.Value.ApiKey ?? ""), null, null, ct);
        var status = Text(json, "status");
        if (trace.Active)
        {
            trace.Provider = status is "OK" or "ZERO_RESULTS" or "OVER_QUERY_LIMIT" or "OVER_DAILY_LIMIT" or
                "REQUEST_DENIED" or "INVALID_REQUEST" or "UNKNOWN_ERROR" ? status : "Unknown";
            if (status == "ZERO_RESULTS")
            {
                trace.Candidates = 0;
                trace.Reasons |= Rejection.NoCandidates;
            }
        }
        if (status == "ZERO_RESULTS") throw new LocationRejected("NoCandidates");
        if (status != "OK") throw new MapsFailure(status switch
        {
            "OVER_QUERY_LIMIT" or "OVER_DAILY_LIMIT" => "Quota", "REQUEST_DENIED" => "Denied", _ => "Provider"
        });
        var rows = json.GetProperty("results");
        if (trace.Active)
        {
            trace.Candidates = rows.GetArrayLength();
            trace.Reasons |= trace.Candidates switch { 0 => Rejection.NoCandidates, 1 => Rejection.None, _ => Rejection.MultipleCandidates };
        }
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
        if (trace.Active)
        {
            trace.Partial = failures.Contains("AddressComponentMismatch");
            trace.Country = !failures.Contains("GeographicMismatch");
            trace.PlaceId = !failures.Contains("IdentityMismatch");
            if (trace.Partial == true) trace.Reasons |= Rejection.PartialMatch;
            if (trace.Country == false) trace.Reasons |= Rejection.CountryMismatch;
            if (trace.PlaceId == false) trace.Reasons |= Rejection.InvalidPlaceId;
            trace.HasNumber = Names(parts, "street_number").Length > 0;
            trace.HasRoute = Names(parts, "route").Length > 0;
            trace.HasPostcode = Names(parts, "postal_code").Length > 0;
        }
        bool numbered = kind != "Landmark" && (kind == "Workplace" || Has(row, "street_address") ||
            Regex.IsMatch(CommutePolicy.StreetKey(address), @"^\d"));
        bool matches = numbered && MatchStreet(address, parts, areas, failures);
        if (!numbered && !Geography(query, areas)) failures.Add("GeographicMismatch");
        var precision = Text(row.GetProperty("geometry"), "location_type");
        if (trace.Active)
        {
            trace.Precision = precision is "ROOFTOP" or "GEOMETRIC_CENTER" or "RANGE_INTERPOLATED" or "APPROXIMATE"
                ? precision : "Unknown";
            if (!numbered)
            {
                var qualifiers = query.Skip(1).Where(q => q is not ("MY" or "MALAYSIA")).ToArray();
                ObserveAreas(parts, qualifiers);
                // The named-place policy only accepts locality and administrative names.
                trace.Excluded = trace.Matched & (AreaKind.Neighborhood | AreaKind.Sublocality);
                trace.Matched &= ~trace.Excluded;
                trace.Unmatched = qualifiers.Where(q => !areas.Contains(q)).Sum(q => q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
                trace.Geography = ValidationDiagnostics.Check(areas.Length > 0 && qualifiers.Length > 0, Geography(query, areas));
                if (trace.Geography != Comparison.Matched) trace.Reasons |= Rejection.AdministrativeAreaMismatch;
            }
        }
        bool street = kind != "Landmark" && Has(row, "street_address", "premise", "subpremise") &&
            (precision == "ROOFTOP" || kind == "Address" && precision == "RANGE_INTERPOLATED") &&
            matches;
        string[] buildings = ["premise", "subpremise", "apartment_building", "condominium_complex"];
        string[] targets = kind == "Landmark"
            ? [.. buildings, "shopping_mall", "train_station", "transit_station", "subway_station",
               "tourist_attraction", "point_of_interest", "establishment", "museum"] : buildings;
        if (!street && (kind == "Workplace" || kind == "Address" && numbered))
        {
            if (!Has(row, "street_address", "premise", "subpremise")) failures.Add("UnsupportedLocationType");
            if (precision != "ROOFTOP" && !(kind == "Address" && precision == "RANGE_INTERPOLATED"))
                failures.Add("InsufficientPrecision");
            if (!matches)
                failures.Add("AddressComponentMismatch");
        }
        else if (!street)
        {
            if (precision is not ("ROOFTOP" or "GEOMETRIC_CENTER")) failures.Add("InsufficientPrecision");
            if (!Has(row, targets) || Has(row, "political", "locality", "route", "postal_code") ||
                kind == "Landmark" && Has(row, "administrative_area_level_1", "administrative_area_level_2"))
                failures.Add("UnsupportedLocationType");
            var names = Names(parts, targets);
            var same = names.Any(n => SamePlace(query[0], n, areas));
            // Only a missing name may be resolved. Never retry a contradiction or a weak geocode.
            if (kind == "Landmark" && failures.Count == 0 && names.Length == 0 &&
                Has(row, PublicTypes) && SamePlace(query[0], query[0], areas) &&
                !Regex.IsMatch(query[0], @"^\d+[A-Z]? (JALAN|JLN|LORONG|PERSIARAN|LEBUHRAYA) "))
            {
                if (trace.Active)
                {
                    trace.HasName = false;
                    trace.Name = Comparison.Missing;
                    trace.PlacesAttempted = true;
                }
                try
                {
                    var (_, detail) = await LookupPlace(run, address, ct, id);
                    var regions = detail.TryGetProperty("addressComponents", out var fields) && fields.ValueKind == JsonValueKind.Array
                        ? Names(fields, "locality", "administrative_area_level_1", "administrative_area_level_2") : [];
                    if (!Malaysian(detail, "addressComponents", "shortText") || !Geography(query, regions))
                        throw new LocationRejected("GeographicMismatch");
                    if (!Has(detail, PublicTypes) || Has(detail, "political", "locality", "route", "postal_code",
                        "administrative_area_level_1", "administrative_area_level_2"))
                        throw new LocationRejected("UnsupportedLocationType");
                    var label = detail.TryGetProperty("displayName", out var display) && display.ValueKind == JsonValueKind.Object
                        ? Text(display, "text") : null;
                    if (!string.IsNullOrWhiteSpace(label)) names = [label];
                    same = SamePlace(query[0], label, regions);
                }
                catch (LocationRejected rejected)
                {
                    if (trace.Active) trace.Reasons |= Rejection.LandmarkNameMissing;
                    if (trace.Active)
                        foreach (var reason in rejected.Reasons)
                            trace.Reasons |= Enum.TryParse<Rejection>(reason, out var category) ? category : Rejection.Other;
                    throw;
                }
            }
            if (trace.Active)
            {
                trace.HasName = names.Length > 0;
                if (kind == "Landmark")
                {
                    trace.Name = ValidationDiagnostics.Check(names.Length != 0, same);
                    if (!same) trace.Reasons |= names.Length == 0 ? Rejection.LandmarkNameMissing : Rejection.LandmarkNameMismatch;
                }
                else if (!same)
                    trace.Reasons |= names.Length == 0 ? Rejection.BuildingNameMissing : Rejection.BuildingNameMismatch;
            }
            if (!same) failures.Add("IdentityMismatch");
        }
        if (trace.Active)
            foreach (var reason in failures)
                trace.Reasons |= Enum.TryParse<Rejection>(reason, out var category) ? category : Rejection.Other;
        if (failures.Count > 0) throw new LocationRejected(failures.Distinct().ToArray());
        return id;
    }
    private static readonly string[] PublicTypes = ["shopping_mall", "train_station", "transit_station",
        "subway_station", "tourist_attraction", "museum", "point_of_interest", "establishment"];

    private async Task<(string Id, JsonElement Detail)> LookupPlace(Guid run, string building, CancellationToken ct,
        string? expectedId = null)
    {
        var search = await Request(run, "Search", 1, Places + ":searchText",
            new { textQuery = building, regionCode = "MY", pageSize = 2 }, "places.id,nextPageToken", ct);
        if (!search.TryGetProperty("places", out var rows) || rows.GetArrayLength() == 0) throw new LocationRejected("NoCandidates");
        if (rows.GetArrayLength() != 1 || search.TryGetProperty("nextPageToken", out _))
            throw new LocationRejected("MultipleCandidates");
        var id = Text(rows[0], "id");
        if (id == null || !Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,256}\z")) throw new LocationRejected("IdentityMismatch");
        if (expectedId != null && expectedId != id) throw new LocationRejected("IdentityMismatch");
        var mask = expectedId == null ? "addressComponents,types,displayName" : "id,addressComponents,types,displayName";
        var detail = await Request(run, "Details", 1, Places + "/" + id, null, mask, ct);
        if (expectedId != null && Text(detail, "id") != expectedId) throw new LocationRejected("IdentityMismatch");
        return (id, detail);
    }

    public async Task<string?> Place(Guid run, string building, CancellationToken ct)
    {
        var (id, detail) = await LookupPlace(run, building, ct);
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
