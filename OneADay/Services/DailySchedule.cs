using OneADay.Models;

namespace OneADay.Services;

/// <summary>
/// Decides which teaser runs on a given day, and remembers the answer (PRD 08).
///
/// New teasers always win: while any is waiting, each day takes the next one, earliest date
/// first, from the day after the site first had it. Only when none is waiting does the
/// recycling box get opened, and the first draw after a run of new teasers reshuffles it.
/// A day once settled never changes, so an upload can't swap the question mid-day.
///
/// Diabolical questions keep to their own days (<see cref="DiabolicalDays"/>): on one, the next
/// new Diabolical question runs, or else the one that ran longest ago runs again. They never
/// run on any other day and never go in the box.
/// </summary>
public class DailySchedule(TeaserStore teasers, RotationStore rotation, Func<DateOnly>? today = null)
{
    private readonly Random _random = new();
    private readonly Func<DateOnly> _today = today ?? (() => AppTime.Today);

    /// <summary>How far ahead <see cref="Upcoming"/> looks for a pinned teaser.</summary>
    public const int UpcomingDays = 400;

    /// <summary>
    /// The teaser for <paramref name="date"/>, resolving and recording it if today is
    /// the first time anyone has asked. Safe to call on every page load.
    /// </summary>
    public BrainTeaser? ForDay(DateOnly date)
    {
        var all = teasers.GetAll();
        var arrived = rotation.NoteArrivals(all.Select(t => t.Id), _today());

        // 1. Already settled? Keep it, whatever has arrived since. A day's challenge must never
        //    change under a solver, and the 7am email has already gone out with it.
        var settled = rotation.RunFor(date);
        if (settled is not null)
        {
            var known = teasers.GetById(settled.TeaserId);
            if (known is not null)
            {
                return known;
            }
            // The teaser was deleted since; fall through and draw a replacement.
        }

        // 2. A pinned teaser on its day, a Diabolical one on a Diabolical day, or else the next new one.
        var shown = rotation.ShownIds();
        var next = Scheduled(date, all, shown, arrived, rotation.LastRuns());
        if (next is not null)
        {
            var run = rotation.RecordScheduled(date, next.Value.Teaser.Id);
            return teasers.GetById(run.TeaserId);
        }

        // 3. Otherwise recycle, starting a fresh box if new teasers have run since the last draw.
        //    A Diabolical one running for the first time doesn't count: it never goes in the box.
        var diabolical = all.Where(DiabolicalDays.IsFor).Select(t => t.Id).ToHashSet();
        var drawn = rotation.DrawFor(date, Bank(date, all, shown), _random,
                                     freshBox: rotation.NewRunsSinceLastDraw(diabolical));
        return drawn is null ? null : teasers.GetById(drawn.TeaserId);
    }

    /// <summary>The teasers the box would draw from on <paramref name="date"/>.</summary>
    public IReadOnlyList<Guid> BankOn(DateOnly date) => Bank(date, teasers.GetAll(), rotation.ShownIds());

    /// <summary>
    /// The pinned and new teasers still to come, each with the day it would run if nothing
    /// else arrives, from <paramref name="from"/> on. Days already settled are skipped, and
    /// days in between are recycled, or on a Diabolical day may rerun a Diabolical teaser. A pin
    /// more than <see cref="UpcomingDays"/> ahead is left off.
    /// </summary>
    public IReadOnlyList<(DateOnly Day, BrainTeaser Teaser)> Upcoming(DateOnly from)
    {
        var all = teasers.GetAll();
        var arrived = rotation.NoteArrivals(all.Select(t => t.Id), _today());
        var shown = new HashSet<Guid>(rotation.ShownIds());
        var lastPin = all.Where(t => t.Pinned).Select(t => t.Date).DefaultIfEmpty(from).Max();
        var lastRuns = new Dictionary<Guid, DateOnly>(rotation.LastRuns());

        var plan = new List<(DateOnly, BrainTeaser)>();
        for (var day = from; day < from.AddDays(UpcomingDays); day = day.AddDays(1))
        {
            if (day > lastPin && all.All(t => shown.Contains(t.Id)))
            {
                break;
            }
            if (rotation.RunFor(day) is { } settled)
            {
                shown.Add(settled.TeaserId);
                continue;
            }
            if (Scheduled(day, all, shown, arrived, lastRuns) is { } next)
            {
                if (!next.Again)
                {
                    plan.Add((day, next.Teaser));
                }
                shown.Add(next.Teaser.Id);
                lastRuns[next.Teaser.Id] = day;
            }
        }
        return plan;
    }

