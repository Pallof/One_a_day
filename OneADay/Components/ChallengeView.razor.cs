using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Components;

public partial class ChallengeView
{
    [Parameter, EditorRequired] public BrainTeaser Teaser { get; set; } = default!;

    /// <summary>Italic note shown above the question (e.g. the home page fallback message).</summary>
    [Parameter] public string? Note { get; set; }

    /// <summary>Whether "Reveal solution" may appear after enough attempts. Keep false for today's challenge.</summary>
    [Parameter] public bool CanReveal { get; set; }

    /// <summary>Daily challenge only: after solving, show the countdown to the next challenge.</summary>
    [Parameter] public bool IsDaily { get; set; }

    /// <summary>Daily challenge only: How to play was asked for, from the menu (OAD-44).</summary>
    [Parameter] public bool ShowHowToPlay { get; set; }

    /// <summary>
    /// The day the puzzle is for, as the page that chose it says, so the puzzle and its day come
    /// from one reading of the clock (cold review, 2026-12-07). Without it, the day the puzzle was
    /// loaded.
    /// </summary>
    [Parameter] public DateOnly? Day { get; set; }

    /// <summary>The rounding note, while the box takes answers (PRD 01).</summary>
    private bool RoundingNoteShown => !_solved && !_revealed && Teaser.ShowsRoundingNote();

    private Guid _renderedTeaserId;

    /// <summary>Set once the page has gone, for an answer still being checked.</summary>
    private bool _disposed;

    /// <summary>
    /// The Pacific day of the puzzle on screen: <see cref="Day"/>, or else the day it was loaded.
    /// For the line over the question and the streak (PRD 12). Set once per puzzle, not on every
    /// redraw: typing redraws the page, and past midnight that put tomorrow's date over the puzzle
    /// still showing (cold review, 2026-12-05).
    /// </summary>
    private DateOnly _day;

    /// <summary>The puzzle last counted as seen, so a new one (at midnight) counts too.</summary>
    private Guid _countedSeenId;

    private string _submission = string.Empty;
    private string? _feedback;
    private bool _solved;
    private bool _revealed;
    private int _attempts;

    /// <summary>Answers to this puzzle judged wrong. Unlike <see cref="_attempts"/>, only once the check is done.</summary>
    private int _missed;

    /// <summary>While an answer is with the grader, which can wait up to five seconds on Jev (PRD 02).</summary>
    private bool _checking;

    /// <summary>
    /// This browser's streak, set at each answer to the daily challenge (PRD 12); null on any other
    /// page, before the first answer, or when it couldn't be kept.
    /// </summary>
    private Streak? _streak;

    /// <summary>The last answer won the day its gold star (PRD 12). Set afresh at each answer.</summary>
    private bool _wonFirstTry;

    private StatsSnapshot? _stats;
    private Timer? _countdownTimer;
    private DateOnly _solvedOn;

    /// <summary>Whether the solve dialog is up. Dismissed, it does not come back.</summary>
    private bool _showSolved;

    private ElementReference _solvedDialog;
    private ElementReference _answerHeading;

    /// <summary>Set once, so focus moves to the dialog on the render that opens it.</summary>
    private bool _focusSolvedDialog;

    /// <summary>The dialog element last given focus: each dialog drawn is focused once, and only once it's drawn.</summary>
    private string? _focusedDialogId;

    // ---- the daily email, offered after a solve (PRD 15) ---------------------

    /// <summary>What the offer says, in the dialog and in the block that stays.</summary>
    private const string SignUpOffer = "Get tomorrow's challenge by email";

    /// <summary>Whether the sign-up is drawn: from an offer being pressed until it closes.</summary>
    private bool _signUpOpen;

    /// <summary>Set as the sign-up closes, so focus goes back to the offer on the next render.</summary>
    private bool _focusSignUpOffer;

    private ElementReference _dialogSignUpOffer;
    private ElementReference _blockSignUpOffer;

