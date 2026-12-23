using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Components.Pages;

public partial class TwentyFour
{
    /// <summary>The Blitz game on, or last played this visit. Null until Go.</summary>
    private BlitzGame? _game;

    /// <summary>The Blitz game has ended, at 5:00 or when the page went, and its score is in.</summary>
    private bool _gameEnded;

    /// <summary>
    /// Counts down 3, 2, 1 before a Blitz game, then redraws its clock each whole second and ends it
    /// at 5:00 if nothing else has.
    /// </summary>
    private ITimer? _ticker;

    /// <summary>The 3, 2, 1 before a Blitz game (author's request, 2026-12-05).</summary>
    private static readonly TimeSpan Countdown = TimeSpan.FromSeconds(3);

    /// <summary>When the countdown after Go or Restart runs out, and the game starts. Null when none is on.</summary>
    private DateTime? _countdownEndsAt;

    /// <summary>The player pressed End game: it's over, scored as if time had run out.</summary>
    private bool _endedEarly;

    /// <summary>Go, and Play again: given the focus once End game, which was pressed, has gone.</summary>
    private ElementReference _goButton;
    private bool _focusGo;

    /// <summary>
    /// A countdown's begun, or its game's first hand is dealt: on a phone, the game's box is brought
    /// up, so the cards and keypad are on screen as the clock runs (author's decision, 2026-12-06).
    /// Again at the deal, as only then is the page long enough to bring them all the way up. The
    /// script leaves a laptop alone.
    /// </summary>
    private bool _scrollToGame;

    // ---- anticheat telemetry for the active Blitz game (OAD-33) -------------------------

    /// <summary>Hidden decoy hand for the current Blitz hand; empty outside an active Blitz game.</summary>
    private int[] _honeypotHand = [];

    private int _handPasteJumps;
    private bool _handTabLeft;
    private DateTime? _handTabReturnedAt;
    private bool _tabLeftPending;
    private string? _lastSolvedAnswer;

    private int _honeypotHits;
    private int _tabLeaves;
    private int _tabSwapPasses;
    private int _gamePasteJumps;
    private readonly List<BlitzHandRecord> _gameHands = [];
    private readonly List<(TimeSpan Elapsed, int[] Hand)> _blitzFastestBuffer = [];

    /// <summary>Finished Blitz replay waiting for a brand-new player's browser save to finish.</summary>
    private BlitzGameRecord? _pendingBoardRecord;

    private bool BlitzInPlay => _game is not null && !_gameEnded;

    /// <summary>The 3, 2, 1 is on: nothing is dealt and nothing counts until it's done.</summary>
    private bool Counting => _countdownEndsAt is not null;

    /// <summary>The number the countdown shows: 3, 2, then 1, each for a second.</summary>
    private int CountdownShown =>
        Math.Max(1, (int)Math.Ceiling(((_countdownEndsAt ?? Now) - Now).TotalSeconds));

    /// <summary>
    /// What the screen reader hears when a Blitz game ends, the words of the result line: null until
    /// then, and again from Go, Play again or Restart, so each game's end is news.
    /// </summary>
    private string? ResultSaid =>
        _game is { } done && !BlitzInPlay && !Counting
            ? $"{(_endedEarly ? "Game over." : "Time's up.")} You scored {Points(done.Score)}."
              + (ScoreToBeat is { } toBeat ? " " + FriendChallenge.Verdict(done.Score, toBeat) : "")
            : null;

    /// <summary>
    /// Go, and Play again once a game is over: 3, 2, 1, and then the game (author's request,
    /// 2026-12-05). Nothing is dealt until the countdown is done (issue 84).
    /// </summary>
    private void Go()
    {
        // A second Go mid-game or mid-countdown, a double tap or a click sent again, would deal a
        // fresh hand without a pass, or start the count again.
        if (!Blitz || BlitzInPlay || Counting)
        {
            return;
        }
        StartCountdown();
    }

