using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Renderer = Microsoft.AspNetCore.Components.RenderTree.Renderer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using OneADay.Components;

namespace OneADay.Tests;

/// <summary>
/// The "Challenge a friend" button (OAD-42): a real button carrying the words and the absolute link,
/// handed to the script that shares or copies them inside the press, and saying how that went, on
/// the button and to a screen reader. The script itself, wwwroot/js/share.js, is checked by hand.
/// </summary>
public class ShareButtonTests : BunitContext
{
    private readonly ManualClock _clock = new();

    public ShareButtonTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<TimeProvider>(_clock);
    }

    private IRenderedComponent<ShareButton> Button(string path = "twentyfour/blitz?beat=7") =>
        Render<ShareButton>(p => p
            .Add(c => c.Label, "Challenge a friend")
            .Add(c => c.Text, "I scored 7 in 24 Blitz. Can you beat it?")
            .Add(c => c.Path, path));

    private static Task Report(IRenderedComponent<ShareButton> cut, string outcome) =>
        cut.InvokeAsync(() => cut.Instance.Shared(outcome));

    private static string Label(IRenderedComponent<ShareButton> cut) => cut.Find("button").TextContent.Trim();

    private static string Heard(IRenderedComponent<ShareButton> cut) =>
        cut.Find(".sh-status[role=status]").TextContent.Trim();

    /// <summary>
    /// The keys on the button's elements, from what Blazor rendered. bUnit draws the page afresh at
    /// each render, so its elements can't say whether Blazor kept one or made a new one; a key that
    /// changes is what makes Blazor make a new one.
    /// </summary>
