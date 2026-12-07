using System.Text;
using FluentAssertions;
using Gamer.Api.Domain;
using Gamer.Api.Features.Deals;
using Gamer.Api.Features.Deals.Parsers;

namespace Gamer.Tests.Api;

public class StoreParsersTests
{
    private static Store CreateStore(string name, string baseUrl) =>
        new() { Name = name, BaseUrl = baseUrl, Region = "PT", Currency = "EUR" };

    [Fact]
    public void SteamParser_ReadsPricesInCents_AndSkipsItemsWithoutPrice()
    {
        const string json = """
            {"total":2,"items":[
              {"type":"app","name":"Hades","id":1145360,"price":{"currency":"EUR","initial":2499,"final":1249}},
              {"type":"app","name":"Hades Soundtrack","id":999}
            ]}
            """;

        IReadOnlyList<StoreOffer> offers = new SteamSearchParser().Parse(json, CreateStore("Steam", "https://store.steampowered.com/"));

        StoreOffer offer = offers.Should().ContainSingle().Subject;
        offer.Price.Should().Be(12.49m);
        offer.OriginalPrice.Should().Be(24.99m);
        offer.DiscountPercent.Should().Be(50);
        offer.Url.Should().Be("https://store.steampowered.com/app/1145360");
        offer.ImageUrl.Should().Be("https://cdn.akamai.steamstatic.com/steam/apps/1145360/header.jpg");
    }

    [Fact]
    public void SteamParser_InvalidJson_ThrowsParseException()
    {
        Action act = () => new SteamSearchParser().Parse("<html>nope</html>", CreateStore("Steam", "https://store.steampowered.com/"));

        act.Should().Throw<ParseException>();
    }

    [Fact]
    public void SteamSpecialsParser_ReadsDiscountedItemsFromBothSections_WithoutDuplicates()
    {
        const string json = """
            {"specials":{"items":[
              {"id":10,"name":"Cheap One","discounted":true,"discount_percent":50,"original_price":2000,"final_price":1000,"currency":"EUR"},
              {"id":11,"name":"Full Price","discounted":false,"original_price":2000,"final_price":2000,"currency":"EUR"}]},
             "top_sellers":{"items":[
              {"id":10,"name":"Cheap One","discounted":true,"discount_percent":50,"original_price":2000,"final_price":1000,"currency":"EUR"},
              {"id":12,"name":"Popular","discounted":true,"discount_percent":25,"original_price":4000,"final_price":3000,"currency":"EUR"}]}}
            """;

        IReadOnlyList<StoreOffer> offers = new SteamSpecialsParser().Parse(json, CreateStore("Steam", "https://store.steampowered.com/"));

        offers.Select(o => o.Title).Should().BeEquivalentTo("Cheap One", "Popular");
        offers.Single(o => o.Title == "Popular").DiscountPercent.Should().Be(25);
    }

    [Fact]
    public void SteamSpecialsParser_NoSections_ThrowsParseException()
    {
        Action act = () => new SteamSpecialsParser().Parse("{}", CreateStore("Steam", "https://store.steampowered.com/"));

        act.Should().Throw<ParseException>();
    }

    [Fact]
    public void HtmlParser_ReadsItemsWithSelectors_AndResolvesRelativeLinks()
    {
        const string html = """
            <div class="game"><a class="n" href="/games/hades">Hades</a><img src="/img/hades.jpg"><span class="was">24,99 €</span><span class="now">12,49 €</span></div>
            <div class="game"><a class="n" href="/games/other">Broken item</a></div>
            """;
        HtmlOfferParser parser = new(new HtmlSelectors(".game", ".n", ".now", ".was", ".n", "img"));

        IReadOnlyList<StoreOffer> offers = parser.Parse(html, CreateStore("Shop", "https://shop.test/"));

        StoreOffer offer = offers.Should().ContainSingle().Subject;
        offer.Title.Should().Be("Hades");
        offer.Price.Should().Be(12.49m);
        offer.OriginalPrice.Should().Be(24.99m);
        offer.Url.Should().Be("https://shop.test/games/hades");
        offer.ImageUrl.Should().Be("https://shop.test/img/hades.jpg");
    }

    [Fact]
    public void HtmlParser_NoItems_ThrowsNoResultsException()
    {
        HtmlOfferParser parser = new(new HtmlSelectors(".game", ".n", ".now", ".was", ".n", "img"));

        Action act = () => parser.Parse("<div id=\"app\"></div>", CreateStore("Shop", "https://shop.test/"));

        act.Should().Throw<NoResultsException>();
    }

    [Fact]
    public void HtmlParser_NoOriginalPrice_DerivesItFromDiscountBadge()
    {
        const string html = """
            <div class="item"><a class="cover" href="/g/1"><img data-src="https://cdn.test/1.jpg" src="/lazy.svg"><div class="discount"> -50% </div></a><div class="title"> Game </div><div class="price">10.00&nbsp;€</div></div>
            """;
        HtmlOfferParser parser = new(new HtmlSelectors(".item", ".title", ".price", ".retail-price", "a.cover", "a.cover img", ".discount"));

        StoreOffer offer = parser.Parse(html, CreateStore("Instant Gaming", "https://ig.test/")).Single();

        offer.Price.Should().Be(10m);
        offer.OriginalPrice.Should().Be(20m);
        offer.DiscountPercent.Should().Be(50);
        offer.ImageUrl.Should().Be("https://cdn.test/1.jpg");
    }