    private void StartCountdown()
    {
        _countdownEndsAt = Now + Countdown;
        _scrollToGame = true;
        _message = null;
        _ticker?.Dispose();
        _ticker = Clock.CreateTimer(_ => _ = TickAsync(), null, UntilNextSecond(Countdown), Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// The countdown's done: the first hand, dealt only now, and five minutes from now on the
    /// server's clock, which is when the player first sees the hand, however late the tick.
    /// </summary>
    private void StartGame()
    {
        _countdownEndsAt = null;
        _game = new BlitzGame(Now);
        _gameEnded = false;
        _endedEarly = false;
        _message = null;
        ResetBlitzTelemetry();
        Deal();
        _focusCard = 0;
        _scrollToGame = true;
        _ticker?.Change(UntilNextSecond(_game.Left(Now)), Timeout.InfiniteTimeSpan);
    }

    private void ResetBlitzTelemetry()
    {
        _honeypotHits = 0;
        _tabLeaves = 0;
        _tabSwapPasses = 0;
        _gamePasteJumps = 0;
        _tabLeftPending = false;
        _lastSolvedAnswer = null;
        _gameHands.Clear();
        _blitzFastestBuffer.Clear();
        _pendingBoardRecord = null;
    }

    private void RecordBlitzHand(
        int[] hand,
        BlitzMove move,
        TimeSpan elapsed,
        bool byCards,
        int wrongAttempts,
        int pasteJumps,
        bool tabLeft,
        int? returnedToSolveMs,
        string? answer)
    {
        var profile = TwentyFourDifficulty.Classify(hand);
        _gameHands.Add(new BlitzHandRecord
        {
            Hand = [.. hand],
            Difficulty = profile.Tier,
            RouteCount = profile.RouteCount,
            RequiresFraction = profile.RequiresFraction,
            Move = move,
            DurationMs = Math.Max(0, (int)elapsed.TotalMilliseconds),
            ByCards = byCards,
            WrongAttempts = wrongAttempts,
            PasteJumps = pasteJumps,
            TabLeft = tabLeft,
            ReturnedToSolveMs = returnedToSolveMs,
            Answer = answer,
        });
    }

    /// <summary>
    /// Browser tab hid during a Blitz game (OAD-33). Records a pending tab-leave without spending a
    /// pass yet so closing a tab mid-game does not fabricate a Pass before DisposeAsync runs.
    /// </summary>
    [JSInvokable]
    public Task OnTabHidden() => InvokeAsync(async () =>
    {
        var now = Now;
        if (!BlitzInPlay || await TimeIsUpAsync(now))
        {
            return;
        }
        _tabLeftPending = true;
    });

    /// <summary>
    /// Browser tab became visible again during a Blitz game (OAD-33). If the player left the tab:
    /// spends a pass and deals a fresh hand while passes remain; at 0 passes, keeps the hand and
    /// starts the post-return solve timer.
    /// </summary>
    [JSInvokable]
    public Task OnTabVisible() => InvokeAsync(async () =>
    {
        var now = Now;
        if (!BlitzInPlay || !_tabLeftPending || await TimeIsUpAsync(now))
        {
            return;
        }

        _tabLeftPending = false;
        _tabLeaves++;
        if (_game!.PassesLeft > 0)
        {
            var hand = _hand;
            var elapsed = now - _handDealtAt;
            var wrongAttempts = _wrongAttempts;
            var pasteJumps = _handPasteJumps;
            if (_game.Play(BlitzMove.Pass, now))
            {
                _tabSwapPasses++;
                RecordBlitzHand(hand, BlitzMove.Pass, elapsed, byCards: false, wrongAttempts, pasteJumps,
                    tabLeft: true, returnedToSolveMs: null, answer: null);
                DealBlitzHand("Left the tab, so a new hand was dealt (1 pass used).", Tone.Passed);
                if (_honeypotHits == 0)
                {
                    await Metrics.TwentyFourPassAsync(blitz: true, elapsed, hand);
                }
                StateHasChanged();
            }
            return;
        }

        _handTabLeft = true;
        _handTabReturnedAt = now;
    });

    /// <summary>
    /// Restart, mid-game: a fresh game after bad hands, through the countdown again. The game left is
    /// thrown away, neither counted in the site metrics nor put on the board (author's decision,
    /// 2026-12-06: only a game the player ends, or the clock does, counts). Its hands still count as hands. A Restart that arrives once the
    /// time is up is too late: that game ended by the clock, and counts.
    /// </summary>
    private async Task Restart()
    {
        if (!BlitzInPlay || await TimeIsUpAsync(Now))
        {
            return;
        }
        if (_honeypotHits == 0 && _gamePasteJumps == 0 && _blitzFastestBuffer.Count > 0)
        {
            var preview = Board.PreviewBlitzEvaluation(_player?.Id, new BlitzGameRecord
            {
                Score = Math.Max(_game!.Score, Board.Anticheat.HoldScoreFloor),
                HandsPlayed = _game.HandsPlayed,
                PlayedAtUtc = Board.NowUtc,
                Outcome = BlitzOutcome.Abandoned,
                HoneypotHits = _honeypotHits,
                TabLeaves = _tabLeaves,
                TabSwapPasses = _tabSwapPasses,
                PasteJumps = _gamePasteJumps,
                Hands = [.. _gameHands],
            });
            if (!preview.Hold)
            {
                Metrics.BlitzFastestSolves(_blitzFastestBuffer);
            }
        }
        ResetBlitzTelemetry();
        StopGame();
        Metrics.BlitzRestart();
        _game = null;
        _gameEnded = false;
        StartCountdown();
    }

    /// <summary>
    /// End game, for a player who's had enough: over now, and scored as if the time had run out,
    /// counted and on the board alike. One that arrives once the time is up just finds it up.
    /// </summary>
    private async Task EndEarly()
    {
        if (!BlitzInPlay || await TimeIsUpAsync(Now))
        {
            return;
        }
        _endedEarly = true;
        await FinishGameAsync(BlitzOutcome.EndedEarly);
        _focusGo = true;   // End game has gone with the game: Play again, where it was pressed
    }

    /// <summary>
    /// Until a clock showing whole seconds next changes, a part-second counting as one: as each whole
    /// second of what's <paramref name="left"/> runs out. A ticker set by this changes the clock when
    /// the time does, and its last tick lands on 5:00 itself (cold review, 2026-11-16: a ticker every
    /// second from Go could show 0:01 with the game already over). The countdown keeps time the same way.
    /// </summary>
    private static TimeSpan UntilNextSecond(TimeSpan left) =>
        left - TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(left.TotalSeconds) - 1));

