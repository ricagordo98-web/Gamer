using Gamer.Api.Domain;
using Gamer.Api.Features.Deals.Parsers;

namespace Gamer.Api.Features.Deals;

public static class ScraperCatalog
{
    public const string Steam = "Steam";
    public const string HumbleBundle = "Humble Bundle";
    public const string Fanatical = "Fanatical";
    public const string Gamesplanet = "Gamesplanet";
    public const string GreenManGaming = "Green Man Gaming";
    public const string InstantGaming = "Instant Gaming";

    private const string CoverPrefix = "Product cover for ";

    // Gamesplanet and Green Man Gaming sit behind bot protection (Cloudflare / Fastly challenges) that automated browsers cannot pass,
    // so their prices come from CheapShark's public deals API instead (store ids as listed by CheapShark).
    private const int CheapSharkGamesplanet = 27;
    private const int CheapSharkGreenManGaming = 3;

    public static IReadOnlyList<IStoreScraper> Create(IPageFetcher http, IPageFetcher browser)
    {
        IReadOnlyList<IPageFetcher> httpFirst = [http, browser];
        IReadOnlyList<IPageFetcher> browserOnly = [browser];

        IOfferParser steamSearch = new SteamSearchParser();
        IOfferParser humble = new HumbleStoreParser();
        HtmlOfferParser fanatical = new(
            new HtmlSelectors(
                ".HitCardContainer", "img[alt]", ".card-price", ".was-price",
                "a.hitCardStripe__content__purchase__price", ".product-cover-container img", ".card-saving", ".CountdownTimer"),
            name => name.StartsWith(CoverPrefix, StringComparison.OrdinalIgnoreCase) ? name[CoverPrefix.Length..] : name);
        HtmlOfferParser instantGaming = new(new HtmlSelectors(
            ".item", ".title", ".price", ".retail-price", "a.cover", "a.cover img", ".discount"));
        IOfferParser cheapShark = new CheapSharkParser();
        IReadOnlyList<IPageFetcher> httpOnly = [http];

        return
        [
            new FetchingScraper(Steam,
                new ScraperPages(
                    (store, query) => $"{store.BaseUrl}api/storesearch/?term={Uri.EscapeDataString(query)}&l=portuguese&cc={store.Region}",
                    store => $"{store.BaseUrl}api/featuredcategories?l=portuguese&cc={store.Region}",
                    steamSearch, new SteamSpecialsParser(), null),
                httpFirst),
            new FetchingScraper(HumbleBundle,
                new ScraperPages(
                    (store, query) => $"{store.BaseUrl}search?query={Uri.EscapeDataString(query)}",
                    store => $"{store.BaseUrl}store?sort=bestselling",
                    humble, humble, HumbleStoreParser.CardSelector,
                    (store, _) => $"{store.BaseUrl}store?sort=bestselling"),
                browserOnly),
            new FetchingScraper(Fanatical,
                new ScraperPages(
                    (store, query) => $"{store.BaseUrl}en/search?search={Uri.EscapeDataString(query)}",
                    store => $"{store.BaseUrl}en/on-sale",
                    fanatical, fanatical, ".HitCardContainer",
                    (store, page) => $"{store.BaseUrl}en/search?page={page}"),
                browserOnly),
            CheapSharkScraper(Gamesplanet, CheapSharkGamesplanet, cheapShark, httpOnly),
            CheapSharkScraper(GreenManGaming, CheapSharkGreenManGaming, cheapShark, httpOnly),
            new FetchingScraper(InstantGaming,
                new ScraperPages(
                    (store, query) => $"{store.BaseUrl}pt/pesquisar/?q={Uri.EscapeDataString(query)}",
                    store => $"{store.BaseUrl}pt/pesquisar/?sort_by=bestsellers_desc",
                    instantGaming, instantGaming, ".item",
                    (store, page) => $"{store.BaseUrl}pt/pesquisar/?sort_by=bestsellers_desc&page={page}"),
                browserOnly),
        ];
    }

    private static FetchingScraper CheapSharkScraper(string storeName, int storeId, IOfferParser parser, IReadOnlyList<IPageFetcher> fetchers) =>
        new(storeName,
            new ScraperPages(
                (_, query) => CheapSharkParser.DealsUrl(storeId, query, false, 0),
                _ => CheapSharkParser.DealsUrl(storeId, null, true, 0),
                parser, parser, null,
                (_, page) => CheapSharkParser.DealsUrl(storeId, null, false, page - 1)),
            fetchers);
}
