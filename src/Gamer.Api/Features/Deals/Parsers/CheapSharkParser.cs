using System.Globalization;
using System.Net;
using System.Text.Json;
using Gamer.Api.Domain;

namespace Gamer.Api.Features.Deals.Parsers;

/// <summary>
/// Reads CheapShark's public deals API (cheapshark.com/api/1.0/deals), used for the stores whose own sites block automated access.
/// CheapShark quotes its prices in US dollars; the offer link goes through CheapShark's redirect to the store's product page.
/// </summary>
public class CheapSharkParser : IOfferParser
{
    public const string Currency = "USD";
    public const int PageSize = 60;

    public static string DealsUrl(int storeId, string? title, bool onSaleOnly, int page) =>
        $"https://www.cheapshark.com/api/1.0/deals?storeID={storeId}&pageSize={PageSize}&pageNumber={page}&sortBy=Savings"
        + (onSaleOnly ? "&onSale=1" : string.Empty)
        + (string.IsNullOrWhiteSpace(title) ? string.Empty : $"&title={Uri.EscapeDataString(title)}");

    public IReadOnlyList<StoreOffer> Parse(string content, Store store)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(content);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new ParseException("CheapShark response is not a list of deals.");
            }

            List<StoreOffer> offers = [];
            foreach (JsonElement deal in document.RootElement.EnumerateArray())
            {
                if (TryRead(deal, store) is { } offer)
                {
                    offers.Add(offer);
                }
            }

            return offers;
        }
        catch (JsonException exception)
        {
            throw new ParseException("CheapShark response is not valid JSON.", exception);
        }
    }

    private static StoreOffer? TryRead(JsonElement deal, Store store)
    {
        string? title = Text(deal, "title");
        string? dealId = Text(deal, "dealID");
        if (title is null || dealId is null || Price(deal, "salePrice") is not { } sale)
        {
            return null;
        }

        decimal normal = Price(deal, "normalPrice") is { } full && full > sale ? full : sale;
        return new StoreOffer(
            store.Name,
            WebUtility.HtmlDecode(title),
            sale,
            normal,
            $"https://www.cheapshark.com/redirect?dealID={Uri.EscapeDataString(dealId)}",
            Currency,
            Text(deal, "thumb"));
    }

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static decimal? Price(JsonElement element, string property) =>
        Text(element, property) is { } text && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value) ? value : null;
}
