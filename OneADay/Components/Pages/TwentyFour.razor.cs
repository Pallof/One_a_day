using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Components.Pages;

public partial class TwentyFour
{
    /// <summary>
    /// Where the hand on the table stands. A solve and either Impossible call end the round:
    /// the hand stays on screen, locked, until "Deal a new hand". Pass deals straight away.
    /// </summary>
    private enum RoundState { Playing, Wrong, Solved, Passed, CalledRight, CalledWrong }

    /// <summary>How the message under the buttons reads: good news, bad, or neither.</summary>
    private enum Tone { Correct, Wrong, Passed }

    /// <summary>
    /// 24 Blitz (issue 84): five minutes from Go, scored, with three passes. Set by the page at
    /// /twentyfour/blitz. A solve or a call deals the next hand at once, so a Blitz hand is never
    /// left over the way a normal one is: the round states past Wrong are the normal game's.
    /// </summary>
    [Parameter] public bool Blitz { get; set; }

    /// <summary>
    /// A friend's Blitz score to beat, from the link they sent (OAD-42), already checked by
    /// <see cref="FriendChallenge.ScoreToBeat"/>. Shown and compared with, and nothing else: it never
    /// touches the game, the score or the board.
    /// </summary>
    [Parameter] public int? ScoreToBeat { get; set; }

    private readonly Random _random = new();
    private int[] _hand = [];
    private DateTime _handDealtAt;
    private int _wrongAttempts;
    private string _expression = string.Empty;
    private string? _message;
    private Tone _tone;
    private RoundState _state = RoundState.Playing;
    private DotNetObjectReference<TwentyFour>? _selfRef;
    private readonly string _jsOwner = Guid.NewGuid().ToString("N");

    /// <summary>
    /// The first day the first line's drag sentence no longer starts "New:" (author's decision,
    /// 2026-12-08: until January 5). Pacific, like the rest of the site's days. The tag and this can
    /// go after it.
    /// </summary>
    internal static readonly DateOnly CombiningNewUntil = new(2027, 1, 5);

    private bool CombiningIsNew => DateOnly.FromDateTime(AppTime.ToPacific(Now)) < CombiningNewUntil;

    /// <summary>Whether "How to play" has opened the rest of the rules. Only a laptop folds them.</summary>
    private bool _rulesOpen;

    /// <summary>Whether the board is open: until the player folds it, in this browser.</summary>
    private bool _boardOpen = true;

    /// <summary>How far Rules has folded the rules: see <see cref="RulesFold"/>.</summary>
    private RulesFold _rules = RulesFold.Shown;

    /// <summary>
    /// The ways the rules can stand, as the script in the page's head put them on as it loaded, from
    /// what this browser remembers. Shown until then: it's only the page's own copy that's live.
    /// </summary>
    private enum RulesFold
    {
        /// <summary>All of them, as far as How to play lets on a laptop.</summary>
        Shown,

        /// <summary>
        /// A phone that has never said: folded to the first line, and Blitz's scoring, so the cards
        /// (Blitz's Go) are on the first screen (first-time-visitor review, 2026-12-16). Rules opens them.
        /// </summary>
        FirstLine,

        /// <summary>The player folded them: just the games' row.</summary>
        Hidden,
    }

    private string RulesFoldClass => _rules switch
    {
        RulesFold.FirstLine => "tf-rules-first",
        RulesFold.Hidden => "tf-rules-hidden",
        _ => "",
    };

    private bool RoundOver => _state is RoundState.Solved or RoundState.CalledRight or RoundState.CalledWrong;

    /// <summary>
    /// Nothing typed, tapped or pressed counts: a normal hand that's over, or Blitz before Go and
    /// after time's up. Checked on the server, not just by the browser's disabled buttons.
    /// </summary>
    private bool Locked => Blitz ? !BlitzInPlay : RoundOver;

    /// <summary>The server's time, which alone says when a Blitz game ends.</summary>
    private DateTime Now => Clock.GetUtcNow().UtcDateTime;

