using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components.Layout;
using OneADay.Models;

namespace OneADay.Tests;

/// <summary>
/// Today's sky (PRD 09): one weather a day for everyone, picked by the season (author's decision,
/// 2026-12-08), mostly rain and snow in winter and mostly sun with the odd shower in summer;
/// drawn round the page, never on 24 Blitz.
/// </summary>
public class TodaysSkyTests : BunitContext
{
    private readonly TestEnvironment _env = new();

    /// <summary>Every day from 2000 to 2039: forty of each month.</summary>
    private static readonly DateOnly[] Days =
        Enumerable.Range(0, new DateOnly(2040, 1, 1).DayNumber - new DateOnly(2000, 1, 1).DayNumber)
            .Select(i => new DateOnly(2000, 1, 1).AddDays(i)).ToArray();

    private static double Share(IEnumerable<DateOnly> days, Func<Sky, bool> which)
    {
        var list = days.ToList();
        return list.Count(d => which(TodaysSky.For(d))) / (double)list.Count;
    }

    private static IEnumerable<DateOnly> In(params int[] months) => Days.Where(d => months.Contains(d.Month));

    // ---- the sky for a day ------------------------------------------------------------------

    [Fact]
    public void Each_months_chances_add_up_to_100()
    {
        Assert.Equal(12, TodaysSky.Chances.Count);
        Assert.All(TodaysSky.Chances, month => Assert.Equal(100, month.Sum()));
    }

    [Fact]
    public void A_day_has_one_sky_however_often_its_asked()
    {
        // Every visitor sees the same sky all day, after a restart too.
        foreach (var day in Days.Where(d => d.Day == 1))
        {
            var sky = TodaysSky.For(day);
            Assert.All(Enumerable.Range(0, 5), _ => Assert.Equal(sky, TodaysSky.For(day)));
        }
    }

    [Fact]
    public void Winter_is_mostly_rain_and_snow()
    {
        var wet = Share(In(12, 1, 2), s => s is Sky.Rain or Sky.Snow);

        Assert.InRange(wet, 0.62, 0.78);
        Assert.InRange(Share(In(12, 1, 2), s => s == Sky.Sunny), 0.05, 0.15);
    }

    [Fact]
    public void Summer_is_mostly_sunny_with_the_odd_shower_and_never_rain_or_snow()
    {
        Assert.InRange(Share(In(6, 7, 8), s => s == Sky.Sunny), 0.6, 0.73);
        Assert.InRange(Share(In(6, 7, 8), s => s == Sky.Showers), 0.15, 0.25);
        Assert.Equal(0, Share(In(6, 7, 8), s => s is Sky.Rain or Sky.Snow));
    }

    [Fact]
    public void Snow_falls_only_from_November_to_March_and_showers_only_from_March_to_October()
    {
        Assert.All(Days.Where(d => TodaysSky.For(d) == Sky.Snow), d => Assert.Contains(d.Month, new[] { 11, 12, 1, 2, 3 }));
        Assert.All(Days.Where(d => TodaysSky.For(d) == Sky.Showers), d => Assert.InRange(d.Month, 3, 10));
    }

    [Fact]
    public void Each_month_comes_out_near_its_chances()
    {
        for (var month = 1; month <= 12; month++)
        {
            foreach (var sky in Enum.GetValues<Sky>())
            {
                var chance = TodaysSky.Chances[month - 1][(int)sky] / 100.0;
                Assert.InRange(Share(In(month), s => s == sky), chance - 0.06, chance + 0.06);
            }
        }
    }

    [Fact]
    public void One_days_sky_says_nothing_about_the_next()
    {
        // As often the same as yesterday as chance would have it: a run through the month in
        // order, sunny days then cloudy ones, would come out at its chances and still be no sky.
        var same = 0;
        var expected = 0.0;
        for (var i = 1; i < Days.Length; i++)
        {
            same += TodaysSky.For(Days[i]) == TodaysSky.For(Days[i - 1]) ? 1 : 0;
            expected += TodaysSky.Chances[Days[i].Month - 1].Sum(c => c / 100.0 * (c / 100.0));
        }

        Assert.InRange(same / (double)(Days.Length - 1), expected / (Days.Length - 1) - 0.05, expected / (Days.Length - 1) + 0.05);
    }

    // ---- round the page ---------------------------------------------------------------------

    private IRenderedComponent<MainLayout> Layout(string page, DateTimeOffset now)
    {
        Services.AddSingleton<TimeProvider>(new ManualClock { Now = now });
        Services.AddReportDialog(_env);
        Services.GetRequiredService<NavigationManager>().NavigateTo(page);
        return Render<MainLayout>(p => p.Add(l => l.Body, _ => { }));
    }

    private static string ClassOf(Sky sky) => "oad-sky-" + sky.ToString().ToLowerInvariant();

    [Theory]
    [InlineData("about")]
    [InlineData("twentyfour")]
    public void The_page_and_its_header_wear_todays_sky_which_a_screen_reader_skips(string page)
    {
        var noon = new DateTimeOffset(2026, 12, 8, 20, 0, 0, TimeSpan.Zero);   // noon in California
        var sky = ClassOf(TodaysSky.For(new DateOnly(2026, 12, 8)));

        var layout = Layout(page, noon);

        var layer = layout.Find(".oad-sky");
        Assert.Contains(sky, layer.ClassList);
        Assert.Equal("true", layer.GetAttribute("aria-hidden"));
        Assert.Empty(layer.Children);
        Assert.Contains(sky, layout.Find("header.oad-header").ClassList);
    }

    [Fact]
    public void The_day_is_Californias_like_the_challenges()
    {
        // The first day from 2026-12-08 whose sky isn't the day before's: at 7am UTC on it, it's
        // still the day before in California, so that day's sky shows.
        var day = Enumerable.Range(0, 60).Select(i => new DateOnly(2026, 12, 8).AddDays(i))
            .First(d => TodaysSky.For(d) != TodaysSky.For(d.AddDays(-1)));
        var sevenUtc = new DateTimeOffset(day.Year, day.Month, day.Day, 7, 0, 0, TimeSpan.Zero);

        var layout = Layout("about", sevenUtc);

        Assert.Contains(ClassOf(TodaysSky.For(day.AddDays(-1))), layout.Find(".oad-sky").ClassList);
    }

    [Fact]
    public void Blitz_has_no_sky_and_a_plain_header()
    {
        var layout = Layout("twentyfour/blitz", new DateTimeOffset(2026, 12, 8, 20, 0, 0, TimeSpan.Zero));

        Assert.Empty(layout.FindAll(".oad-sky"));
        Assert.DoesNotContain(layout.Find("header.oad-header").ClassList, c => c.StartsWith("oad-sky"));
    }
}
