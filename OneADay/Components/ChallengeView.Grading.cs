using Microsoft.JSInterop;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Components;

public partial class ChallengeView
{
    /// <summary>Wrong answers before we suggest a change of scene.</summary>
    private const int AttemptsBeforeNudge = 3;

    /// <summary>Quiet minutes before we assume they're stuck and staring.</summary>
    private const int IdleMinutesBeforeNudge = 5;

    /// <summary>Remembers a dismissal, so the nudge is a suggestion and not a nag.</summary>
    private const string NudgeDismissedKey = "oad-24-nudge-dismissed";

    /// <summary>
    /// How long the closeness flair stays up before it goes (PRD 02). The page takes it away
    /// itself rather than leaving it to the fade in the stylesheet: a visitor who asks for less
    /// motion has every animation switched off, and the flair would never leave. The fade's
    /// length in ChallengeView.razor.css matches this.
    /// </summary>
    public static readonly TimeSpan FlairShowsFor = TimeSpan.FromSeconds(5);

    /// <summary>What the closeness flair says: the band, "warmer" or "colder", and its colour.</summary>
    private sealed record Flair(string Text, string? Direction, string Tone);

    /// <summary>The closeness flair showing now; null once it has gone (PRD 02).</summary>
    private Flair? _flair;

    /// <summary>Counts flairs, so each new one is a new element and pops up afresh.</summary>
    private int _flairCount;

    private ITimer? _flairTimer;

    /// <summary>
    /// The band of the last reading on this page, for "warmer" or "colder" when the band changes.
    /// Not kept anywhere else, so a refresh starts without one. The count of readings is the
    /// server's, so a refresh doesn't reset that.
    /// </summary>
    private ClosenessBand? _lastBand;

    /// <summary>Last line shown from each flair pool on this page, so a pool doesn't repeat itself back-to-back.</summary>
    private readonly Dictionary<IReadOnlyList<string>, string> _lastFlairLines = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Whether this page has shown a band. Only then does a spent allowance say so: on a shared
    /// or unknown address the readings can be gone before someone's first guess, and "That's
    /// all" would be news of readings they never had (cold review of 2026-11-27).
    /// </summary>
    private bool _hadReading;

    // ---- the Twenty Four nudge ------------------------------------------------
    private bool _showNudge;

    /// <summary>Once dismissed it never returns — persisted, so a reload doesn't nag.</summary>
    private bool _nudgeDismissed;

    private Timer? _idleTimer;

    /// <summary>
    /// Reveals the nudge, unless it has been dismissed. Safe to call from any trigger;
    /// whichever fires first wins and the rest become no-ops.
    /// </summary>
    private void ShowNudge()
    {
        if (_nudgeDismissed || !IsDaily)
        {
            return;
        }
        _showNudge = true;
        StopIdleTimer();   // it has served its purpose either way
    }

    private async Task DismissNudge()
    {
        _showNudge = false;
        _nudgeDismissed = true;
        StopIdleTimer();

        try
        {
            await LocalStorage.SetAsync(NudgeDismissedKey, true);
        }
        catch (Exception)
        {
            // Storage blocked or the circuit went away. Losing the preference only
            // means they may see it once more — not worth surfacing.
        }
    }

    /// <summary>
    /// (Re)starts the quiet-period countdown. Called on every keystroke and every
    /// submission, so the clock measures time since they last did anything — a person
    /// typing steadily is not stuck.
    /// </summary>
    private void RestartIdleTimer()
    {
        if (_nudgeDismissed || _showNudge || !IsDaily)
        {
            return;
        }

        StopIdleTimer();
        _idleTimer = new Timer(
            _ => InvokeAsync(() => { ShowNudge(); StateHasChanged(); }),
            null,
            TimeSpan.FromMinutes(IdleMinutesBeforeNudge),
            Timeout.InfiniteTimeSpan);   // one shot, not a repeat
    }

    private void StopIdleTimer()
    {
        _idleTimer?.Dispose();
        _idleTimer = null;
    }

    /// <summary>Any keystroke counts as activity — someone typing is not stuck.</summary>
    private void OnTyping() => RestartIdleTimer();