    /// <summary>A score as the page shows it, with a real minus sign below zero.</summary>
    private static string Points(int score) =>
        score < 0 ? $"\u2212{-score}" : score.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Where the hand the server's first copy of the page dealt is carried to the live copy. See
    /// <see cref="OnInitialized"/>.
    /// </summary>
    public const string DealtHandKey = "oad-24-dealt-hand";

    /// <summary>Hands the server's copy of the page over to the live one, until the page goes.</summary>
    private PersistingComponentStateSubscription _handOver;

    /// <summary>
    /// The normal game deals at once. Blitz deals nothing until Go.
    /// </summary>
    /// <remarks>
    /// Opened at its address, the page is made twice: by the server, as the HTML the browser shows
    /// first, and again once the live connection starts, which is the copy that plays. Each dealt its
    /// own hand, so the cards on screen changed for others about a second in, under a player who'd
    /// started on them (first-time-visitor review, 2026-12-16). Now the server's copy leaves its hand
    /// in the page, and the live copy plays that one. The page holds it sealed by the server's keys,
    /// so a browser can't choose its cards. Reached from another page of the site, nothing's carried:
    /// there's only the live copy, and it deals.
    /// </remarks>
    protected override void OnInitialized()
    {
        if (Blitz)
        {
            return;
        }
        if (PageState.TryTakeFromJson<int[]>(DealtHandKey, out var shown) && IsAHand(shown))
        {
            PutOnTable(shown);
        }
        else
        {
            NewHand();
        }
        _handOver = PageState.RegisterOnPersisting(() =>
        {
            PageState.PersistAsJson(DealtHandKey, _hand);
            return Task.CompletedTask;
        });
    }

    /// <summary>Four cards, each 1 to 10: anything else carried over is dealt afresh.</summary>
    private static bool IsAHand([NotNullWhen(true)] int[]? hand) =>
        hand is { Length: TwentyFourGame.HandSize }
        && hand.All(card => card is >= TwentyFourGame.LowestCard and <= TwentyFourGame.HighestCard);

    /// <summary>
    /// Which dealt cards the current expression has spent.
    /// </summary>
    /// <remarks>
    /// Recomputed on every render, and the expression box binds on <c>oninput</c>, so
    /// this follows deleting exactly as it follows typing — erase a number and its
    /// card lights straight back up. There is no separate "used" state to fall out of
    /// sync, because there is no stored state at all: it is derived from the text.
    ///
    /// Parsing goes through <see cref="Arithmetic.Operands"/>, the same parser
    /// <see cref="TwentyFourGame.Check"/> validates with, so what the cards show can
    /// never disagree with what the game accepts.
    /// </remarks>
    private bool[] UsedCards()
    {
        var flags = new bool[_hand.Length];

        // On a solve every card is spent — dimming the whole hand under the confetti
        // would read as a loss. Show the winning hand lit, and a called one too.
        if (Locked || string.IsNullOrWhiteSpace(_expression))
        {
            return flags;
        }

        var remaining = new Dictionary<decimal, int>();
        foreach (var operand in Arithmetic.Operands(_expression))
        {
            remaining[operand] = remaining.GetValueOrDefault(operand) + 1;
        }

        // Spend duplicates left to right: with a pair of 3s, typing one 3 dims the
        // first card only, so the player can still see they have another in hand.
        for (var i = 0; i < _hand.Length; i++)
        {
            var value = (decimal)_hand[i];
            if (remaining.GetValueOrDefault(value) > 0)
            {
                remaining[value]--;
                flags[i] = true;
            }
        }
        return flags;
    }

    /// <summary>
    /// Suit for the card in this position. Purely cosmetic — the game has no suits and
    /// nothing reads them — but giving duplicates different suits makes them tellable
    /// apart, which starts to matter once one of a pair dims and the other doesn't.
    /// </summary>
    private static string Suit(int index) => index switch
    {
        0 => "♠",
        1 => "♥",
        2 => "♣",
        _ => "♦",
    };

    private static string SuitColour(int index) => index is 1 or 3 ? "tf-card-red" : "tf-card-black";

    /// <summary>A dealt card keeps its suit's colour; a made one is plain ink.</summary>
    private static string CardColour(TableCard card) =>
        card.DealtAt is { } dealt ? SuitColour(dealt) : "tf-card-black";

