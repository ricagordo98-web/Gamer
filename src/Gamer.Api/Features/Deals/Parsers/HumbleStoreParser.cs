using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Gamer.Api.Domain;

namespace Gamer.Api.Features.Deals.Parsers;

/// <summary>
/// Reads the server-rendered product cards of the Humble Store (store and search pages). The cards show the current price and the
/// discount percentage, so the original price is derived from those two.
/// </summary>
public partial class HumbleStoreParser : IOfferParser
{
    public const string CardSelector = "[data-testid=product-card]";

    public IReadOnlyList<StoreOffer> Parse(string content, Store store)
    {
        IHtmlCollection<IElement> cards = new HtmlParser().ParseDocument(content).QuerySelectorAll(CardSelector);
        if (cards.Length == 0)
        {
            throw new NoResultsException("No product cards found in the page.");
        }

        Uri baseUri = new(store.BaseUrl);
        Dictionary<string, StoreOffer> offers = new(StringComparer.OrdinalIgnoreCase);
        foreach (IElement card in cards)
        {
            if (TryRead(card, baseUri, store) is { } offer)
            {
                offers.TryAdd(offer.Url, offer);
            }
        }

        return [.. offers.Values];
    }

    private static StoreOffer? TryRead(IElement card, Uri baseUri, Store store)
    {
        IElement? link = card.QuerySelectorAll("[data-testid=product-link]").LastOrDefault();
        string name = WebUtility.HtmlDecode(link?.TextContent ?? string.Empty).Trim();
        string? href = link?.GetAttribute("href");
        Match priceMatch = Money().Match(card.QuerySelector("[data-testid=product-price]")?.TextContent ?? string.Empty);
        if (name.Length == 0 || href is null || !priceMatch.Success || !PriceParser.TryParse(priceMatch.Value, out decimal price)
            || !Uri.TryCreate(baseUri, href, out Uri? url))
        {
            return null;
        }

        decimal original = price;
        Match discount = Percent().Match(card.QuerySelector("[data-testid=product-discount]")?.TextContent ?? string.Empty);
        if (discount.Success && int.Parse(discount.Groups[1].Value) is > 0 and < 100 and int percent)
        {
            original = Math.Round(price / (1 - percent / 100m), 2);
        }

        return new StoreOffer(store.Name, name, price, original, url.GetLeftPart(UriPartial.Path), store.Currency, Image(card, baseUri));
    }

    private static string? Image(IElement card, Uri baseUri)
    {
        string? src = card.QuerySelector("[data-testid=product-thumbnail] img")?.GetAttribute("src");
        if (string.IsNullOrWhiteSpace(src))
        {
            return null;
        }

        // The page serves the picture through Next's optimiser; the original lives in the "url" parameter.
        Match original = Original().Match(src);
        return original.Success ? WebUtility.UrlDecode(original.Groups[1].Value) : Uri.TryCreate(baseUri, src, out Uri? absolute) ? absolute.ToString() : null;
    }

    [GeneratedRegex(@"[\d.,]+\d")]
    private static partial Regex Money();

    [GeneratedRegex(@"(\d+)\s*%")]
    private static partial Regex Percent();

    [GeneratedRegex(@"[?&]url=([^&]+)")]
    private static partial Regex Original();
}