    protected override void OnParametersSet()
    {
        if (_renderedTeaserId == Teaser.Id)
        {
            return;
        }
        _renderedTeaserId = Teaser.Id;
        _day = Day ?? DateOnly.FromDateTime(AppTime.ToPacific(Clock.GetUtcNow().UtcDateTime));
        _submission = string.Empty;
        _feedback = null;
        _solved = false;
        _revealed = false;
        _attempts = 0;
        _missed = 0;
        _showSolved = false;
        _signUpOpen = false;   // offered after a solve, so it goes with the solve
        _focusSignUpOffer = false;
        HideFlair();
        _lastBand = null;
        _hadReading = false;
        _streak = null;   // shown before a solve too, so a new puzzle starts without the last one's
        _stats = Stats.Get(Teaser.Id);
        StopCountdown();
        // Let "Report an issue" name the question being viewed.
        TeaserContext.Set(Teaser);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Move focus into the dialog the render it appears, so keyboard and screen
        // reader users land on it rather than being left behind on the submit button
        // with an announcement they can't reach.
        // Not before it's drawn. This runs once the browser confirms a render, and that can be a
        // render from before the dialog: the solve waits on the browser for the streak, the page
        // redraws meanwhile, and the browser's word on that redraw can come in after the dialog
        // was asked for. Focusing a dialog not yet drawn throws, and that took the page down
        // (found by hand, 2026-12-06). A dialog is drawn once its element has an id; a new one
        // gets a new id.
        if (_focusSolvedDialog && _solvedDialog.Id is { } dialogId && dialogId != _focusedDialogId)
        {
            _focusSolvedDialog = false;
            _focusedDialogId = dialogId;
            try
            {
                await _solvedDialog.FocusAsync();
            }
            catch (JSDisconnectedException)
            {
                // Circuit went away mid-celebration; nothing to focus.
            }
        }

        // The sign-up has closed: focus goes back to the offer that opened it, rather than being
        // lost with the dialog, so Escape then closes the solve dialog too. The dialog's offer while
        // that's up, or else the block's. Both were drawn before the sign-up could open, and stay
        // while the page is solved; a new puzzle clears this, so it never aims at an offer gone.
        if (_focusSignUpOffer)
        {
            _focusSignUpOffer = false;
            try
            {
                await (_showSolved ? _dialogSignUpOffer : _blockSignUpOffer).FocusAsync();
            }
            catch (JSDisconnectedException)
            {
                // Circuit went away; nothing to focus.
            }
        }

        // Only ever runs in a live browser, never in the plain HTML render — which is what
        // keeps page-fetching bots out of the counts (PRD 16).
        if (IsDaily && _countedSeenId != Teaser.Id)
        {
            _countedSeenId = Teaser.Id;
            await Metrics.PuzzleSeenAsync(Teaser.Id);
        }

        if (!firstRender)
        {
            return;
        }
        // Respect an earlier dismissal before any trigger can fire. Read through
        // ReadOrDefaultAsync: a value this server can no longer decrypt — after the key ring is
        // rotated, restored or moved — would otherwise throw from here and kill the circuit.
        // An unreadable value just means the nudge shows once more, the harmless way to be wrong.
        _nudgeDismissed = await LocalStorage.ReadOrDefaultAsync<bool>(NudgeDismissedKey);

        // Start the quiet-period clock from the moment the page is usable.
        RestartIdleTimer();
    }

    private void DismissSolved()
    {
        _showSolved = false;
        // Only once the celebration is out of the way — two panels at once would be
        // shouting, and the dialog is the thing they actually earned.
        ShowNudge();
    }

    /// <summary>An offer of the daily email was pressed: the sign-up is drawn, and opens over everything.</summary>
    private void OpenSignUp() => _signUpOpen = true;

    /// <summary>The sign-up closed: it goes, and focus goes back to the offer.</summary>
    private void SignUpClosed()
    {
        _signUpOpen = false;
        _focusSignUpOffer = true;
    }

    /// <summary>Escape closes the dialog, as every dialog should.</summary>
    private void OnSolvedKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Escape")
        {
            _showSolved = false;
        }
    }

    /// <summary>
    /// After How to play's Got it, focus goes to the answer box's heading rather than being lost
    /// with the button: a keyboard or screen reader user carries on from the box. The heading, not
    /// the box, so a phone's keyboard doesn't pop up.
    /// </summary>
    private async Task FocusAnswerHeading()
    {
        try
        {
            await _answerHeading.FocusAsync();
        }
        catch (Exception)
        {
            // The page went away, or the heading isn't drawn; nothing to focus.
        }
    }

    private void StartCountdown()
    {
        _solvedOn = AppTime.Today;
        _countdownTimer ??= new Timer(_ => InvokeAsync(OnCountdownTick), null,
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    private void OnCountdownTick()
    {
        // Midnight Pacific passed: the next challenge is live, load it.
        if (AppTime.Today != _solvedOn)
        {
            StopCountdown();
            Nav.NavigateTo(Nav.Uri, forceLoad: true);
            return;
        }
        StateHasChanged();
    }

    private void StopCountdown()
    {
        _countdownTimer?.Dispose();
        _countdownTimer = null;
    }

    private static string FormatCountdown(TimeSpan remaining) =>
        $"{(int)remaining.TotalHours:D2}:{remaining.Minutes:D2}:{remaining.Seconds:D2}";

    public void Dispose()
    {
        _disposed = true;
        StopCountdown();
        // Without this the idle timer outlives the component and fires into a dead
        // circuit five minutes after someone navigates away.
        StopIdleTimer();
        HideFlair();
        // Navigating away: stop attributing issue reports to this question.
        TeaserContext.Clear(_renderedTeaserId);
    }
}
