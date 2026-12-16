using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Bunit;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OneADay.Components.Pages;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Suggest a teaser (PRD 06) as the server first sends it, the HTML a browser shows until the page
/// is live. Rendered by the framework's own HTML renderer, the one that makes that copy.
/// </summary>
public class ContactPageTests : BunitContext
{
    private readonly TestEnvironment _env = new();

    public ContactPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_env.NewSuggestionStore());
        Services.AddSingleton(new EmailNotifier(Options.Create(new EmailOptions()), NullLogger<EmailNotifier>.Instance));
        Services.AddSingleton<IHttpContextAccessor>(FixedHttpContextAccessor.From("203.0.113.7"));
        Services.AddSingleton(IpHasher.WithKey("contact-page-tests-fixed-key-0000000"));
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
    }

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>
    /// The difficulty is Medium from the first moment, as it is once the page is live. A select's
    /// value means nothing to a browser: an option must be marked, and the server marks one only by
    /// its value. Without values the browser showed Easy, its first, then Medium once the page went
    /// live (first-time-visitor review, 2026-12-16).
    /// </summary>
    [Fact]
    public async Task The_page_as_first_sent_has_Medium_chosen()
    {
        await using var server = new HtmlRenderer(Services, NullLoggerFactory.Instance);
        var html = await server.Dispatcher.InvokeAsync(async () =>
            (await server.RenderComponentAsync<Contact>()).ToHtmlString());

        var difficulty = (IHtmlSelectElement)new HtmlParser().ParseDocument(html).QuerySelector("#difficulty")!;

        Assert.Equal("Medium", difficulty.Value);
        Assert.Equal(["Easy", "Medium", "Hard"], difficulty.Options.Select(option => option.Value));
        Assert.Equal(["Medium"], difficulty.Options.Where(option => option.HasAttribute("selected")).Select(option => option.Value));
    }
}
