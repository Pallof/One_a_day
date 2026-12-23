using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using OneADay.Models;

namespace OneADay.Components.Pages;

public partial class TwentyFour
{
    /// <summary>
    /// Hands in a row solved or rightly called impossible (PRD 07). Kept for this visit only:
    /// leaving the page ends a run, as Pass does, so a reload can't escape a hard hand.
    /// </summary>
    private int _run;

    /// <summary>
    /// Who's playing: once the browser has said, or once a new player has got a hand right. Until
    /// then a run counts but isn't on the board.
    /// </summary>
    private TwentyFourPlayer? _player;

    /// <summary>The browser has said whether it has a player. Until it has, no new one is made, or it could replace one it has.</summary>
    private bool _browserAnswered;

    /// <summary>A new player was asked for this visit. Once, whether or not the browser kept it.</summary>
    private bool _triedJoining;

    /// <summary>The animal picker is open, under "You play as".</summary>
    private bool _choosing;

    /// <summary>The animal picked in the picker, not yet kept. Empty until one is.</summary>
    private string _choice = string.Empty;

    /// <summary>Why the last choice wasn't kept, for the player. Null when there's nothing to say.</summary>
    private string? _choiceNote;

    /// <summary>A choice is being saved: a second click mustn't make a second choice meanwhile.</summary>
    private bool _saving;

    /// <summary>
    /// Where the keyboard goes once the picker opens or closes, as what was pressed has gone: the
    /// picker, or the name line. Never back to "Choose your animal": focus put there after a click
    /// would count as the keyboard's, and the space bar would open the picker again instead of
    /// dealing (cold review, 2026-12-11).
    /// </summary>
    private enum ChoiceFocus { None, Picker, Name }

    private ChoiceFocus _focusChoice;
    private ElementReference _meNote;
    private ElementReference _animalPicker;

    /// <summary>
    /// The player this browser plays as, if it has one. A browser that can't be read stays off
    /// the board this visit; one that has none gets a player at its first hand right.
    /// </summary>
    private async Task LoadPlayerAsync()
    {
        try
        {
            if (await PlayerIds.ReadAsync() is { Number: > 0 } stored && stored.Id != Guid.Empty)
            {
                _player = Board.Known(stored);
                await SettleChoiceAsync(stored);
            }
            _browserAnswered = true;
        }
        catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or InvalidOperationException
                                      or JSException)
        {
            // The browser went away, or won't store anything. The game plays on regardless.
        }