    [Fact]
    public void HtmlParser_NameOnlyInImageAlt_UsesAltAndNormalizer()
    {
        const string html = """
            <div class="card"><img alt="Product cover for Avowed" src="https://cdn.test/a.jpg"><a class="buy" href="/en/game/avowed"><span class="was">€39.99</span><span class="now">€19.99</span></a></div>
            """;
        HtmlOfferParser parser = new(
            new HtmlSelectors(".card", "img[alt]", ".now", ".was", "a.buy", "img"),
            name => name.Replace("Product cover for ", string.Empty, StringComparison.Ordinal));

        StoreOffer offer = parser.Parse(html, CreateStore("Fanatical", "https://fan.test/")).Single();

        offer.Title.Should().Be("Avowed");
        offer.Price.Should().Be(19.99m);
        offer.OriginalPrice.Should().Be(39.99m);
        offer.DiscountPercent.Should().Be(50);
    }

    [Fact]
    public void CheapSharkParser_ReadsDeals_AndSkipsEntriesWithoutPrice()
    {
        const string json = """
            [{"title":"Syberia II","salePrice":"11.69","normalPrice":"12.99","dealID":"abc/+=","thumb":"https://img/s.jpg"},
             {"title":"Full price","salePrice":"6.99","normalPrice":"6.99","dealID":"d2"},
             {"title":"No price","dealID":"d3"}]
            """;

        IReadOnlyList<StoreOffer> offers = new CheapSharkParser().Parse(json, CreateStore(ScraperCatalog.Gamesplanet, "https://de.gamesplanet.com/"));

        offers.Select(o => (o.Title, o.Price, o.OriginalPrice, o.DiscountPercent)).Should().Equal(("Syberia II", 11.69m, 12.99m, 10), ("Full price", 6.99m, 6.99m, 0));
        offers[0].Url.Should().Be("https://www.cheapshark.com/redirect?dealID=abc%2F%2B%3D");
        offers[0].Currency.Should().Be("USD");
        offers[0].ImageUrl.Should().Be("https://img/s.jpg");
    }

    [Theory]
    [InlineData(ScraperCatalog.Gamesplanet)]
    [InlineData(ScraperCatalog.GreenManGaming)]
    public void ScraperCatalog_BlockedStores_UseCheapShark(string storeName)
    {
        IPageFetcher fetcher = new StaticFetcher("""[{"title":"Hades","salePrice":"7.49","normalPrice":"24.99","dealID":"x"}]""");
        Store store = CreateStore(storeName, "https://example.test/");
        IStoreScraper scraper = ScraperCatalog.Create(fetcher, fetcher).Single(s => s.StoreName == storeName);

        StoreOffer offer = scraper.ListDealsAsync(store, CancellationToken.None).GetAwaiter().GetResult().Offers.Single();

        offer.Title.Should().Be("Hades");
        offer.DiscountPercent.Should().Be(70);
    }

    [Fact]
    public void ScraperCatalog_ParsesHumbleMarkup()
    {
        const string html = HumbleCards;
        Store store = CreateStore(ScraperCatalog.HumbleBundle, "https://www.humblebundle.com/");
        IPageFetcher fetcher = new StaticFetcher(html);
        IStoreScraper scraper = ScraperCatalog.Create(fetcher, fetcher).Single(s => s.StoreName == ScraperCatalog.HumbleBundle);

        StoreOffer offer = scraper.ListDealsAsync(store, CancellationToken.None).GetAwaiter().GetResult().Offers.First();

        offer.Title.Should().Be("SILENT HILL 2");
        offer.Price.Should().Be(27.99m);
        offer.OriginalPrice.Should().Be(69.98m);
        offer.Url.Should().Be("https://www.humblebundle.com/store/silent-hill-2");
    }

    [Fact]
    public void HumbleStoreParser_ReadsCards_KeepsFullPriceItems_AndSkipsDuplicates()
    {
        IReadOnlyList<StoreOffer> offers = new HumbleStoreParser().Parse(HumbleCards, CreateStore(ScraperCatalog.HumbleBundle, "https://www.humblebundle.com/"));

        offers.Select(o => (o.Title, o.Price, o.DiscountPercent)).Should().Equal(("SILENT HILL 2", 27.99m, 60), ("Celeste", 19.99m, 0));
        offers[0].ImageUrl.Should().Be("https://hb-prd.imgix.net/product-media/s.jpg");
    }

    private const string HumbleCards = """
        <html><body>
        <div data-testid="product-card"><a data-testid="product-link" href="/store/silent-hill-2"><div data-testid="product-thumbnail"><img src="/_next/image?url=https%3A%2F%2Fhb-prd.imgix.net%2Fproduct-media%2Fs.jpg&amp;w=3840&amp;q=75"></div></a>
          <div data-testid="product-card-footer"><a data-testid="product-link" href="/store/silent-hill-2"><div>SILENT HILL 2<!-- --> </div></a>
          <button><div data-testid="product-discount">-60%</div></button>
          <a data-testid="product-price"><div><div>€27.99</div><span>incl. tax</span></div></a></div></div>
        <div data-testid="product-card"><a data-testid="product-link" href="/store/silent-hill-2"><div>SILENT HILL 2</div></a><a data-testid="product-price"><div>€27.99</div></a></div>
        <div data-testid="product-card"><div data-testid="product-card-footer"><a data-testid="product-link" href="/store/celeste"><div>Celeste</div></a>
          <a data-testid="product-price"><div><div>€19.99</div></div></a></div></div>
        <div data-testid="product-card"><a data-testid="product-link" href="/store/no-price"><div>No price</div></a></div>
        </body></html>
        """;

    private sealed class StaticFetcher(string content) : IPageFetcher
    {
        public Task<string> FetchAsync(string url, string? waitForSelector, CancellationToken cancellationToken) => Task.FromResult(content);
    }
}
