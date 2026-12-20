using Bunit;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Queue-running-dry detection (PRD 13): empty tomorrow vs running low vs healthy runway,
/// unsettled-today accounting, and the warning banner on /admin.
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
    public void One_fresh_day_uses_singular_wording_and_stops_at_mid_schedule_gap()
    {
        var tomorrow = Regular(Today.AddDays(1));
        var holiday = new BrainTeaser
        {
            Date = Today.AddDays(30),
            Pinned = true,
            Difficulty = Difficulty.Easy,
            Question = "Holiday?",
            Answer = "yes",
        };

        var status = QueueStatus.From([(tomorrow.Date, tomorrow), (holiday.Date, holiday)], Today);

        Assert.Equal(1, status.FreshDaysAhead);
        Assert.Equal(Today.AddDays(1), status.LastFreshDay);
        Assert.Contains("1 new day left", status.WarningDetail);
        Assert.Contains("Tue 6 Oct", status.WarningDetail);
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
    public void Direct_construction_with_null_last_day_does_not_throw()
    {
        var status = new QueueStatus(2, null);

        Assert.Equal("2 new days left.", status.WarningDetail);
    }

    [Fact]
    public void Exact_threshold_boundaries_pin_admin_at_five_and_weekly_email_at_eight()
    {
        // Admin default threshold is 5: 4 warns, 5 is healthy.
        var four = Enumerable.Range(1, 4)
            .Select(offset => (Today.AddDays(offset), Regular(Today.AddDays(offset))))
            .ToList();
        var five = Enumerable.Range(1, 5)
            .Select(offset => (Today.AddDays(offset), Regular(Today.AddDays(offset))))
            .ToList();

        Assert.True(QueueStatus.From(four, Today).IsLow);
        Assert.False(QueueStatus.From(five, Today).IsLow);

        // Weekly summary threshold is 8 (sends every 7 days): 7 warns, 8 is healthy.
        var seven = Enumerable.Range(1, 7)
            .Select(offset => (Today.AddDays(offset), Regular(Today.AddDays(offset))))
            .ToList();
        var eight = Enumerable.Range(1, 8)
            .Select(offset => (Today.AddDays(offset), Regular(Today.AddDays(offset))))
            .ToList();

        var sevenStatus = QueueStatus.From(seven, Today, QueueStatus.WeeklyEmailLowThresholdDays);
        var eightStatus = QueueStatus.From(eight, Today, QueueStatus.WeeklyEmailLowThresholdDays);

        Assert.True(sevenStatus.IsLow);
        Assert.Contains("7 new days left", sevenStatus.WarningDetail);
        Assert.False(eightStatus.IsLow);
        Assert.Null(eightStatus.WarningMessage);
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
    public void Admin_accounts_for_unsettled_today_and_distinguishes_empty_low_and_healthy()
    {
        var today = AppTime.Today;

        // 1 pre-existing teaser with today unsettled: today will consume it, so tomorrow is EMPTY (urgent).
        using (var emptyCtx = new BunitContext())
        {
            emptyCtx.JSInterop.Mode = JSRuntimeMode.Loose;
            using var env = new TestEnvironment();
            env.SeedTeasers(Regular(today));
            RegisterAdminServices(emptyCtx, env);

            var page = emptyCtx.Render<Admin>();
            var banner = page.Find(".oad-queue-warning");
            Assert.Contains("Queue empty:", banner.TextContent);
            Assert.Contains("oad-queue-urgent", banner.ClassList);
        }

        // 2 pre-existing teasers with today unsettled: today takes 1, leaving 1 new day for tomorrow (low, not urgent).
        using (var lowCtx = new BunitContext())
        {
            lowCtx.JSInterop.Mode = JSRuntimeMode.Loose;
            using var env = new TestEnvironment();
            env.SeedTeasers(Regular(today), Regular(today.AddDays(1)));
            RegisterAdminServices(lowCtx, env);

            var page = lowCtx.Render<Admin>();
            var banner = page.Find(".oad-queue-warning");
            Assert.Contains("Queue running low:", banner.TextContent);
            Assert.Contains("1 new day left", banner.TextContent);
            Assert.DoesNotContain("oad-queue-urgent", banner.ClassList);
        }

        // 1 teaser that arrived TODAY waits for tomorrow even when today is unsettled -> 1 new day left.
        using (var arrivedTodayCtx = new BunitContext())
        {
            arrivedTodayCtx.JSInterop.Mode = JSRuntimeMode.Loose;
            using var env = new TestEnvironment();
            var freshToday = Regular(today.AddDays(1));
            env.SeedTeasers(freshToday);
            env.WriteDataFile("rotation.json", JsonSerializer.Serialize(new RotationState
            {
                Arrived = new Dictionary<Guid, DateOnly> { [freshToday.Id] = today },
            }));
            RegisterAdminServices(arrivedTodayCtx, env);

            var page = arrivedTodayCtx.Render<Admin>();
            var banner = page.Find(".oad-queue-warning");
            Assert.Contains("Queue running low:", banner.TextContent);
            Assert.Contains("1 new day left", banner.TextContent);
        }

        // 6 pre-existing teasers with today unsettled: today takes 1, leaving 5 ahead -> healthy (no banner).
        using (var healthyCtx = new BunitContext())
        {
            healthyCtx.JSInterop.Mode = JSRuntimeMode.Loose;
            using var env = new TestEnvironment();
            env.SeedTeasers(
                Enumerable.Range(0, QueueStatus.LowThresholdDays + 1)
                    .Select(i => Regular(today.AddDays(i)))
                    .ToArray());
            RegisterAdminServices(healthyCtx, env);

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