        // Hands solved while the browser was still answering. A Blitz score goes on the board only
        // when its game ends.
        if (_player is null && (_run > 0 || _game is { Score: > 0 }))
        {
            await JoinAsync();
        }
        if (_player is { } player && _run > 0)
        {
            Board.Record(player, _run);
        }
        FlushPendingBlitzRecord();
    }

    /// <summary>
    /// Puts what the browser and the boards know of the player's choice in step, once the page has
    /// the player as the boards know them. Their rows go under the animal they chose, as a choice
    /// whose reply was lost, or a page open since, may have left them under the old name. And a
    /// browser holding a copy from before, or another choice, gets the boards' one back.
    /// </summary>
    private async Task SettleChoiceAsync(TwentyFourPlayer stored)
    {
        if (_player is not { HasChosen: true } player)
        {
            return;
        }
        Board.Rename(player);
        if (player != stored)
        {
            try
            {
                await PlayerIds.WriteAsync(player);
            }
            catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or InvalidOperationException
                                          or JSException)
            {
                // It's put right on the next visit; the boards hold the choice meanwhile.
            }
        }
    }

    /// <summary>
    /// Makes this browser a player, with the next number, the first time it gets a hand right.
    /// Only once the browser has said it has none, and only once a visit. Only a player the
    /// browser keeps goes on the board: one it won't save would put each visit on under a new
    /// name (PRD 07).
    /// </summary>
    private async Task JoinAsync()
    {
        if (!_browserAnswered || _triedJoining)
        {
            return;
        }
        _triedJoining = true;
        if (Board.NewPlayer() is not { } player)
        {
            return;   // the number couldn't be saved; the board logs it
        }
        try
        {
            await PlayerIds.WriteAsync(player);
            _player = player;
        }
        catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or InvalidOperationException
                                      or JSException)
        {
            // The browser won't keep it. Its number goes unused.
        }
    }

    /// <summary>Opens the animal picker, for a player who hasn't chosen yet.</summary>
    private void OpenChoice()
    {
        if (_player is not { HasChosen: false })
        {
            return;
        }
        _choosing = true;
        _choice = string.Empty;
        _choiceNote = null;
        _focusChoice = ChoiceFocus.Picker;
    }

    /// <summary>Closes the picker, choosing nothing.</summary>
    private void CloseChoice()
    {
        _choosing = false;
        _focusChoice = ChoiceFocus.Name;
    }

    /// <summary>
    /// Keeps the animal picked: in the browser first, then on the boards. One choice each (author's
    /// decision, 2026-12-11), so a player who has chosen, here, in another tab, or as the boards
    /// show, can't choose again, nor make two choices with two quick clicks. Only a choice the
    /// browser keeps goes on the boards: otherwise the player's next visit would bring back their
    /// old name, and another choice with it.
    /// </summary>
    private async Task ChooseAsync()
    {
        if (_saving || !_choosing || _player is not { } me)
        {
            return;
        }
        _saving = true;
        _choiceNote = null;
        try
        {
            // Read afresh: another tab may have chosen since this page read the player.
            var stored = await PlayerIds.ReadAsync();
            if (stored is not null && stored.Id != me.Id)
            {
                _choiceNote = "This browser plays as someone else now. Reload the page to see who.";
                CloseChosen();
                return;
            }
            var known = Board.Known(stored is { HasChosen: true } ? stored : me);
            if (known.HasChosen)
            {
                // A choice whose reply was lost lands here on the next try, so its rows follow now.
                _player = known;
                await SettleChoiceAsync(stored ?? me);
                _choiceNote = "You've already chosen your animal.";
                CloseChosen();
                return;
            }
            if (Board.Choose(known, _choice) is not { } chosen)
            {
                // Being chosen in another tab, or not an animal on the list: only a page that's
                // been tampered with sends one of those.
                _choiceNote = PlayerName.IsAnimal(_choice) ? "Your animal is being chosen in another tab." : null;
                CloseChosen();
                return;
            }
            try
            {
                await PlayerIds.WriteAsync(chosen);
            }
            catch
            {
                Board.Abandon(chosen);
                throw;
            }
            _player = chosen;
            Board.Rename(chosen);
            CloseChosen();
        }
        catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or InvalidOperationException
                                      or JSException)
        {
            // The browser didn't say it kept it: the player stays as they were, with their choice
            // still to make. If it was kept after all, the boards catch up at the next read.
            _choiceNote = "Your browser didn't save that, so your animal hasn't changed. Try again later.";
        }
        finally
        {
            _saving = false;
        }
    }

    /// <summary>Closes the picker after a choice, kept or not, with the keyboard on the name line.</summary>
    private void CloseChosen()
    {
        _choosing = false;
        _focusChoice = ChoiceFocus.Name;
    }

    /// <summary>One more hand in a row, onto the board if it earns a place.</summary>
    private async Task<(string Message, int Run)> ExtendRunAsync()
    {
        var run = ++_run;
        if (_player is null)
        {
            await JoinAsync();
        }
        if (_player is { } player)
        {
            Board.Record(player, run);
        }
        return (run == 1 ? "That starts a run." : $"That's {run} in a row.", run);
    }

    /// <summary>The run is over. Returns how long it was, 0 when there was none.</summary>
    private int EndRun()
    {
        var ended = _run;
        _run = 0;
        return ended;
    }
}
