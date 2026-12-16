using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OneADay.Components;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The link preview (PRD 09): what a messaging app shows when someone shares a link to the site,
/// so the person receiving it can see what it is before they tap it.
/// </summary>
public class LinkPreviewTests : BunitContext
{
    public LinkPreviewTests()
    {
        Services.AddSingleton(Options.Create(new SiteOptions { BaseUrl = "https://stumpty.com" }));
    }

    private static string? Meta(IRenderedComponent<LinkPreview> preview, string key) =>
        preview.Nodes.OfType<IElement>()
            .SingleOrDefault(m => m.GetAttribute("property") == key || m.GetAttribute("name") == key)
            ?.GetAttribute("content");

    [Fact]
    public void The_preview_names_the_site_and_says_what_it_is()
    {
        var preview = Render<LinkPreview>();

        // The title invites; the name comes from the site name, which the apps show beside it.
        Assert.Equal("Can you solve today's puzzle?", Meta(preview, "og:title"));
        Assert.Equal("Stumpty", Meta(preview, "og:site_name"));
        Assert.Equal("website", Meta(preview, "og:type"));
        // Short enough that WhatsApp, which cuts a description off after two lines, shows it whole.
        Assert.Equal("A new brain teaser every day. Free, no ads, no account.", Meta(preview, "og:description"));
        // Search results and shared links describe the site in the same words.
        Assert.Equal(Meta(preview, "og:description"), Meta(preview, "description"));
    }

    /// <summary>The preview as sent for this address, after the site's own.</summary>
    private IRenderedComponent<LinkPreview> At(string address)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        return Render<LinkPreview>();
    }

    [Fact]
    public void A_Blitz_challenge_link_says_the_score_to_beat()
    {
        // OAD-42: a chat may show the card and not the message, and iMessage shows only the picture
        // and the title, so the score goes in the title.
        var preview = At("twentyfour/blitz?beat=7");

        Assert.Equal("Can you beat 7 in 24 Blitz?", Meta(preview, "og:title"));
        Assert.Equal("Make 24 from as many hands as you can in five minutes.", Meta(preview, "og:description"));
        Assert.Equal(Meta(preview, "og:description"), Meta(preview, "description"));
        // The same picture and site name.
        Assert.Equal("https://stumpty.com/img/stumpty-card.png", Meta(preview, "og:image"));
        Assert.Equal("Stumpty", Meta(preview, "og:site_name"));
    }

    [Theory]
    [InlineData("twentyfour/blitz")]
    [InlineData("twentyfour/blitz?beat=abc")]
    [InlineData("twentyfour/blitz?beat=0")]
    [InlineData("twentyfour/blitz?beat=1000")]
    [InlineData("twentyfour/blitz?beat=%3Cb%3E7%3C%2Fb%3E")]
    [InlineData("twentyfour/blitz?score=7")]
    public void A_Blitz_link_without_a_score_it_can_read_gets_Blitzs_card_and_echoes_nothing(string address)
    {
        var preview = At(address);

        Assert.Equal("Can you beat the clock in 24 Blitz?", Meta(preview, "og:title"));
        Assert.Equal("Make 24 from as many hands as you can in five minutes.", Meta(preview, "og:description"));
    }

    [Theory]
    [InlineData("TwentyFour/Blitz?beat=7")]   // the router doesn't mind the case, so neither does the card
    [InlineData("twentyfour/blitz/?beat=7")]
    [InlineData("twentyfour/blitz?beat=7&beat=9")]   // the first, as the page reads it
    public void The_score_is_read_as_the_page_reads_it(string address)
    {
        Assert.Equal("Can you beat 7 in 24 Blitz?", Meta(At(address), "og:title"));
    }

    [Theory]
    [InlineData("twentyfour")]
    [InlineData("questions")]   // 24's old address, kept so old links land on the game
    [InlineData("TwentyFour/")]   // the router doesn't mind the case or a trailing slash
    [InlineData("Questions/")]
    [InlineData("twentyfour?beat=7")]   // a score means nothing to the normal game, and isn't echoed
    public void A_24_link_says_it_is_the_24_game(string address)
    {
        // First-visitor review, 2026-12-16: a shared 24 link showed the daily challenge's card,
        // "Can you solve today's puzzle?". iMessage shows only the picture and the title, and the
        // picture is the site's, so the title has to say it's 24.
        var preview = At(address);

        Assert.Equal("Can you make 24 from four numbers?", Meta(preview, "og:title"));
        Assert.Equal("The 24 game: add, subtract, multiply and divide. No clock.", Meta(preview, "og:description"));
        Assert.Equal(Meta(preview, "og:description"), Meta(preview, "description"));
        // The same picture and site name.
        Assert.Equal("https://stumpty.com/img/stumpty-card.png", Meta(preview, "og:image"));
        Assert.Equal("Stumpty", Meta(preview, "og:site_name"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?beat=7")]
    [InlineData("yesterday?beat=7")]
    [InlineData("twentyfour/blitzes?beat=7")]
    [InlineData("twentyfours")]
    [InlineData("twentyfour/rules")]
    [InlineData("questions/twentyfour")]
    [InlineData("about?page=twentyfour")]
    public void Every_other_page_keeps_the_sites_card(string address)
    {
        var preview = At(address);

        Assert.Equal("Can you solve today's puzzle?", Meta(preview, "og:title"));
        Assert.Equal("A new brain teaser every day. Free, no ads, no account.", Meta(preview, "og:description"));
    }

    [Fact]
    public void The_picture_is_a_full_address_on_the_site_and_a_large_card()
    {
        // The apps fetch the picture from their own servers, where a relative address means
        // nothing. Outside the running site, Assets hands the file name back as written.
        var preview = Render<LinkPreview>();

        Assert.Equal("https://stumpty.com/img/stumpty-card.png", Meta(preview, "og:image"));
        var card = Path.Combine(RepoFiles.Wwwroot, "img", "stumpty-card.png");
        Assert.Equal((1200, 630), RepoFiles.PngSize(card));
        Assert.Equal("1200", Meta(preview, "og:image:width"));
        Assert.Equal("630", Meta(preview, "og:image:height"));
        Assert.Contains("duck", Meta(preview, "og:image:alt"));
        // X shows a small square thumbnail without this.
        Assert.Equal("summary_large_image", Meta(preview, "twitter:card"));
    }

    [Fact]
    public void The_card_is_small_enough_for_whatsapp()
    {
        // WhatsApp is known to skip preview pictures over about 300 KB.
        var card = new FileInfo(Path.Combine(RepoFiles.Wwwroot, "img", "stumpty-card.png"));

        Assert.True(card.Length < 300 * 1024, $"The card is {card.Length / 1024} KB.");
    }

    [Fact]
    public void Every_page_carries_the_preview_in_its_head()
    {
        // The apps read only the page as first sent, so it has to be in App's <head>, which
        // every page shares, and not left to a page or to a script.
        var app = RepoFiles.AppRazor();
        var head = app[app.IndexOf("<head>", StringComparison.Ordinal)..app.IndexOf("</head>", StringComparison.Ordinal)];

        Assert.Contains("<LinkPreview />", head);
    }
}