    /// <summary>
    /// What runs on <paramref name="date"/> ahead of the box, if anything, in this order:
    /// <list type="number">
    /// <item>a teaser pinned to that day;</item>
    /// <item>on a Diabolical day, the waiting Diabolical teaser with the earliest date, or else the
    /// Diabolical teaser that ran longest ago, running <c>Again</c>;</item>
    /// <item>the waiting teaser with the earliest date that isn't Diabolical.</item>
    /// </list>
    /// A gap in the dates, or a date already gone, just closes up.
    /// </summary>
    private static (BrainTeaser Teaser, bool Again)? Scheduled(
        DateOnly date,
        IReadOnlyList<BrainTeaser> all,
        IReadOnlySet<Guid> shown,
        IReadOnlyDictionary<Guid, DateOnly> arrived,
        IReadOnlyDictionary<Guid, DateOnly> lastRuns)
    {
        // Strictly from the day after the site first had it (author's decision, 2026-11-04).
        bool HereBefore(BrainTeaser t) => arrived.GetValueOrDefault(t.Id, date) < date;

        var pinned = all.FirstOrDefault(t => t.Pinned && t.Date == date && HereBefore(t));
        if (pinned is not null)
        {
            return (pinned, false);
        }

        // OrderBy is stable, so two teasers on one date keep their order in the bank.
        var waiting = all
            .Where(t => !shown.Contains(t.Id) && HereBefore(t) && !HeldForItsDay(t, date))
            .OrderBy(t => t.Date)
            .ToList();

        if (DiabolicalDays.Includes(date))
        {
            if (waiting.FirstOrDefault(DiabolicalDays.IsFor) is { } fresh)
            {
                return (fresh, false);
            }
            var again = all
                .Where(t => DiabolicalDays.IsFor(t) && shown.Contains(t.Id) && !HeldForItsDay(t, date))
                .OrderBy(t => lastRuns.GetValueOrDefault(t.Id, DateOnly.MinValue))
                .ThenBy(t => t.Date)
                .FirstOrDefault();
            if (again is not null)
            {
                return (again, true);
            }
        }

        var next = waiting.FirstOrDefault(t => !DiabolicalDays.IsFor(t));
        return next is null ? null : (next, false);
    }

    /// <summary>
    /// The box holds teasers that have run before. A new one waits its turn in the queue
    /// instead, a pinned one stays out until its day, and a Diabolical one keeps to its own days.
    /// </summary>
    private static List<Guid> Bank(DateOnly date, IReadOnlyList<BrainTeaser> all, IReadOnlySet<Guid> shown) =>
        all.Where(t => shown.Contains(t.Id) && !HeldForItsDay(t, date) && !DiabolicalDays.IsFor(t))
            .Select(t => t.Id).ToList();

    private static bool HeldForItsDay(BrainTeaser teaser, DateOnly date) => teaser.Pinned && teaser.Date > date;

    /// <summary>
    /// The challenge that ran the day before <paramref name="date"/> — the source for
    /// "yesterday's solution". None if nothing ran that day.
    /// </summary>
    /// <remarks>
    /// Read from the day history, so it follows the recycling rotation rather than the
    /// hand-written dates. An earlier version read the dates when history was thin, which
    /// anchored the page to whichever teasers had been typed in most recently — so it barely
    /// changed between new uploads, exactly the opposite of the daily churn the rotation
    /// exists to provide.
    ///
    /// A day nobody opened the site on (an outage, say) never had a challenge, and none is
    /// made up for it afterwards (2026-11-10, PRD 03). Until then this worked yesterday out
    /// like any other day, and with new teasers waiting that took the next one: its solution
    /// was published before it ever ran, and it never ran as new.
    /// </remarks>
    public BrainTeaser? PreviousBefore(DateOnly date)
    {
        var today = ForDay(date);
        var ran = rotation.RunFor(date.AddDays(-1));
        var yesterday = ran is null ? null : teasers.GetById(ran.TeaserId);

        // Never publish the answer to the challenge people are solving right now.
        // The cooldown normally keeps the two days apart, but a bank too small for it
        // to bite (one or two teasers) can land the same one on both days.
        if (yesterday is null || (today is not null && yesterday.Id == today.Id))
        {
            return null;
        }
        return yesterday;
    }
}
