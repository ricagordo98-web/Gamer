using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gamer.Contracts.Deals;

namespace Gamer.Api.Features.Deals.Bundles;

public record HumbleListing(string Title, string Url, string? ImageUrl, string? Blurb, DateTimeOffset? EndsAt);

/// <summary>
/// Reads Humble's bundle pages. The site is a Next.js app: the data lives in the streamed "flight" payload
/// (<c>self.__next_f.push([1,"..."])</c> scripts), not in a dedicated JSON script tag.
/// </summary>
public static partial class HumbleBundleParser
{
    private const string GameType = "games";

    public static IReadOnlyList<HumbleListing> ParseListing(string html, string baseUrl)
    {
        string flight = Flight(html);
        List<HumbleListing> listings = [];
        foreach (int start in Occurrences(flight, "\"feedItems\":["))
        {
            using JsonDocument feed = JsonDocument.Parse(Balanced(flight, start + "\"feedItems\":".Length));
            foreach (JsonElement entry in feed.RootElement.EnumerateArray())
            {
                if (!entry.TryGetProperty("value", out JsonElement value) || Text(value, "category") != GameType
                    || Text(value, "url") is not { } url || !url.StartsWith("/games/", StringComparison.Ordinal))
                {
                    continue;
                }

                string title = WebUtility.HtmlDecode(Text(value, "title") ?? string.Empty);
                if (title.Length > 0)
                {
                    listings.Add(new HumbleListing(title, baseUrl + url.TrimStart('/'), Text(value, "thumbnail"), Text(value, "headline"), Date(Text(value, "endDate"))));
                }
            }
        }

        return listings.DistinctBy(listing => listing.Url).ToList();
    }

    public static StoreBundle? ParseBundle(string html, HumbleListing listing)
    {
        string flight = Flight(html);
        int page = flight.IndexOf("\"bundlePage\":{", StringComparison.Ordinal);
        int marker = page < 0 ? -1 : flight.IndexOf("\"tiers\":[", page, StringComparison.Ordinal);
        if (marker < 0)
        {
            throw new ScrapeException("The page has no bundle tiers; the store layout may have changed.");
        }

        using JsonDocument document = JsonDocument.Parse(Balanced(flight, marker + "\"tiers\":".Length));
        List<JsonElement> tiers = document.RootElement.EnumerateArray()
            .Where(tier => Price(tier) > 0 && tier.TryGetProperty("bundleItems", out JsonElement items) && items.ValueKind == JsonValueKind.Array)
            .OrderBy(Price)
            .ToList();

        Dictionary<string, StoreBundleItem> firstSeen = [];
        for (int index = 0; index < tiers.Count; index++)
        {
            foreach (JsonElement raw in tiers[index].GetProperty("bundleItems").EnumerateArray())
            {
                if (Resolve(raw, document.RootElement) is { } item && Text(item, "bundleType") == GameType && Text(item, "title") is { } title)
                {
                    firstSeen.TryAdd(Text(item, "key") ?? title, ToItem(item, title, index));
                }
            }
        }

        List<StoreBundleItem> items = firstSeen.Values.OrderBy(item => item.Tier).ThenByDescending(item => item.Msrp ?? 0).ToList();
        if (tiers.Count == 0 || items.Count == 0)
        {
            return null;
        }

        string currency = tiers[0].GetProperty("price").TryGetProperty("currencyCode", out JsonElement code) ? code.GetString() ?? "EUR" : "EUR";
        List<BundleTierDto> tierDtos = tiers.Select((tier, index) => new BundleTierDto(Price(tier), items.Count(item => item.Tier <= index))).ToList();
        return new StoreBundle(listing.Title, listing.Url, listing.ImageUrl, listing.Blurb, listing.EndsAt, currency, BundleKinds.Tiered, tierDtos, items);
    }

    // Later tiers list the items they share with an earlier tier as pointers ("$e:...:tiers:0:bundleItems:2").
    private static JsonElement? Resolve(JsonElement raw, JsonElement tiers)
    {
        if (raw.ValueKind == JsonValueKind.Object)
        {
            return raw;
        }

        Match match = Pointer().Match(raw.ValueKind == JsonValueKind.String ? raw.GetString() ?? string.Empty : string.Empty);
        if (!match.Success)
        {
            return null;
        }

        int tier = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        int item = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        if (tier >= tiers.GetArrayLength() || !tiers[tier].TryGetProperty("bundleItems", out JsonElement items) || item >= items.GetArrayLength())
        {
            return null;
        }

        return items[item].ValueKind == JsonValueKind.Object ? items[item] : null;
    }

    private static StoreBundleItem ToItem(JsonElement item, string title, int tier)
    {
        decimal? msrp = item.TryGetProperty("msrp", out JsonElement money) && money.ValueKind == JsonValueKind.Object
            && money.TryGetProperty("amount", out JsonElement amount) && amount.TryGetDecimal(out decimal value)
            ? value
            : null;
        return new StoreBundleItem(WebUtility.HtmlDecode(title), Text(item, "thumbnailImageUrl"), msrp, tier);
    }

    private static decimal Price(JsonElement tier) =>
        tier.TryGetProperty("price", out JsonElement money) && money.ValueKind == JsonValueKind.Object
            && money.TryGetProperty("amount", out JsonElement amount) && amount.TryGetDecimal(out decimal value)
            ? value
            : 0;

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static DateTimeOffset? Date(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset date) ? date : null;

    // Joins every streamed chunk of the page's Next.js payload into one text.
    private static string Flight(string html)
    {
        StringBuilder flight = new();
        foreach (Match chunk in FlightChunk().Matches(html))
        {
            try
            {
                flight.Append(JsonSerializer.Deserialize<string>($"\"{chunk.Groups[1].Value}\""));
            }
            catch (JsonException)
            {
            }
        }

        return flight.Length > 0 ? flight.ToString() : throw new ScrapeException("The page has no Next.js data; the store layout may have changed.");
    }

    private static IEnumerable<int> Occurrences(string text, string value)
    {
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            yield return index;
        }
    }

    // The JSON array or object that starts at <paramref name="start"/>, skipping brackets inside strings.
    private static string Balanced(string text, int start)
    {
        int depth = 0;
        bool inString = false;
        bool escaped = false;
        for (int index = start; index < text.Length; index++)
        {
            char c = text[index];
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (c == '"')
            {
                inString = true;
            }
            else if (c is '[' or '{')
            {
                depth++;
            }
            else if (c is ']' or '}' && --depth == 0)
            {
                return text[start..(index + 1)];
            }
        }

        throw new ScrapeException("The Next.js data is incomplete.");
    }

    [GeneratedRegex("self\\.__next_f\\.push\\(\\[1,\"((?:[^\"\\\\]|\\\\.)*)\"\\]\\)")]
    private static partial Regex FlightChunk();

    [GeneratedRegex(@"tiers:(\d+):bundleItems:(\d+)")]
    private static partial Regex Pointer();
}