    /// <summary>Each whole second: the countdown or the clock redrawn, the game started after 1, and ended at 5:00.</summary>
    private async Task TickAsync()
    {
        try
        {
            await InvokeAsync(async () =>
            {
                if (_countdownEndsAt is { } go)
                {
                    if (Now >= go)
                    {
                        StartGame();
                    }
                    else
                    {
                        _ticker?.Change(UntilNextSecond(go - Now), Timeout.InfiniteTimeSpan);
                    }
                    StateHasChanged();
                    return;
                }
                if (!BlitzInPlay)
                {
                    return;
                }
                if (!await TimeIsUpAsync(Now))
                {
                    _ticker?.Change(UntilNextSecond(_game!.Left(Now)), Timeout.InfiniteTimeSpan);
                }
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException)
        {
            // The page went between the tick and its turn.
        }
    }

    /// <summary>
    /// Whether this Blitz game's time is up, ending it if so. Every move asks first, with the time
    /// it arrived, so one sent at 5:00 or after doesn't count, even before the ticker has said
    /// time's up (author's decision, 2026-11-13: no grace).
    /// </summary>
    private async Task<bool> TimeIsUpAsync(DateTime now)
    {
        if (!Blitz || _game is null || !_game.IsOver(now))
        {
            return false;
        }
        if (!_gameEnded)
        {
            await FinishGameAsync(BlitzOutcome.TimeUp);
        }
        return true;
    }

    /// <summary>The game ends, by the clock or End game: the score shown, then confetti for one above zero.</summary>
    private async Task FinishGameAsync(BlitzOutcome outcome)
    {
        EndGame(outcome);
        // The score first: from the ticker nothing redraws until this returns, and the confetti
        // waits on the browser (cold review, 2026-11-16).
        StateHasChanged();
        if (_game!.Score > 0)
        {
            await CelebrateNowAsync();
        }
    }

    /// <summary>
    /// The Blitz game is over: the clock stops, the hand leaves the table, and the score goes on
    /// the board, if this browser has a player and the score is 1 or more.
    /// </summary>
    private void EndGame(BlitzOutcome outcome)
    {
        _gameEnded = true;
        var honeypotTriggered = _honeypotHits > 0;
        var record = new BlitzGameRecord
        {
            Score = _game!.Score,
            HandsPlayed = _game.HandsPlayed,
            PlayedAtUtc = Board.NowUtc,
            Outcome = outcome,
            HoneypotHits = _honeypotHits,
            TabLeaves = _tabLeaves,
            TabSwapPasses = _tabSwapPasses,
            PasteJumps = _gamePasteJumps,
            Hands = [.. _gameHands],
        };

        BlitzEvaluation eval;
        if (_player is { } player)
        {
            eval = Board.RecordBlitzGame(player, record);
        }
        else
        {
            _pendingBoardRecord = record;
            eval = Board.PreviewBlitzEvaluation(null, record);
        }

        // Every clean game that ends ends here once, so this is where it's counted for admin and
        // the weekly summary (PRD 16). Flagged/held and honeypot-triggered runs are kept out of
        // fastest-solve and Blitz score metrics (OAD-33).
        if (!honeypotTriggered && !eval.Hold)
        {
            Metrics.BlitzFastestSolves(_blitzFastestBuffer);
            Metrics.BlitzGame(_game.Score, _game.HandsPlayed, outcome);
        }
        _blitzFastestBuffer.Clear();

        StopGame();
    }

    /// <summary>Records a finished Blitz game that was waiting on the player's browser save.</summary>
    private void FlushPendingBlitzRecord()
    {
        if (_gameEnded && _player is { } player && _pendingBoardRecord is { } record)
        {
            _pendingBoardRecord = null;
            Board.RecordBlitzGame(player, record);
        }
    }

    /// <summary>The clock stops and the hand leaves the table, for good: the end of a game, or a restart.</summary>
    private void StopGame()
    {
        _ticker?.Dispose();
        _ticker = null;
        OnScreen.ClearHand(_hand);
        _hand = [];
        _honeypotHand = [];
        _tabLeftPending = false;
        _lastSolvedAnswer = null;
        _expression = string.Empty;
    }

    /// <summary>The next Blitz hand, straight away, with what became of the last one.</summary>
    private void DealBlitzHand(string message, Tone tone)
    {
        Deal();
        _message = message;
        _tone = tone;
    }

    /// <summary>
    /// A Blitz player's first point makes them a player, as a normal game's first hand right does.
    /// If time ran out while their browser was saving them, the game ended with no one to put on
    /// the board, so their score goes on now.
    /// </summary>
    private async Task JoinIfNewAsync()
    {
        if (_player is not null)
        {
            return;
        }
        await JoinAsync();
        FlushPendingBlitzRecord();
    }
}
