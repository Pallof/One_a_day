using Bunit;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Queue-running-dry detection (PRD 13): empty tomorrow vs running low vs healthy runway,
/// plus the warning banner on /admin.
/// </summary>
public class QueueStatusTests
{
    private static readonly DateOnly Today = new(2026, 10, 5); // Monday

    private static BrainTeaser Regular(DateOnly date) => new()
    {
        Date = date,
        Difficulty = Difficulty.Medium,
        Question = $"Q for {date}",
        Answer = "42",
    };

    [Fact]
    public void Empty_queue_flags_tomorrow_as_empty()
    {
        var status = QueueStatus.From([], Today);

        Assert.Equal(0, status.FreshDaysAhead);
        Assert.Null(status.LastFreshDay);
        Assert.True(status.IsEmptyTomorrow);
        Assert.True(status.IsLow);
        Assert.Equal("Queue empty", status.WarningHeading);
        Assert.Contains("tomorrow", status.WarningDetail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Only_a_future_pinned_teaser_still_flags_tomorrow_as_empty()
    {
        var holiday = new BrainTeaser
        {
            Date = Today.AddDays(30),
            Pinned = true,
            Difficulty = Difficulty.Easy,
            Question = "Holiday?",
            Answer = "yes",
        };

        var status = QueueStatus.From([(holiday.Date, holiday)], Today);

        Assert.Equal(0, status.FreshDaysAhead);
        Assert.True(status.IsEmptyTomorrow);
        Assert.True(status.IsLow);
    }

    [Fact]
    public void Fewer_than_five_fresh_days_flags_running_low_with_last_date()
    {
        var upcoming = Enumerable.Range(1, 3)
            .Select(offset => (Today.AddDays(offset), Regular(Today.AddDays(offset))))
            .ToList();

        var status = QueueStatus.From(upcoming, Today);

        Assert.Equal(3, status.FreshDaysAhead);
        Assert.Equal(Today.AddDays(3), status.LastFreshDay);
        Assert.False(status.IsEmptyTomorrow);
        Assert.True(status.IsLow);
        Assert.Equal("Queue running low", status.WarningHeading);
        Assert.Contains("3 new days left", status.WarningDetail);
        Assert.Contains("Thu 8 Oct", status.WarningDetail);
    }

    [Fact]
    public void Five_or_more_fresh_days_is_healthy_with_no_warning()
    {
        var upcoming = Enumerable.Range(1, QueueStatus.LowThresholdDays)
            .Select(offset => (Today.AddDays(offset), Regular(Today.AddDays(offset))))
            .ToList();

        var status = QueueStatus.From(upcoming, Today);

        Assert.Equal(QueueStatus.LowThresholdDays, status.FreshDaysAhead);
        Assert.False(status.IsEmptyTomorrow);
        Assert.False(status.IsLow);
        Assert.Null(status.WarningHeading);
        Assert.Null(status.WarningDetail);
        Assert.Null(status.WarningMessage);
    }

    [Fact]
    public void Diabolical_rerun_day_in_the_middle_does_not_falsely_trip_low_warning()
    {
        // Pick the Friday right before a Diabolical Saturday.
        var diabolicalSaturday = new DateOnly(2026, 12, 5);
        while (!DiabolicalDays.Includes(diabolicalSaturday))
        {
            diabolicalSaturday = diabolicalSaturday.AddDays(1);
        }
        var friday = diabolicalSaturday.AddDays(-1);

        // No fresh Diabolical teaser for Saturday, but 5 fresh regular teasers on Sun..Thu.
        var upcoming = Enumerable.Range(2, QueueStatus.LowThresholdDays)
            .Select(offset => (friday.AddDays(offset), Regular(friday.AddDays(offset))))
            .ToList();

        var status = QueueStatus.From(upcoming, friday);

        Assert.Equal(QueueStatus.LowThresholdDays, status.FreshDaysAhead);
        Assert.False(status.IsLow);
    }

    [Fact]
    public void Admin_shows_queue_warning_when_low_and_hides_it_when_healthy()
    {
        var today = AppTime.Today;

        using (var lowCtx = new BunitContext())
        {
            lowCtx.JSInterop.Mode = JSRuntimeMode.Loose;
            using var lowEnv = new TestEnvironment();
            lowEnv.SeedTeasers(Regular(today.AddDays(1)));
            RegisterAdminServices(lowCtx, lowEnv);

            var page = lowCtx.Render<Admin>();
            var banner = page.Find(".oad-queue-warning");
            Assert.Contains("Queue running low:", banner.TextContent);
            Assert.DoesNotContain("oad-queue-urgent", banner.ClassList);
        }

        using (var healthyCtx = new BunitContext())
        {
            healthyCtx.JSInterop.Mode = JSRuntimeMode.Loose;
            using var healthyEnv = new TestEnvironment();
            healthyEnv.SeedTeasers(
                Enumerable.Range(1, QueueStatus.LowThresholdDays)
                    .Select(i => Regular(today.AddDays(i)))
                    .ToArray());
            RegisterAdminServices(healthyCtx, healthyEnv);

            var page = healthyCtx.Render<Admin>();
            Assert.Empty(page.FindAll(".oad-queue-warning"));
        }
    }

    private static void RegisterAdminServices(BunitContext ctx, TestEnvironment env)
    {
        ctx.Services.AddSingleton(env.NewTeaserStore());
        ctx.Services.AddSingleton(env.NewStatsStore());
        ctx.Services.AddSingleton(env.NewSuggestionStore());
        ctx.Services.AddSingleton(new ImageStore(env));
        ctx.Services.AddSingleton(env.NewIssueStore());
        ctx.Services.AddSingleton(env.NewRotationStore());
        ctx.Services.AddSingleton<DailySchedule>();
        ctx.Services.AddSingleton(env.NewMetricsStore());
        ctx.Services.AddSingleton(new JudgedAnswerStore(env));
        ctx.Services.AddSingleton(new AgreedVerdictStore(env));
    }
}