#pragma warning disable BL0006 // RenderTreeFrame inspection is test-only, to verify Blazor @key changes in bUnit.
    private object[] Keys(IRenderedComponent<ShareButton> cut)
    {
        var frames = (ArrayRange<RenderTreeFrame>)typeof(Renderer)
            .GetMethod("GetCurrentRenderTreeFrames", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(Renderer, [cut.ComponentId])!;
        return Enumerable.Range(0, frames.Count).Select(i => frames.Array[i])
            .Where(f => f.FrameType == RenderTreeFrameType.Element && f.ElementKey is not null)
            .Select(f => f.ElementKey!)
            .ToArray();
    }
#pragma warning restore BL0006

    [Fact]
    public void It_is_a_real_button_carrying_the_words_and_the_absolute_link()
    {
        var button = Button().Find("button");

        Assert.Equal("button", button.GetAttribute("type"));
        Assert.Equal("Challenge a friend", button.TextContent.Trim());
        Assert.Equal("I scored 7 in 24 Blitz. Can you beat it?", button.GetAttribute("data-share-text"));
        // From the address the visitor is on, so it works pasted anywhere.
        Assert.Equal("http://localhost/twentyfour/blitz?beat=7", button.GetAttribute("data-share-url"));
    }

    [Fact]
    public void The_home_page_link_is_the_sites_own_address()
    {
        Assert.Equal("http://localhost/", Button(path: "").Find("button").GetAttribute("data-share-url"));
    }

    [Fact]
    public void Once_drawn_the_button_is_handed_to_the_script_with_a_way_back()
    {
        var cut = Button();

        var attach = Assert.Single(JSInterop.Invocations, i => i.Identifier == "oadShare.attach");
        Assert.Equal(cut.Find("button").GetAttribute("blazor:elementReference"), ((ElementReference)attach.Arguments[0]!).Id);
        Assert.Same(cut.Instance, ((DotNetObjectReference<ShareButton>)attach.Arguments[1]!).Value);

        cut.Render();
        Assert.Single(JSInterop.Invocations, i => i.Identifier == "oadShare.attach");   // once, not every redraw
    }

    [Fact]
    public void A_missing_script_breaks_nothing()
    {
        JSInterop.SetupVoid("oadShare.attach", _ => true).SetException(new JSException("oadShare is not defined"));

        var cut = Button();

        Assert.Equal("Challenge a friend", Label(cut));
    }

    [Fact]
    public async Task Copied_says_so_on_the_button_and_to_a_screen_reader_then_goes_back_after_four_seconds()
    {
        var cut = Button();
        Assert.Equal("", Heard(cut));   // the live region is there, empty, before anything is said

        await Report(cut, "copied");

        Assert.Equal("Link copied", Label(cut));
        Assert.Equal("Link copied. Paste it to a friend.", Heard(cut));
        Assert.Empty(cut.FindAll(".sh-by-hand"));
        var timer = Assert.Single(_clock.Running);
        Assert.Equal(TimeSpan.FromSeconds(4), timer.DueTime);

        await cut.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(4)));

        Assert.Equal("Challenge a friend", Label(cut));
        Assert.Equal("", Heard(cut));
    }

    [Fact]
    public async Task A_second_press_is_heard_again_and_the_first_ones_timer_cant_take_it_away()
    {
        var cut = Button();
        await Report(cut, "copied");
        var first = Assert.Single(Keys(cut));
        var firstTimer = Assert.Single(_clock.Running);

        await Report(cut, "copied");

        // The same words in a new element, which a screen reader reads out; the same element with
        // the same words would change nothing it could hear.
        Assert.NotEqual(first, Assert.Single(Keys(cut)));
        Assert.Equal("Link copied. Paste it to a friend.", Heard(cut));
        Assert.True(firstTimer.Disposed);
        // A timer let go can still fire once.
        await cut.InvokeAsync(firstTimer.FireLate);
        Assert.Equal("Link copied", Label(cut));
        Assert.Equal("Link copied. Paste it to a friend.", Heard(cut));
    }

    [Fact]
    public async Task Couldnt_copy_shows_the_words_to_copy_by_hand_and_says_where_they_are()
    {
        var cut = Button();

        await Report(cut, "failed");

        Assert.Equal("Couldn't copy", Label(cut));
        Assert.Equal("Couldn't copy. The words to send are under the button.", Heard(cut));
        Assert.Equal("I scored 7 in 24 Blitz. Can you beat it? http://localhost/twentyfour/blitz?beat=7",
            cut.Find(".sh-by-hand .sh-words").TextContent.Trim());

        // They stay once the button has gone back, and a copy that works later says it worked.
        await cut.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(4)));
        Assert.Equal("Challenge a friend", Label(cut));
        Assert.Single(cut.FindAll(".sh-by-hand"));
        await Report(cut, "copied");
        Assert.Equal("Link copied. Paste it to a friend.", Heard(cut));
    }

    [Theory]
    [InlineData("shared")]
    [InlineData("cancelled")]
    [InlineData("anything else")]
    public async Task A_phones_share_menu_was_its_own_answer_so_the_button_says_nothing_more(string outcome)
    {
        var cut = Button();

        await Report(cut, outcome);

        Assert.Equal("Challenge a friend", Label(cut));
        Assert.Equal("", Heard(cut));
        Assert.Empty(cut.FindAll(".sh-by-hand"));
        Assert.Empty(_clock.Running);
    }

    [Fact]
    public void Every_page_loads_the_script_which_uses_a_share_menu_only_on_a_touch_screen_and_otherwise_copies()
    {
        Assert.Contains("<script src=\"@Assets[\"js/share.js\"]\"></script>", RepoFiles.AppRazor());

        var script = File.ReadAllText(Path.Combine(RepoFiles.Wwwroot, "js", "share.js"));
        var send = script[script.IndexOf("send: async function", StringComparison.Ordinal)..];
        // The share menu only on a touch screen; a laptop's goes to the clipboard.
        Assert.Matches(@"if \(touch && navigator\.share", send);
        Assert.Contains("matchMedia('(pointer: coarse)')", send);
        Assert.Contains("return 'cancelled';", send);
        // Then the clipboard, then the older way, then giving up, in that order.
        var order = new[] { "const words = text + ' ' + url;", "navigator.clipboard.writeText(words)", "return 'copied';", "copyTheOldWay(words) ? 'copied' : 'failed'" }
            .Select(part => send.IndexOf(part, StringComparison.Ordinal)).ToArray();
        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);
        Assert.Contains("document.execCommand('copy')", script);
        // Read from the button at the press, and the outcome sent back to the component.
        Assert.Contains("getAttribute('data-share-text')", script);
        Assert.Contains("getAttribute('data-share-url')", script);
        Assert.Contains("button.oadShareRef.invokeMethodAsync('Shared', outcome)", script);
        // From the cold review: the latest component is told, not the first; a second tap mid-share
        // does nothing; another share menu already open is no reason to copy over it; and the older
        // way selects by range, which an iPhone needs.
        var attach = script[..script.IndexOf("send: async function", StringComparison.Ordinal)];
        Assert.True(attach.IndexOf("button.oadShareRef = dotNetRef;", StringComparison.Ordinal)
                    is var keeps and >= 0 && keeps < attach.IndexOf("if (button.oadShareAttached)", StringComparison.Ordinal),
            "The latest reference should be kept before the early return for a button already attached.");
        Assert.Matches(@"if \(button\.oadSharing\) \{\s*return;", attach);
        Assert.Contains("e.name === 'InvalidStateError'", send);
        Assert.Contains("box.setSelectionRange(0, words.length);", script);
    }

    [Fact]
    public async Task The_way_back_is_let_go_with_the_button()
    {
        var cut = Button();
        var reference = (DotNetObjectReference<ShareButton>)Assert.Single(JSInterop.Invocations, i => i.Identifier == "oadShare.attach").Arguments[1]!;
        Assert.Same(cut.Instance, reference.Value);

        await DisposeComponentsAsync();

        Assert.Throws<ObjectDisposedException>(() => reference.Value);
    }

    [Fact]
    public async Task Word_that_comes_back_after_the_page_has_gone_changes_nothing()
    {
        var cut = Button();
        var button = cut.Instance;
        await Report(cut, "copied");
        var timer = Assert.Single(_clock.Running);

        await DisposeComponentsAsync();

        Assert.True(timer.Disposed);
        button.Shared("copied");   // throws if it tries to draw a page that's gone
        Assert.Empty(_clock.Running);
    }
}