    /// <summary>
    /// Smaller print for a made card with more to show: 10 × 10 × 10 × 10 is 10000, and a fraction
    /// stands two numbers on one card.
    /// </summary>
    private static string PipSize(Fraction value) =>
        !value.IsWhole ? (Math.Max(Math.Abs(value.Numerator), value.Denominator) >= 100 ? "tf-pip-frac tf-pip-small" : "tf-pip-frac")
        : value.ToString().Length switch
        {
            <= 2 => "",
            3 => "tf-pip-3",
            _ => "tf-pip-small",
        };

    private sealed record OperationKey(CardOperation Operation, string Name);

    /// <summary>The operations, in the order the rules give them, with names for screen readers.</summary>
    private static readonly OperationKey[] OperationKeys =
    [
        new(CardOperation.Add, "plus"),
        new(CardOperation.Subtract, "minus"),
        new(CardOperation.Multiply, "times"),
        new(CardOperation.Divide, "divided by"),
    ];

    private sealed record SymbolKey(string Text, string Name, CardOperation? Operation = null);

    /// <summary>
    /// The keypad's symbols, as the rules print them. The answer check reads − × ÷ the same
    /// as - * /, so a tapped answer and a typed one are judged alike. The four operations are the
    /// operation buttons': with a card picked they combine, and with none they type.
    /// </summary>
    private static readonly SymbolKey[] SymbolKeys =
    [
        new("+", "plus", CardOperation.Add),
        new("−", "minus", CardOperation.Subtract),
        new("×", "times", CardOperation.Multiply),
        new("÷", "divided by", CardOperation.Divide),
        new("(", "open bracket"),
        new(")", "close bracket"),
    ];

    private Task PressSymbol(SymbolKey key)
    {
        if (key.Operation is { } operation)
        {
            return Operate(operation);
        }
        Tap(key.Text);
        return Task.CompletedTask;
    }

    /// <summary>
    /// What the box shows and the player types. Typing takes over from combining: the cards go back
    /// as dealt, to dim as their numbers are typed, and nothing stays picked.
    /// </summary>
    private string Typed
    {
        get => _expression;
        set
        {
            // The box is disabled once the hand is over, but only in the browser; see Submit.
            if (Locked)
            {
                return;
            }
            if (BlitzInPlay && BlitzAnticheat.IsPasteJump(
                    _expression,
                    value,
                    Board.Anticheat.MinPasteJumpChars,
                    _lastSolvedAnswer,
                    Math.Max(0, (int)(Now - _handDealtAt).TotalMilliseconds)))
            {
                _handPasteJumps++;
                _gamePasteJumps++;
            }
            TakeOverFromCards();
            _expression = value;
        }
    }

    /// <summary>
    /// A keypad tap: adds that number or symbol to the end of the answer, spaced as it would
    /// be written — <c>(10 − 4) × 2</c>. Two numbers tapped in a row stay apart, "3 8", so
    /// the check calls it a missing symbol, not a number the player never meant.
    /// </summary>
    private void Tap(string key)
    {
        if (Locked)
        {
            return;   // disabled in the browser; see Submit
        }
        TakeOverFromCards();

        var text = _expression.TrimEnd();
        var next = text.Length == 0 || text.EndsWith('(') || key == ")"
            ? text + key
            : $"{text} {key}";
        if (next.Length <= TwentyFourGame.MaxExpressionLength)
        {
            _expression = next;
        }
    }

