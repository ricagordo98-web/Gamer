using FluentAssertions;
using Gamer.Api.Features.Deals;
using Gamer.Api.Features.Deals.Bundles;
using Gamer.Contracts.Deals;

namespace Gamer.Tests.Api;

public sealed class BundleParsersTests
{
    private static readonly string HumbleListingHtml = Flight("""
        1f:["$","$L1",null,{"feedItems":[
          {"relationTo":"algolia-hit","value":{"url":"/games/double-fine","title":"Double Fine Bundle","thumbnail":"https://img/big.jpg","headline":"Psychic fun","endDate":"2026-11-12T05:00:00.000Z","category":"games"}},
          {"relationTo":"algolia-hit","value":{"url":"/books/python","title":"Python Books","category":"books"}},
          {"relationTo":"algolia-hit","value":{"url":"/games/double-fine","title":"Double Fine Bundle","category":"games"}}
        ],"layout":"grid"}]
        """);

    private static readonly string HumbleBundleHtml = Flight("""
        2a:{"bundlePage":{"slug":"df","tiers":[
          {"id":"1","price":{"amount":5.49,"currencyCode":"EUR"},"bundleItems":[
            {"key":"stacking","title":"Stacking","bundleType":"games","msrp":{"amount":9.99},"thumbnailImageUrl":"https://img/stacking.png"},
            {"key":"devs","title":"Day of the Devs","bundleType":"software"}]},
          {"id":"2","price":{"amount":8.79,"currencyCode":"EUR"},"bundleItems":[
            {"key":"psychonauts","title":"Psychonauts","bundleType":"games","msrp":{"amount":14.99},"thumbnailImageUrl":"https://img/psy.png"},
            "$e:props:children:0:props:children:props:bundlePage:tiers:0:bundleItems:0",
            "$e:props:children:0:props:children:props:bundlePage:tiers:0:bundleItems:1"]}
        ]}}
        """);

    private static string Flight(string json) =>
        $"<html><script>self.__next_f.push([1,{System.Text.Json.JsonSerializer.Serialize(json)}])</script></html>";

    private const string FanaticalJson = """
        {"pickandmix":[
          {"name":"Build your own Killer Bundle","slug":"killer","type":"bundle","cover_image":"cover.jpeg",
           "tiers":[{"quantity":5,"price":{"EUR":1499}},{"quantity":3,"price":{"EUR":999}}],
           "products":[{"name":"Hades","cover":"hades.jpeg"},{"name":"Celeste","cover":"celeste.jpeg"}]},
          {"name":"Python Books","slug":"python","type":"book-bundle","tiers":[{"quantity":3,"price":{"EUR":500}}],"products":[{"name":"Book"}]}
        ]}
        """;

    [Fact]
    public void ParseListing_ReturnsDistinctGameBundles()
    {
        IReadOnlyList<HumbleListing> listings = HumbleBundleParser.ParseListing(HumbleListingHtml, "https://www.humblebundle.com/");

        HumbleListing listing = listings.Should().ContainSingle().Subject;
        listing.Url.Should().Be("https://www.humblebundle.com/games/double-fine");
        listing.ImageUrl.Should().Be("https://img/big.jpg");
        listing.EndsAt.Should().Be(new DateTimeOffset(2026, 11, 12, 5, 0, 0, TimeSpan.Zero));
        listing.Blurb.Should().Be("Psychic fun");
    }

    [Fact]
    public void ParseBundle_OrdersTiersByPrice_AndAssignsEachGameItsCheapestTier()
    {
        HumbleListing listing = new("Double Fine Bundle", "https://hb/games/df", null, null, null);

        StoreBundle bundle = HumbleBundleParser.ParseBundle(HumbleBundleHtml, listing)!;

        bundle.Kind.Should().Be(BundleKinds.Tiered);
        bundle.Tiers.Should().Equal(new BundleTierDto(5.49m, 1), new BundleTierDto(8.79m, 2));
        bundle.Items.Select(i => (i.Title, i.Tier)).Should().Equal(("Stacking", 0), ("Psychonauts", 1));
        bundle.Items[1].ImageUrl.Should().Be("https://img/psy.png");
    }

    [Fact]
    public void ParseBundle_MissingData_Throws()
    {
        Action parse = () => HumbleBundleParser.ParseBundle("<html></html>", new HumbleListing("x", "u", null, null, null));

        parse.Should().Throw<ScrapeException>();
    }

    [Fact]
    public void FanaticalParse_KeepsOnlyGameBundles_WithTiersInEuros()
    {
        IReadOnlyList<StoreBundle> bundles = FanaticalBundleParser.Parse(FanaticalJson, "https://www.fanatical.com/", "EUR");

        StoreBundle bundle = bundles.Should().ContainSingle().Subject;
        bundle.Kind.Should().Be(BundleKinds.Pick);
        bundle.Url.Should().Be("https://www.fanatical.com/en/pick-and-mix/killer");
        bundle.Tiers.Should().Equal(new BundleTierDto(9.99m, 3), new BundleTierDto(14.99m, 5));
        bundle.Items.Select(i => i.Title).Should().Equal("Hades", "Celeste");
        bundle.Items[0].ImageUrl.Should().StartWith("https://fanatical.imgix.net/product/original/hades.jpeg");
    }
}