    private async Task CheckAnswer()
    {
        // Once solved or revealed, the box and the button are disabled — but only in the
        // browser. A client driving the live connection can still call this, and every call
        // would count as another correct answer in everyone's statistics. Re-solving still
        // works the intended way: come back to the page and start fresh.
        // _checking too: an answer waiting on Jev must not be counted twice by a second click.
        if (_solved || _revealed || _checking || string.IsNullOrWhiteSpace(_submission))
        {
            return;
        }

        // The maxlength attribute handles honest browsers; this backstops
        // anything that bypasses it (e.g. crafted SignalR messages). The same number as the
        // attribute: 300, or 600 on an explanation question (PRD 01).
        var maxLength = Teaser.MaxSubmissionLength();
        if (_submission.Length > maxLength)
        {
            _submission = _submission[..maxLength];
        }

        _attempts++;
        bool correct;
        _checking = true;
        // What was sent, even if they carry on typing while it's checked: the closeness meter
        // reads it after Jev's wait too. The address is for this visitor's share of today's
        // questions to Jev, and of the meter's readings.
        var submitted = _submission;
        var visitor = VisitorAddress.Key(HttpAccessor.HttpContext?.Connection.RemoteIpAddress);
        var teaser = Teaser;
        AnswerCounted? counted = null;
        try
        {
            correct = await Grader.IsCorrectAsync(teaser, submitted, visitor);

            // Any answer to the daily challenge keeps the streak, right or wrong (author's decision,
            // 2026-12-07). Read while the button still says "Checking", so the dialog opens with
            // it in and a second click meanwhile counts nothing. The puzzle's own day, not the
            // clock's (PRD 12).
            if (IsDaily && !PageGone(teaser))
            {
                counted = await Streaks.AnsweredAsync(_day, correct);
            }
        }
        finally
        {
            _checking = false;
        }

        // Left, or a new puzzle came, while the answer was checked. It still counts in the
        // statistics, but there's no page to show it on, and a timer started now would outlive
        // the page and reload whatever is open at midnight (cold review, 2026-12-07).
        if (PageGone(teaser))
        {
            Stats.RecordSubmission(teaser.Id, correct);
            if (IsDaily)
            {
                await Metrics.AnswerAsync(teaser.Id, correct);
            }
            return;
        }

        HideFlair();
        _streak = counted?.Streak;
        _wonFirstTry = counted?.WonFirstTry == true;
        if (correct)
        {
            _solved = true;
            _feedback = $"Correct! Solved in {_attempts} {Wording.Plural(_attempts, "attempt")}.";
            if (IsDaily)
            {
                StartCountdown();
                _showSolved = true;
                _focusSolvedDialog = true;
                // Drawn now. A handler that has waited is otherwise drawn again only when it ends,
                // after the counting and the confetti below (cold review, 2026-12-07).
                StateHasChanged();
            }
        }
        else
        {
            _missed++;
            _feedback = CanReveal
                ? "Not quite. Try again, or reveal the solution."
                : "Not quite. Try again.";

            switch (Meter.Read(Teaser, submitted, visitor))
            {
                case { Band: { } band }:
                    // Which way only when the band changed: every guess would be a binary search.
                    var again = _lastBand == band;
                    var bandPool = ClosenessFlair.LinesFor(band, again);
                    _lastFlairLines.TryGetValue(bandPool, out var lastBandLine);
                    var text = ClosenessFlair.BandLine(band, again, Random.Shared, avoid: lastBandLine);
                    _lastFlairLines[bandPool] = text;

                    string? direction = null;
                    if (_lastBand is { } last && last != band)
                    {
                        var dirPool = ClosenessFlair.DirectionLines(warmer: band > last);
                        _lastFlairLines.TryGetValue(dirPool, out var lastDirLine);
                        direction = ClosenessFlair.DirectionLine(last, band, Random.Shared, avoid: lastDirLine);
                        if (direction is not null)
                        {
                            _lastFlairLines[dirPool] = direction;
                        }
                    }

                    ShowFlair(new Flair(text, direction, band.ToString().ToLowerInvariant()));
                    _lastBand = band;
                    _hadReading = true;
                    break;
                case { IsRightNumber: true }:
                    ShowFlair(new Flair("That number's right. Try typing just the answer.", null, "right"));
                    break;
                case { IsUsedUp: true } when _hadReading:
                    ShowFlair(new Flair("That's all the closeness readings for today. Your answers are still checked.", null, "quiet"));
                    break;
            }

            // Struggling. Offer a change of scene rather than letting them grind —
            // and only after several genuine tries, so it never reads as "give up".
            if (_attempts >= AttemptsBeforeNudge)
            {
                ShowNudge();
            }
            else
            {
                RestartIdleTimer();   // still going; reset the quiet clock
            }
        }

        Stats.RecordSubmission(Teaser.Id, _solved);
        _stats = Stats.Get(Teaser.Id);
        if (IsDaily)
        {
            await Metrics.AnswerAsync(Teaser.Id, correct: _solved);
        }

        if (_solved && !PageGone(teaser))
        {
            await JS.InvokeVoidAsync("oadCelebrate");
        }
    }

    /// <summary>
    /// This solve won the day its gold star: the badge, and the star's pop in the dialog. Both have
    /// to say so: the browser's record, so reloading after a wrong answer, or solving again later
    /// the same day, earns nothing (cold review, 2026-12-08); and the page's count, so the badge
    /// never sits beside "Solved in 2 attempts".
    /// </summary>
    private bool SolvedFirstTry => _attempts == 1 && _wonFirstTry;

    /// <summary>
    /// What "Challenge a friend" sends after a solve: "on my first try" only with the badge, so only
    /// for the answer that won the day's star (author's decision, 2026-12-09).
    /// </summary>
    private string SolvedShareText => FriendChallenge.SolvedLine(SolvedFirstTry);

    /// <summary>Whether the page that asked about <paramref name="teaser"/> has gone, or moved on to another puzzle.</summary>
    private bool PageGone(BrainTeaser teaser) => _disposed || teaser.Id != _renderedTeaserId;

    /// <summary>Pops up a new flair, and takes it away after <see cref="FlairShowsFor"/>.</summary>
    private void ShowFlair(Flair flair)
    {
        HideFlair();
        _flair = flair;
        var shown = ++_flairCount;
        _flairTimer = Clock.CreateTimer(_ => InvokeAsync(() =>
        {
            // A timer already let go can still fire once; it mustn't take a newer flair away.
            if (_flairCount == shown)
            {
                HideFlair();
                StateHasChanged();
            }
        }), null, FlairShowsFor, Timeout.InfiniteTimeSpan);
    }

    private void HideFlair()
    {
        _flair = null;
        _flairTimer?.Dispose();
        _flairTimer = null;
    }
}