    /// <summary>
    /// The keypad's ⌫: takes back the last number or symbol, so one press undoes one tap —
    /// a 10 goes in one press, as it came in one.
    /// </summary>
    private void DeleteLast()
    {
        if (Locked)
        {
            return;
        }
        TakeOverFromCards();

        var text = _expression.TrimEnd();
        if (text.Length == 0)
        {
            return;
        }

        var cut = text.Length - 1;
        while (cut > 0 && char.IsDigit(text[cut]) && char.IsDigit(text[cut - 1]))
        {
            cut--;
        }
        _expression = text[..cut].TrimEnd();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            // The space bar deals the normal game's next hand. Blitz deals at once, so it leaves
            // the space bar to the page and instead registers tab-leave detection (OAD-33).
            _selfRef = DotNetObjectReference.Create(this);
            if (!Blitz)
            {
                await JS.InvokeVoidAsync("oadTwentyFour.register", _selfRef, _jsOwner);
            }
            else
            {
                try
                {
                    await JS.InvokeVoidAsync("oadTwentyFour.registerBlitz", _selfRef, _jsOwner);
                }
                catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException)
                {
                    // Page went or script missing; the game plays on.
                }
            }
            await LoadBoardFoldAsync();
            await LoadRulesFoldAsync();
            await LoadPlayerAsync();
            StateHasChanged();
        }

        if (_focusCard is { } at)
        {
            _focusCard = null;
            if (!Locked && at < Table.Cards.Count)
            {
                try
                {
                    await _cardButtons[at].FocusAsync(preventScroll: true);
                }
                catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException
                                              or InvalidOperationException)
                {
                    // The page went, or the card did: nothing to focus.
                }
            }
        }

        if (_scrollToGame)
        {
            _scrollToGame = false;
            try
            {
                await JS.InvokeVoidAsync("oadTwentyFour.scrollToGame");
            }
            catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException)
            {
                // The page went: nothing to scroll.
            }
        }

        if (_focusChoice is not ChoiceFocus.None)
        {
            var focus = _focusChoice;
            _focusChoice = ChoiceFocus.None;
            try
            {
                await (focus == ChoiceFocus.Picker ? _animalPicker : _meNote).FocusAsync(preventScroll: true);
            }
            catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException
                                          or InvalidOperationException)
            {
                // The page went: nothing to focus.
            }
        }

        if (_focusGo)
        {
            _focusGo = false;
            try
            {
                await _goButton.FocusAsync(preventScroll: true);
            }
            catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException
                                          or InvalidOperationException)
            {
                // The page went: nothing to focus.
            }
        }
    }

    /// <summary>
    /// Folds the board if this browser left it folded. It's beside the game on a laptop and under
    /// it on a phone, so folding once the page is live moves nothing the player is looking at.
    /// </summary>
    private async Task LoadBoardFoldAsync()
    {
        try
        {
            _boardOpen = !await JS.InvokeAsync<bool>("oadTwentyFour.boardHidden");
        }
        catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException)
        {
            // Nothing to go on, so it stays open.
        }
    }

    /// <summary>
    /// Takes the rules' fold from the page, which the script in its head put on as it loaded, so the
    /// live page draws what's already showing.
    /// </summary>
    private async Task LoadRulesFoldAsync()
    {
        try
        {
            _rules = await JS.InvokeAsync<string?>("oadTwentyFour.rulesFold") switch
            {
                "hidden" => RulesFold.Hidden,
                "first" => RulesFold.FirstLine,
                _ => RulesFold.Shown,
            };
        }
        catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException)
        {
            // Nothing to go on, so they show.
        }
    }

    /// <summary>
    /// Rules: folds rules that show, and opens folded ones, the phone's first-line fold among them.
    /// The browser remembers either way, so a phone opened once stays open.
    /// </summary>
    private async Task ToggleRulesAsync()
    {
        _rules = _rules == RulesFold.Shown ? RulesFold.Hidden : RulesFold.Shown;
        try
        {
            await JS.InvokeVoidAsync("oadTwentyFour.setRulesHidden", _rules == RulesFold.Hidden);
        }
        catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException)
        {
            // Not remembered, then: they stay this way for this visit only.
        }
    }

    private async Task ToggleBoardAsync()
    {
        _boardOpen = !_boardOpen;
        try
        {
            await JS.InvokeVoidAsync("oadTwentyFour.setBoardHidden", !_boardOpen);
        }
        catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException)
        {
            // Not remembered, then: it stays this way for this visit only.
        }
    }

    /// <summary>Space bar shortcut for "Deal a new hand" — only once a round is over.</summary>
    [JSInvokable]
    public Task DealFromSpaceBar()
    {
        if (!RoundOver)
        {
            return Task.CompletedTask;
        }
        return InvokeAsync(() =>
        {
            NewHand();
            StateHasChanged();
        });
    }

    /// <summary>
    /// Deals the next hand. With a note it's Pass, which may replace a hand in play; without one
    /// it's "Deal a new hand", by button or space bar, which may only once the round is over.
    /// </summary>
    private void NewHand(string? note = null)
    {
        // Blazor keeps a removed button's click alive until the browser confirms the redraw, so
        // a quick double tap on "Deal a new hand", or a client sending the click again, arrives
        // with the next hand already in play. Dealing again would be a free Pass that keeps the
        // run (found in review, 2026-10-29).
        if (Blitz || (note is null && _hand.Length > 0 && !RoundOver))
        {
            return;
        }

        Deal();
        _message = note;
        _tone = Tone.Passed;
        _state = note is null ? RoundState.Playing : RoundState.Passed;
    }

    /// <summary>A fresh hand on the table, with the answer box cleared.</summary>
    private void Deal() => PutOnTable(TwentyFourGame.Deal(_random));

    /// <summary>This hand on the table, with the answer box cleared: a fresh deal, or the one the page opened with.</summary>
    private void PutOnTable(int[] hand)
    {
        _hand = hand;
        _handDealtAt = Now;
        _wrongAttempts = 0;
        _handPasteJumps = 0;
        _handTabLeft = false;
        _handTabReturnedAt = null;
        _tabLeftPending = false;
        _honeypotHand = Blitz ? TwentyFourDifficulty.PickHoneypotHand(hand, _random) : [];
        // Let "Report an issue" name the hand on screen — this one, not the first dealt.
        OnScreen.SetHand(_hand);
        _expression = string.Empty;
        _state = RoundState.Playing;
        _ = Table;   // the new hand's cards, as dealt, with nothing picked
    }

    private async Task Submit()
    {
        // The buttons are disabled once a round is over, but only in the browser. A client
        // driving the live connection could otherwise keep "solving" the same hand, inflating
        // the run, the board and the site metrics (PRD 16).
        var now = Now;
        if (Locked || Table.Changed || await TimeIsUpAsync(now))
        {
            return;
        }

        await JudgeAsync(_expression, now);
    }

    /// <summary>
    /// Judges an answer: one typed, or the working of the last card left from combining, whose value
    /// is <paramref name="lastCard"/>. Both go through the one check (PRD 07), and on from here
    /// alike: the run, the Blitz score, the board and the site metrics.
    /// </summary>
    private async Task JudgeAsync(string typed, DateTime now, Fraction? lastCard = null)
    {
        // Capture the current hand, elapsed time, and anticheat telemetry before Blitz deals the next hand.
        var hand = _hand;
        var elapsed = now - _handDealtAt;
        var byCards = lastCard is not null;
        var wrongAttempts = _wrongAttempts;
        var pasteJumps = _handPasteJumps;
        var tabLeft = _handTabLeft || _tabLeftPending;
        var returnedAt = _handTabReturnedAt;
        var tabStillHidden = _tabLeftPending;
        var decoy = _honeypotHand;
        int? run = null;

        var check = TwentyFourGame.Check(typed, _hand);
        _message = check.Message;

        // A wrong answer leaves the run alone: try again as often as you like. Only Pass and
        // a wrong Impossible call end it (author's decision, 2026-10-29). In Blitz it costs
        // nothing but the time (author's decision, 2026-11-13).
        if (!check.IsCorrect)
        {
            // Require a valid 24 solution for the decoy hand (not just matching digits in a typo).
            if (Blitz && BlitzInPlay
                && check.Result == TwentyFourResult.WrongNumbers
                && decoy.Length == TwentyFourGame.HandSize
                && TwentyFourGame.Check(typed, decoy).IsCorrect)
            {
                _honeypotHits++;
            }
            if (!string.IsNullOrWhiteSpace(typed))
            {
                _wrongAttempts++;
            }
            _state = RoundState.Wrong;
            _tone = Tone.Wrong;
            // The last card shows its value exactly, so the message does too: 8/3, not 2.667.
            if (lastCard is { } value && check.Result == TwentyFourResult.WrongValue)
            {
                _message = $"That comes to {value}, not {TwentyFourGame.Target}.";
            }
        }
        else if (Blitz)
        {
            // The next hand goes out before the wait for the browser to keep a new player, so a
            // second Submit sent meanwhile finds a fresh hand, not this one to score again (cold
            // review, 2026-11-16).
            var returnedToSolveMs = tabStillHidden
                ? 0
                : tabLeft && returnedAt is { } ret
                    ? Math.Max(0, (int)(now - ret).TotalMilliseconds)
                    : (int?)null;
            var trimmed = typed.Trim();
            RecordBlitzHand(hand, BlitzMove.Solved, elapsed, byCards, wrongAttempts, pasteJumps, tabLeft, returnedToSolveMs, trimmed);
            _blitzFastestBuffer.Add((elapsed, [.. hand]));
            _lastSolvedAnswer = trimmed;
            _game!.Play(BlitzMove.Solved, now);
            DealBlitzHand($"{check.Message} +1 point.", Tone.Correct);
            await JoinIfNewAsync();
        }
        else
        {
            _state = RoundState.Solved;
            _tone = Tone.Correct;
            var (runMessage, reached) = await ExtendRunAsync();
            _message = $"{check.Message} {runMessage}";
            run = reached;
        }

        // Submitting is what makes a Twenty Four visitor count; opening the page isn't.
        // Blitz fastest solves are buffered until game end, and once a honeypot is hit further
        // Blitz hand metrics are suppressed so bots don't skew OAD-45 averages (OAD-33).
        if (!string.IsNullOrWhiteSpace(typed) && !(Blitz && _honeypotHits > 0))
        {
            await Metrics.TwentyFourAnswerAsync(check.IsCorrect, Blitz, elapsed, hand, run, byCards, wrongAttempts, recordFastest: !Blitz);
        }

        // Blitz too, each hand (author's request, 2026-12-09; until then only at the end, as it falls
        // over the next hand, which is already out by now).
        if (check.IsCorrect)
        {
            await CelebrateAsync();
        }
    }

    // Passing deals again and says nothing about the hand. Showing the solution would hand
    // over the answer to a puzzle the player is still capable of cracking, and saying whether
    // it could be done is what Impossible is for, at the risk of the run.
    private async Task Pass()
    {
        var now = Now;
        if (Locked || await TimeIsUpAsync(now))
        {
            return;   // disabled in the browser; see Submit
        }
        var hand = _hand;
        var elapsed = now - _handDealtAt;
        var wrongAttempts = _wrongAttempts;
        var pasteJumps = _handPasteJumps;
        var tabLeft = _handTabLeft || _tabLeftPending;
        if (Blitz)
        {
            // Three a game, and once they're gone the button goes out; a pass sent anyway counts
            // for nothing and deals nothing.
            if (!_game!.Play(BlitzMove.Pass, now))
            {
                return;
            }
            RecordBlitzHand(hand, BlitzMove.Pass, elapsed, byCards: false, wrongAttempts, pasteJumps, tabLeft, returnedToSolveMs: null, answer: null);
            DealBlitzHand(_game.PassesLeft switch
            {
                0 => "Passed. That was your last pass.",
                1 => "Passed. 1 pass left.",
                var left => $"Passed. {left} passes left.",
            }, Tone.Passed);
        }
        else
        {
            var ended = EndRun();
            NewHand(ended == 0
                ? "Passed. Here's a fresh hand."
                : $"Passed, ending your run of {ended}. Here's a fresh hand.");
        }
        if (!(Blitz && _honeypotHits > 0))
        {
            await Metrics.TwentyFourPassAsync(Blitz, elapsed, hand);
        }
    }

    /// <summary>
    /// The player says this hand can't make 24. Right, it counts like a solve; wrong, the run
    /// ends. Either way the round is over, and the page says only whether the hand could be
    /// done, never how (author's decision, 2026-10-29).
    /// </summary>
    private async Task CallImpossible()
    {
        var now = Now;
        if (Locked || await TimeIsUpAsync(now))
        {
            return;   // disabled in the browser; see Submit
        }
        var hand = _hand;
        var elapsed = now - _handDealtAt;
        var wrongAttempts = _wrongAttempts;
        var pasteJumps = _handPasteJumps;
        var tabLeft = _handTabLeft || _tabLeftPending;
        int? run = null;

        var right = !TwentyFourGame.HasSolution(_hand);
        if (Blitz)
        {
            // A wrong call costs a point (issue 84), and says no more than the normal game does.
            // Dealt before any wait for the browser, as in Submit.
            var move = right ? BlitzMove.CalledRight : BlitzMove.CalledWrong;
            RecordBlitzHand(hand, move, elapsed, byCards: false, wrongAttempts, pasteJumps, tabLeft, returnedToSolveMs: null, answer: null);
            _game!.Play(move, now);
            DealBlitzHand(right ? "Right, these four can't make 24. +1 point." : "It could be done. \u22121 point.",
                right ? Tone.Correct : Tone.Wrong);
            if (right)
            {
                await JoinIfNewAsync();
            }
        }
        else if (right)
        {
            ShowDealtCards();
            _state = RoundState.CalledRight;
            _tone = Tone.Correct;
            var (runMessage, reached) = await ExtendRunAsync();
            _message = $"Right, these four can't make 24. {runMessage}";
            run = reached;
        }
        else
        {
            ShowDealtCards();
            _state = RoundState.CalledWrong;
            _tone = Tone.Wrong;
            var ended = EndRun();
            _message = ended == 0 ? "It could be done." : $"It could be done. Your run of {ended} ends here.";
        }

        if (!(Blitz && _honeypotHits > 0))
        {
            await Metrics.TwentyFourImpossibleAsync(right, Blitz, elapsed, run, hand);
        }

        if (right)
        {
            await CelebrateAsync();
        }
    }

    /// <summary>
    /// Confetti for a hand right, solved or rightly called impossible. In Blitz it's asked for only
    /// once the next hand is dealt, so the hand is drawn whatever the browser does with it, and a
    /// page gone or offline just misses it, as at a game's end.
    /// </summary>
    private async Task CelebrateAsync()
    {
        if (Blitz)
        {
            await CelebrateNowAsync();
            return;
        }
        await JS.InvokeVoidAsync("oadCelebrate");
    }

    /// <summary>The confetti call, with nothing to say if the page has gone or is offline.</summary>
    private async Task CelebrateNowAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("oadCelebrate");
        }
        catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException)
        {
            // Played out with the page closed or offline; the score is in all the same.
        }
    }

    private async Task OnKeyDown(KeyboardEventArgs e)
    {
        // Any hand still in play, a passed one included: until 2026-10-29 Enter did nothing on
        // the hand Pass dealt until Submit was clicked once.
        if (e.Key == "Enter" && !Locked && !string.IsNullOrWhiteSpace(_expression))
        {
            await Submit();
        }
    }

    public async ValueTask DisposeAsync()
    {
        // Leaving the game: stop naming its hand in reports. First, ahead of the early return
        // below — the hand is set for every copy of the page.
        OnScreen.ClearHand(_hand);
        _handOver.Dispose();

        // Leaving mid-game ends a Blitz game, and its score stands, as if the player had stopped
        // playing: that wins nothing that sitting out the clock wouldn't.
        if (BlitzInPlay)
        {
            EndGame(_game!.IsOver(Now) ? BlitzOutcome.TimeUp : BlitzOutcome.Abandoned);
        }
        // A tick already on its way when the page goes would otherwise start the counted-down game,
        // naming a hand nobody can see in reports (cold review, 2026-12-06).
        _countdownEndsAt = null;
        _ticker?.Dispose();

        // Only the live copy of this page registered with the script. The server first
        // renders the page as plain HTML, and that copy never reaches OnAfterRenderAsync —
        // calling the script from it throws, because there's no live connection yet. That
        // logged an unhandled exception on every direct visit to /twentyfour.
        if (_selfRef is null)
        {
            return;
        }
        try
        {
            await JS.InvokeVoidAsync("oadTwentyFour.unregister", _jsOwner);
        }
        catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or JSException)
        {
            // The circuit is already gone or shutting down; nothing left to unhook.
        }
        finally
        {
            _selfRef.Dispose();
            _selfRef = null;
        }
    }
}
