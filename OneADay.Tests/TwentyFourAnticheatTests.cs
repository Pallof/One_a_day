using System.Reflection;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OneADay.Components;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// 24 Blitz anticheat (OAD-33): 715-hand difficulty classification, paste-jump and speed/flatness
/// evaluation, shadow-held Blitz scores with one-writer-per-file decisions, honeypot and held-run
/// exclusion from OAD-45 metrics, deferred tab-leave handling, weekly-only normal board, and local
/// /admin review UI.
/// </summary>
public class TwentyFourAnticheatTests : BunitContext
{
    private static readonly FieldInfo HandField =
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly TestEnvironment _env = new();
    private DateTime _now = new(2026, 12, 21, 20, 0, 0, DateTimeKind.Utc);   // noon Pacific
    private static readonly TwentyFourPlayer Alice = new(Guid.Parse("11111111-1111-4111-8111-111111111111"), 1);
    private static readonly TwentyFourPlayer Bob = new(Guid.Parse("22222222-2222-4222-8222-222222222222"), 2);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _env.Dispose();
        }
    }

    // ---- 715-hand difficulty classifier ------------------------------------------------------

    [Fact]
    public void Difficulty_classifier_agrees_with_solver_across_all_715_hands()
    {
        var solvable = 0;
        var impossible = 0;
        var tiers = new Dictionary<HandDifficulty, int>();

        for (var a = 1; a <= 10; a++)
        for (var b = a; b <= 10; b++)
        for (var c = b; c <= 10; c++)
        for (var d = c; d <= 10; d++)
        {
            int[] hand = [a, b, c, d];
            var profile = TwentyFourDifficulty.Classify(hand);
            Assert.Equal(TwentyFourGame.HasSolution(hand), profile.Solvable);
            if (profile.Solvable)
            {
                solvable++;
                Assert.True(profile.RouteCount >= 1);
            }
            else
            {
                impossible++;
                Assert.Equal(0, profile.RouteCount);
                Assert.False(profile.RequiresFraction);
            }
            tiers[profile.Tier] = tiers.GetValueOrDefault(profile.Tier) + 1;
        }

        Assert.Equal(566, solvable);
        Assert.Equal(149, impossible);
        Assert.True(tiers[HandDifficulty.Easy] > 100);
        Assert.True(tiers[HandDifficulty.Medium] > 100);
        Assert.True(tiers[HandDifficulty.Hard] > 40);
        Assert.True(tiers[HandDifficulty.ObviousImpossible] > 20);
        Assert.True(tiers[HandDifficulty.DeceptiveImpossible] > 50);
    }

    [Theory]
    [InlineData(2, 3, 4, 6, HandDifficulty.Easy, false)]
    [InlineData(1, 2, 3, 4, HandDifficulty.Easy, false)]
    [InlineData(6, 6, 6, 6, HandDifficulty.Easy, false)]
    // Duplicate-card mental-math hands must not be misclassified as Hard.
    [InlineData(3, 3, 3, 3, HandDifficulty.Medium, false)]
    [InlineData(4, 4, 4, 4, HandDifficulty.Medium, false)]
    [InlineData(5, 5, 5, 5, HandDifficulty.Medium, false)]
    [InlineData(1, 1, 1, 8, HandDifficulty.Medium, false)]
    // True fraction hands remain Hard even with duplicate cards.
    [InlineData(1, 3, 4, 6, HandDifficulty.Hard, true)]
    [InlineData(3, 3, 8, 8, HandDifficulty.Hard, true)]
    [InlineData(1, 5, 5, 5, HandDifficulty.Hard, true)]
    [InlineData(3, 3, 7, 7, HandDifficulty.Hard, true)]
    // Four-of-a-kind and three-1s impossible hands are ObviousImpossible.
    [InlineData(1, 1, 1, 1, HandDifficulty.ObviousImpossible, false)]
    [InlineData(1, 1, 2, 3, HandDifficulty.ObviousImpossible, false)]
    [InlineData(7, 7, 7, 7, HandDifficulty.ObviousImpossible, false)]
    [InlineData(8, 8, 8, 8, HandDifficulty.ObviousImpossible, false)]
    [InlineData(1, 1, 1, 9, HandDifficulty.ObviousImpossible, false)]
    [InlineData(1, 1, 7, 7, HandDifficulty.DeceptiveImpossible, false)]
    [InlineData(1, 6, 7, 8, HandDifficulty.DeceptiveImpossible, false)]
    public void Known_benchmark_hands_land_in_expected_difficulty_tiers(
        int a, int b, int c, int d, HandDifficulty expectedTier, bool expectedFraction)
    {
        var profile = TwentyFourDifficulty.Classify([a, b, c, d]);

        Assert.Equal(expectedTier, profile.Tier);
        Assert.Equal(expectedFraction, profile.RequiresFraction);
    }

    [Fact]
    public void Classify_rejects_null_wrong_length_or_out_of_range_cards()
    {
        Assert.Throws<ArgumentNullException>(() => TwentyFourDifficulty.Classify(null!));
        Assert.Throws<ArgumentException>(() => TwentyFourDifficulty.Classify([1, 2, 3]));
        Assert.Throws<ArgumentOutOfRangeException>(() => TwentyFourDifficulty.Classify([0, 2, 3, 4]));
        Assert.Throws<ArgumentOutOfRangeException>(() => TwentyFourDifficulty.Classify([1, 2, 3, 11]));
    }

    [Fact]
    public void Honeypot_hand_is_solvable_low_overlap_and_distinct_from_the_real_hand()
    {
        var rng = new Random(123);
        int[][] realHands = [[6, 6, 6, 6], [1, 2, 3, 4], [1, 1, 1, 1], [3, 3, 8, 8], [10, 10, 4, 4]];

        foreach (var real in realHands)
        {
            for (var i = 0; i < 15; i++)
            {
                var decoy = TwentyFourDifficulty.PickHoneypotHand(real, rng);
                Assert.Equal(4, decoy.Length);
                Assert.True(TwentyFourGame.HasSolution(decoy));
                Assert.False(decoy.Order().SequenceEqual(real.Order()));
                Assert.True(TwentyFourDifficulty.MultisetOverlap(decoy, real) <= 1);
                var sol = TwentyFourGame.FindSolution(decoy)!;
                Assert.True(TwentyFourGame.Check(sol, decoy).IsCorrect);
                Assert.False(TwentyFourGame.Check(sol, real).IsCorrect);
            }
        }
    }

    // ---- pure anticheat evaluation rules -----------------------------------------------------

    [Theory]
    [InlineData("", "(8 - 2) * (3 + 1)", null, 5000, true)]
    [InlineData("   ", "6+6+6+6", null, 5000, true)]
    // 1-char prefix bypass is caught because added non-space chars >= 7.
    [InlineData("(", "(8 - 2) * (3 + 1)", null, 5000, true)]
    // Incremental 1-char typing is never a paste jump.
    [InlineData("(8 - 2) * (3 + 1", "(8 - 2) * (3 + 1)", null, 5000, false)]
    // Post-solve 1-RTT carryover right after a deal is ignored.
    [InlineData("", "6 + 6 + 6 + 6 ", "6 + 6 + 6 + 6", 120, false)]
    // Same expression pasted long after deal still counts as a paste jump.
    [InlineData("", "6 + 6 + 6 + 6", "6 + 6 + 6 + 6", 3000, true)]
    [InlineData("", "6 + 6", null, 5000, false)]
    [InlineData("", "hello world", null, 5000, false)]
    public void Paste_jump_catches_pastes_and_prefix_bypass_while_ignoring_typing_and_carryover(
        string previous, string current, string? justSubmitted, int msSinceDeal, bool expected)
    {
        Assert.Equal(expected, BlitzAnticheat.IsPasteJump(previous, current, 7, justSubmitted, msSinceDeal));
    }

    [Fact]
    public void Clean_human_game_with_natural_difficulty_scaling_is_not_held()
    {
        var game = new BlitzGameRecord
        {
            Score = 10,
            HandsPlayed = 10,
            Hands =
            [
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 2600, byCards: true),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 3100, byCards: true),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 2900, byCards: false),
                Hand(HandDifficulty.Medium, BlitzMove.Solved, 7500, byCards: true),
                Hand(HandDifficulty.Medium, BlitzMove.Solved, 9200, byCards: false),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 18000, byCards: true, wrongAttempts: 1),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 22000, byCards: true),
                Hand(HandDifficulty.ObviousImpossible, BlitzMove.CalledRight, 1900),
                Hand(HandDifficulty.DeceptiveImpossible, BlitzMove.CalledRight, 14500),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 3300, byCards: true),
            ],
        };

        var eval = BlitzAnticheat.Evaluate(game, new AnticheatOptions());

        Assert.False(eval.Hold);
        Assert.False(eval.HoneypotTriggered);
        Assert.Empty(eval.Flags);
    }

    [Fact]
    public void Fast_overall_median_and_fast_hard_hand_median_trigger_holds()
    {
        var fastOverall = new BlitzGameRecord
        {
            Score = 8,
            HandsPlayed = 8,
            Hands = Enumerable.Range(0, 8).Select(_ => Hand(HandDifficulty.Medium, BlitzMove.Solved, 1900)).ToList(),
        };
        var fastHard = new BlitzGameRecord
        {
            Score = 4,
            HandsPlayed = 4,
            Hands =
            [
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 2800),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 3100),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 3200),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 8000),
            ],
        };

        var overallEval = BlitzAnticheat.Evaluate(fastOverall, new AnticheatOptions());
        var hardEval = BlitzAnticheat.Evaluate(fastHard, new AnticheatOptions());

        Assert.True(overallEval.Hold);
        Assert.Contains(overallEval.Flags, f => f.Contains("overall median"));
        Assert.True(hardEval.Hold);
        Assert.Contains(hardEval.Flags, f => f.Contains("hard-hand median"));
    }

    [Fact]
    public void Honeypot_hit_always_holds_even_on_a_short_game_or_for_a_cleared_player()
    {
        var game = new BlitzGameRecord
        {
            Score = 2,
            HandsPlayed = 2,
            HoneypotHits = 1,
            Hands = [Hand(HandDifficulty.Easy, BlitzMove.Solved, 9000)],
        };

        var eval = BlitzAnticheat.Evaluate(game, new AnticheatOptions(), playerCleared: true);

        Assert.True(eval.Hold);
        Assert.True(eval.HoneypotTriggered);
        Assert.Contains(eval.Flags, f => f.Contains("Honeypot"));
    }

    [Fact]
    public void Flat_timing_catches_fixed_delay_bot_but_not_slow_humans()
    {
        var bot = new BlitzGameRecord
        {
            Score = 6,
            HandsPlayed = 6,
            Hands =
            [
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 4100),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 4200),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 4000),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 4300),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 4100),
                Hand(HandDifficulty.DeceptiveImpossible, BlitzMove.CalledRight, 4200),
            ],
        };
        var slowHuman = new BlitzGameRecord
        {
            Score = 6,
            HandsPlayed = 6,
            Hands =
            [
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 14000),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 15000),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 13000),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 15000),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 14500),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 15500),
            ],
        };

        var botEval = BlitzAnticheat.Evaluate(bot, new AnticheatOptions());
        var humanEval = BlitzAnticheat.Evaluate(slowHuman, new AnticheatOptions());

        Assert.True(botEval.Hold);
        Assert.Contains(botEval.Flags, f => f.Contains("Flat timing"));
        Assert.False(humanEval.Hold);
    }

    [Fact]
    public void Fast_deceptive_impossibles_hold_while_fast_obvious_impossibles_do_not()
    {
        var deceptive = new BlitzGameRecord
        {
            Score = 4,
            HandsPlayed = 4,
            Hands =
            [
                Hand(HandDifficulty.DeceptiveImpossible, BlitzMove.CalledRight, 1800),
                Hand(HandDifficulty.DeceptiveImpossible, BlitzMove.CalledRight, 2100),
                Hand(HandDifficulty.DeceptiveImpossible, BlitzMove.CalledRight, 2300),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 8000),
            ],
        };
        var obvious = new BlitzGameRecord
        {
            Score = 4,
            HandsPlayed = 4,
            Hands =
            [
                Hand(HandDifficulty.ObviousImpossible, BlitzMove.CalledRight, 1200),
                Hand(HandDifficulty.ObviousImpossible, BlitzMove.CalledRight, 1400),
                Hand(HandDifficulty.ObviousImpossible, BlitzMove.CalledRight, 1300),
                Hand(HandDifficulty.Easy, BlitzMove.Solved, 8000),
            ],
        };

        Assert.True(BlitzAnticheat.Evaluate(deceptive, new AnticheatOptions()).Hold);
        Assert.False(BlitzAnticheat.Evaluate(obvious, new AnticheatOptions()).Hold);
    }

    [Fact]
    public void Cleared_player_bypasses_speed_holds_but_not_paste_jumps_or_tab_leave_solves()
    {
        var fastSpeed = new BlitzGameRecord
        {
            Score = 10,
            HandsPlayed = 10,
            Hands = Enumerable.Range(0, 10).Select(_ => Hand(HandDifficulty.Medium, BlitzMove.Solved, 1800)).ToList(),
        };
        var pasted = new BlitzGameRecord { Score = 4, HandsPlayed = 4, PasteJumps = 3 };
        var tabbed = new BlitzGameRecord
        {
            Score = 3,
            HandsPlayed = 3,
            Hands =
            [
                Hand(HandDifficulty.Medium, BlitzMove.Solved, 12000, tabLeft: true, returnedMs: 1800),
                Hand(HandDifficulty.Hard, BlitzMove.Solved, 14000, tabLeft: true, returnedMs: 2200),
            ],
        };

        // Speed-only hold is waived for a cleared human prodigy.
        Assert.True(BlitzAnticheat.Evaluate(fastSpeed, new AnticheatOptions(), playerCleared: false).Hold);
        Assert.False(BlitzAnticheat.Evaluate(fastSpeed, new AnticheatOptions(), playerCleared: true).Hold);

        // Hard signals (paste jumps, rapid post-tab-leave solves) STILL hold even for a cleared player.
        Assert.True(BlitzAnticheat.Evaluate(pasted, new AnticheatOptions(), playerCleared: true).Hold);
        Assert.True(BlitzAnticheat.Evaluate(tabbed, new AnticheatOptions(), playerCleared: true).Hold);

        // Master off switch holds nothing.
        Assert.False(BlitzAnticheat.Evaluate(pasted, new AnticheatOptions { Enabled = false }).Hold);
    }

    [Fact]
    public void Options_validator_rejects_negative_thresholds_and_invalid_ratio()
    {
        var check = new AnticheatOptionsCheck();

        Assert.True(check.Validate(null, new AnticheatOptions()).Succeeded);
        Assert.True(check.Validate(null, new AnticheatOptions { FastMedianSolveMs = -1 }).Failed);
        Assert.True(check.Validate(null, new AnticheatOptions { FlatnessMaxRatio = double.NaN }).Failed);
        Assert.True(check.Validate(null, new AnticheatOptions { FlatnessMaxRatio = 0 }).Failed);
    }

    // ---- shadow holding, persistence, decisions, quotas, PRD 10 Mac isolation ----------------

    [Fact]
    public void Shadow_held_score_shows_only_to_its_player_survives_restart_and_promotes_on_approval()
    {
        var board = NewBoard();
        var heldGame = new BlitzGameRecord
        {
            Score = 35,
            HandsPlayed = 35,
            PlayedAtUtc = _now,
            Outcome = BlitzOutcome.TimeUp,
            HoneypotHits = 1,
        };

        var eval = board.RecordBlitzGame(Alice, heldGame);
        Assert.True(eval.Hold);

        // Public board and Bob don't see Alice's held score; Alice does.
        Assert.Empty(board.Blitz.ThisWeek);
        Assert.Empty(board.Blitz.AllTime);
        Assert.Empty(board.BlitzThisWeekFor(Bob.Id));
        Assert.Equal([(Alice, 35)], board.BlitzThisWeekFor(Alice.Id).Select(e => (e.Player, e.Run)));
        Assert.Equal([(Alice, 35)], board.BlitzAllTimeFor(Alice.Id).Select(e => (e.Player, e.Run)));

        // Survives restart, mid-week rollover, animal rename, and Known/LoadLastNumber memory.
        var renamed = Alice with { Animal = "Otter" };
        board.Rename(renamed);
        _now = _now.AddDays(2);   // Wednesday Dec 23 (same Mon-Sun week)
        var restarted = NewBoard();
        Assert.Empty(restarted.Blitz.ThisWeek);
        Assert.Equal([(renamed, 35)], restarted.BlitzThisWeekFor(Alice.Id).Select(e => (e.Player, e.Run)));
        Assert.Equal("Otter", restarted.Known(Alice).Animal);

        // Next week (Monday Dec 28 at 12:00am PST): shadow-held clears from ThisWeek, stays in AllTime.
        _now = new DateTime(2026, 12, 28, 8, 0, 0, DateTimeKind.Utc);
        Assert.Empty(restarted.BlitzThisWeekFor(Alice.Id));
        Assert.Equal([(renamed, 35)], restarted.BlitzAllTimeFor(Alice.Id).Select(e => (e.Player, e.Run)));

        // Author approves in twentyfour-blitz-decisions.json; next restart promotes it onto AllTime
        // with its original timestamp, and NOT onto the new week's board.
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        decisions.SetDecision(heldGame.Id, BlitzDecision.Approved);

        var afterApproval = NewBoard();
        Assert.Empty(afterApproval.Blitz.ThisWeek);
        Assert.Equal([(renamed, 35)], afterApproval.Blitz.AllTime.Select(e => (e.Player, e.Run)));
        Assert.Equal(heldGame.PlayedAtUtc, afterApproval.Blitz.AllTime[0].ReachedAtUtc);
    }

    [Fact]
    public void Development_board_with_applyDecisions_false_does_not_mutate_pulled_games_file_on_restart()
    {
        // PRD 10: on the author's Mac, approving in /admin and restarting locally must NOT mark
        // pulled twentyfour-blitz-games.json as Promoted before publish-decisions.sh runs.
        var live = NewBoard();
        var held = new BlitzGameRecord { Score = 30, HandsPlayed = 30, PlayedAtUtc = _now, HoneypotHits = 1 };
        live.RecordBlitzGame(Alice, held);

        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        decisions.SetDecision(held.Id, BlitzDecision.Approved);

        var macBoard = new TwentyFourBoard(_env, NullLogger<TwentyFourBoard>.Instance, () => _now, applyDecisions: false);
        Assert.Empty(macBoard.Blitz.AllTime);

        var reviewStore = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var saved = Assert.Single(reviewStore.GetAll());
        Assert.True(saved.Held);
        Assert.False(saved.Promoted);
    }

    [Fact]
    public void Rejecting_a_clean_high_score_removes_it_restores_bumped_players_and_keeps_shadow_view()
    {
        var board = NewBoard();
        // Fill 10 legitimate slots (scores 16..25) plus Alice's legit 18, then Alice posts a sneaky 50
        // that bumps the 10th-place player (score 16) off the top 10.
        var players = Enumerable.Range(0, 9).Select(i => new TwentyFourPlayer(Guid.NewGuid(), 10 + i)).ToArray();
        for (var i = 0; i < players.Length; i++)
        {
            _now = _now.AddMinutes(1);
            board.RecordBlitzGame(players[i], new BlitzGameRecord { Score = 16 + i, HandsPlayed = 16 + i, PlayedAtUtc = _now });
        }
        _now = _now.AddMinutes(1);
        var aliceLegit = new BlitzGameRecord { Score = 18, HandsPlayed = 18, PlayedAtUtc = _now };
        board.RecordBlitzGame(Alice, aliceLegit);

        _now = _now.AddMinutes(1);
        var extraPlayer = new TwentyFourPlayer(Guid.NewGuid(), 99);
        board.RecordBlitzGame(extraPlayer, new BlitzGameRecord { Score = 15, HandsPlayed = 15, PlayedAtUtc = _now });
        // Now 10 players hold 16..24 + Alice 18; extraPlayer (15) is 11th.

        _now = _now.AddMinutes(1);
        var bobCheater = new BlitzGameRecord { Score = 50, HandsPlayed = 50, PlayedAtUtc = _now };
        board.RecordBlitzGame(Bob, bobCheater);
        Assert.Equal(Bob, board.Blitz.ThisWeek[0].Player);
        Assert.DoesNotContain(board.Blitz.ThisWeek, e => e.Player == players[0]);   // 16 was bumped off by Bob's 50

        // Author rejects Bob's sneaky 50 in /admin.
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        decisions.SetDecision(bobCheater.Id, BlitzDecision.Rejected);

        var reloaded = NewBoard();
        // Public board drops Bob's 50 AND restores players[0] (16) back into the top 10!
        Assert.DoesNotContain(reloaded.Blitz.ThisWeek, e => e.Player == Bob);
        Assert.Contains(reloaded.Blitz.ThisWeek, e => e.Player == players[0] && e.Run == 16);
        Assert.Equal(10, reloaded.Blitz.ThisWeek.Count);
        // Bob still sees his 50 on his own shadow view.
        Assert.Equal(Bob, reloaded.BlitzThisWeekFor(Bob.Id)[0].Player);
        Assert.Equal(50, reloaded.BlitzThisWeekFor(Bob.Id)[0].Run);
    }

    [Fact]
    public void Review_store_caps_per_player_held_floods_preserves_clean_reserve_and_recovers_corrupt_json()
    {
        var opts = Options.Create(new AnticheatOptions { MaxRecordedGames = 10 });
        var store = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance, opts, () => _now);

        // One bot floods 12 tiny held games: capped at MaxUnreviewedHeldPerPlayer (5).
        for (var i = 1; i <= 12; i++)
        {
            store.Add(new BlitzGameRecord { Player = Alice, Score = i, Held = true, PlayedAtUtc = _now.AddSeconds(i) });
        }
        Assert.Equal(BlitzReviewStore.MaxUnreviewedHeldPerPlayer, store.GetAll().Count(g => g.Player == Alice));
        // Kept the highest-scoring held games (8..12).
        Assert.Equal([12, 11, 10, 9, 8], store.GetAll().Select(g => g.Score).OrderDescending());

        // Add rejected games past capacity, then a clean calibration game: clean reserve prevents starvation.
        for (var i = 0; i < 8; i++)
        {
            store.Add(new BlitzGameRecord
            {
                Player = new TwentyFourPlayer(Guid.NewGuid(), 100 + i),
                Score = 20,
                Held = true,
                Rejected = true,
                PlayedAtUtc = _now.AddMinutes(i),
            });
        }
        var cleanGame = new BlitzGameRecord { Player = Bob, Score = 22, Held = false, PlayedAtUtc = _now.AddHours(1) };
        store.Add(cleanGame);
        Assert.Contains(store.GetAll(), g => g.Id == cleanGame.Id);

        // Corrupt JSON recovery sets the unreadable file aside and starts clean.
        _env.WriteDataFile(BlitzReviewStore.FileName, "{ broken json");
        var recovered = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance, opts, () => _now);
        Assert.Empty(recovered.GetAll());
        Assert.Single(Directory.GetFiles(Path.Combine(_env.ContentRootPath, "App_Data"), "twentyfour-blitz-games.unreadable-*.json"));

        // Corrupt decisions JSON recovers cleanly without throwing.
        _env.WriteDataFile(BlitzDecisionStore.FileName, "{ broken json");
        var badDecisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        Assert.Empty(badDecisions.AllDecisions());
    }

    [Fact]
    public void Normal_board_is_weekly_only_and_resets_Monday_at_midnight_Pacific()
    {
        // _now starts Monday Dec 21, 2026 noon Pacific.
        var board = NewBoard();
        board.Record(Alice, 12);

        Assert.Equal([(Alice, 12)], board.ThisWeek.Select(e => (e.Player, e.Run)));
        Assert.Empty(board.AllTime);

        // Still present mid-week and Sunday night at 11:59pm PST.
        _now = new DateTime(2026, 12, 28, 7, 59, 0, DateTimeKind.Utc);
        Assert.Equal([(Alice, 12)], board.ThisWeek.Select(e => (e.Player, e.Run)));

        // Resets Monday Dec 28 at 12:00am PST.
        _now = new DateTime(2026, 12, 28, 8, 0, 0, DateTimeKind.Utc);
        Assert.Empty(board.ThisWeek);
        Assert.Empty(board.AllTime);
    }

    [Fact]
    public void Same_week_different_day_approval_promotes_to_ThisWeek_and_AllTime_and_HeldEntriesFor_normalizes_date()
    {
        // Monday Dec 21, 2026 noon PST: Alice gets a held score of 35.
        var monday = _now;
        var board = NewBoard();
        var held = new BlitzGameRecord { Score = 35, HandsPlayed = 35, PlayedAtUtc = monday, HoneypotHits = 1 };
        board.RecordBlitzGame(Alice, held);

        // HeldEntriesFor normalizes a non-Monday date (Wednesday Dec 23) to Monday Dec 21.
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var (bestThisWeek, bestAllTime) = reviews.HeldEntriesFor(Alice.Id, new DateOnly(2026, 12, 23));
        Assert.NotNull(bestThisWeek);
        Assert.Equal(35, bestThisWeek!.Run);
        Assert.Equal(35, bestAllTime!.Run);

        // Approve on Wednesday Dec 23 (same Mon-Sun week, different day) -> lands on BOTH ThisWeek and AllTime.
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        decisions.SetDecision(held.Id, BlitzDecision.Approved);
        _now = monday.AddDays(2);
        var afterApproval = NewBoard();

        Assert.Equal([(Alice, 35)], afterApproval.Blitz.ThisWeek.Select(e => (e.Player, e.Run)));
        Assert.Equal([(Alice, 35)], afterApproval.Blitz.AllTime.Select(e => (e.Player, e.Run)));
        Assert.Equal(monday, afterApproval.Blitz.ThisWeek[0].ReachedAtUtc);
    }

    [Fact]
    public void Cross_day_and_cross_week_demotion_replay_restores_bumped_players_to_the_right_boards()
    {
        // Monday Dec 21: 10 legitimate players fill scores 16..25.
        var board = NewBoard();
        var mondayPlayers = Enumerable.Range(0, 10)
            .Select(i => new TwentyFourPlayer(Guid.NewGuid(), 10 + i))
            .ToArray();
        var mondayGames = new BlitzGameRecord[10];
        for (var i = 0; i < 10; i++)
        {
            _now = _now.AddMinutes(1);
            mondayGames[i] = new BlitzGameRecord { Score = 16 + i, HandsPlayed = 16 + i, PlayedAtUtc = _now };
            board.RecordBlitzGame(mondayPlayers[i], mondayGames[i]);
        }

        // Wednesday Dec 23 (same week, different day): Bob posts a sneaky clean 50, bumping mondayPlayers[0] (16).
        _now = new DateTime(2026, 12, 23, 20, 0, 0, DateTimeKind.Utc);
        var bobCheater = new BlitzGameRecord { Score = 50, HandsPlayed = 50, PlayedAtUtc = _now };
        board.RecordBlitzGame(Bob, bobCheater);
        Assert.DoesNotContain(board.Blitz.ThisWeek, e => e.Player == mondayPlayers[0]);

        // Thursday Dec 24 (same week): reject Bob -> restores Monday's 16-point player onto BOTH ThisWeek and AllTime.
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        decisions.SetDecision(bobCheater.Id, BlitzDecision.Rejected);
        _now = new DateTime(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc);
        var thursdayBoard = NewBoard();
        Assert.DoesNotContain(thursdayBoard.Blitz.ThisWeek, e => e.Player == Bob);
        Assert.Contains(thursdayBoard.Blitz.ThisWeek, e => e.Player == mondayPlayers[0] && e.Run == 16);
        Assert.Contains(thursdayBoard.Blitz.AllTime, e => e.Player == mondayPlayers[0] && e.Run == 16);

        // Next week (Monday Dec 28): Charlie plays a clean 20 on Week 2's board.
        _now = new DateTime(2026, 12, 28, 20, 0, 0, DateTimeKind.Utc);
        var charlie = new TwentyFourPlayer(Guid.NewGuid(), 99);
        thursdayBoard.RecordBlitzGame(charlie, new BlitzGameRecord { Score = 20, HandsPlayed = 20, PlayedAtUtc = _now });
        Assert.Equal([(charlie, 20)], thursdayBoard.Blitz.ThisWeek.Select(e => (e.Player, e.Run)));

        // Reject Week 1's 25-point score during Week 2 -> drops 25 from AllTime without leaking Week 1 onto Week 2's ThisWeek!
        decisions.SetDecision(mondayGames[9].Id, BlitzDecision.Rejected);
        var weekTwoBoard = NewBoard();
        Assert.DoesNotContain(weekTwoBoard.Blitz.AllTime, e => e.Player == mondayPlayers[9]);
        Assert.Equal([(charlie, 20)], weekTwoBoard.Blitz.ThisWeek.Select(e => (e.Player, e.Run)));
    }

    // ---- live Blitz page: honeypot, metrics exclusion, tab-leave, pending join ---------------

    [Fact]
    public async Task Honeypot_hit_on_Blitz_page_requires_valid_24_solution_and_excludes_all_subsequent_OAD45_metrics()
    {
        var clock = new ManualClock();
        var metricsStore = _env.NewMetricsStore();
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var board = new TwentyFourBoard(_env, NullLogger<TwentyFourBoard>.Instance, () => clock.GetUtcNow().UtcDateTime, reviews, decisions);
        RegisterPageServices(clock, metricsStore, board, new FakePlayerStorage(Alice));

        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        Assert.Empty(page.FindAll(".tf-hand-values"));   // no decoy before Go

        page.Find("button.tf-go").Click();
        await page.InvokeAsync(() => clock.Tick(TimeSpan.FromSeconds(3)));
        page.WaitForAssertion(() => Assert.Equal(4, page.FindAll("button.tf-card").Count));

        // Decoy is hidden from screen readers and keyboard focus, with a solvable hand distinct from real cards.
        var decoyEl = page.Find(".tf-hand-values");
        Assert.Equal("true", decoyEl.GetAttribute("aria-hidden"));
        Assert.True(decoyEl.HasAttribute("inert"));
        var decoyNumbers = decoyEl.GetAttribute("data-hand")!.Split(' ').Select(int.Parse).ToArray();
        var decoySolution = TwentyFourGame.FindSolution(decoyNumbers)!;

        // A wrong-value typo using the decoy's digits (does NOT equal 24) must NOT trigger honeypot.
        var wrongDecoyExpr = $"{decoyNumbers[0]} + {decoyNumbers[1]} + {decoyNumbers[2]} - {decoyNumbers[3]}";
        if (TwentyFourGame.Check(wrongDecoyExpr, decoyNumbers).IsCorrect)
        {
            wrongDecoyExpr = $"{decoyNumbers[0]} - {decoyNumbers[1]} - {decoyNumbers[2]} - {decoyNumbers[3]}";
        }
        page.Find("input.tf-input").Input(wrongDecoyExpr);
        page.Find("button.oad-btn-green").Click();

        // Now submit the real 24 solution to the decoy hand -> triggers honeypot silently.
        page.Find("input.tf-input").Input(decoySolution);
        page.Find("button.oad-btn-green").Click();

        // Deterministically deal 6 6 6 6 and solve it cleanly after 2s.
        DealHand(page, 6, 6, 6, 6);
        clock.Skip(TimeSpan.FromSeconds(2));
        TypeIncrementallyAndSubmit(page, "6 + 6 + 6 + 6");
        page.Find("button.tf-end").Click();

        // Shadow-held: off public Blitz board, visible to Alice, recorded with exactly 1 honeypot hit.
        Assert.Empty(board.Blitz.ThisWeek);
        Assert.Single(board.BlitzThisWeekFor(Alice.Id));
        var saved = Assert.Single(reviews.GetAll());
        Assert.True(saved.Held);
        Assert.Equal(1, saved.HoneypotHits);

        // Excluded from OAD-45 fastest solves, Blitz game counts, AND post-honeypot solve timings.
        var allDays = metricsStore.Read().Days.Values;
        Assert.Equal(0, allDays.Sum(d => d.TwentyFour.Blitz.FastestSolves.Count));
        Assert.Equal(0, allDays.Sum(d => d.TwentyFour.BlitzGames));
        Assert.Equal(0, allDays.Sum(d => d.TwentyFour.HandsSolved));
    }

    [Fact]
    public async Task Non_honeypot_held_bot_run_is_also_excluded_from_OAD45_fastest_solves_and_Blitz_games()
    {
        var clock = new ManualClock();
        var metricsStore = _env.NewMetricsStore();
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var board = new TwentyFourBoard(_env, NullLogger<TwentyFourBoard>.Instance, () => clock.GetUtcNow().UtcDateTime, reviews, decisions);
        RegisterPageServices(clock, metricsStore, board, new FakePlayerStorage(Alice));

        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        page.Find("button.tf-go").Click();
        await page.InvokeAsync(() => clock.Tick(TimeSpan.FromSeconds(3)));

        // Paste-solve 3 hands (triggers paste-jump hold without touching honeypot).
        for (var i = 0; i < 3; i++)
        {
            DealHand(page, 6, 6, 6, 6);
            clock.Skip(TimeSpan.FromSeconds(2));
            page.Find("input.tf-input").Input("6 + 6 + 6 + 6");
            page.Find("button.oad-btn-green").Click();
        }
        page.Find("button.tf-end").Click();

        var saved = Assert.Single(reviews.GetAll());
        Assert.True(saved.Held);
        Assert.Equal(0, saved.HoneypotHits);
        Assert.Equal(3, saved.PasteJumps);

        var allDays = metricsStore.Read().Days.Values;
        Assert.Equal(0, allDays.Sum(d => d.TwentyFour.Blitz.FastestSolves.Count));
        Assert.Equal(0, allDays.Sum(d => d.TwentyFour.BlitzGames));
    }

    [Fact]
    public async Task Leaving_tab_in_Blitz_spends_pass_on_return_until_zero_then_flags_fast_post_return_solves()
    {
        var clock = new ManualClock();
        var metricsStore = _env.NewMetricsStore();
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var board = new TwentyFourBoard(_env, NullLogger<TwentyFourBoard>.Instance, () => clock.GetUtcNow().UtcDateTime, reviews, decisions);
        RegisterPageServices(clock, metricsStore, board, new FakePlayerStorage(Alice));

        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));

        // Before Go and during countdown, OnTabHidden/OnTabVisible are no-ops.
        await page.Instance.OnTabHidden();
        await page.Instance.OnTabVisible();
        page.Find("button.tf-go").Click();
        await page.Instance.OnTabHidden();
        await page.Instance.OnTabVisible();

        await page.InvokeAsync(() => clock.Tick(TimeSpan.FromSeconds(3)));
        page.WaitForAssertion(() => Assert.Equal("3", page.Find(".tf-passes-left").TextContent.Trim()));

        // Leave tab and return 3 times: pass is spent on return (OnTabVisible), not on hide.
        for (var expectedLeft = 2; expectedLeft >= 0; expectedLeft--)
        {
            clock.Skip(TimeSpan.FromSeconds(2));
            await page.Instance.OnTabHidden();
            Assert.Equal((expectedLeft + 1).ToString(), page.Find(".tf-passes-left").TextContent.Trim());
            await page.Instance.OnTabVisible();
            Assert.Equal(expectedLeft.ToString(), page.Find(".tf-passes-left").TextContent.Trim());
            Assert.Contains("Left the tab", page.Find(".tf-message").TextContent);
        }

        // At 0 passes left: leaving and returning keeps the same hand and doesn't deduct points.
        DealHand(page, 6, 6, 6, 6);
        var cardsBefore = CurrentCards(page);
        await page.Instance.OnTabHidden();
        await page.Instance.OnTabVisible();
        Assert.Equal("0", page.Find(".tf-passes-left").TextContent.Trim());
        Assert.Equal("0", page.Find(".tf-score").TextContent.Trim());
        Assert.Equal(cardsBefore, CurrentCards(page));

        // Solve 2 deterministic hands quickly right after returning from tab-leave -> triggers hold.
        clock.Skip(TimeSpan.FromSeconds(1));
        TypeIncrementallyAndSubmit(page, "6 + 6 + 6 + 6");

        DealHand(page, 6, 6, 6, 6);
        await page.Instance.OnTabHidden();
        clock.Skip(TimeSpan.FromSeconds(5));
        await page.Instance.OnTabVisible();
        clock.Skip(TimeSpan.FromSeconds(1));
        TypeIncrementallyAndSubmit(page, "6 + 6 + 6 + 6");

        page.Find("button.tf-end").Click();
        var saved = Assert.Single(reviews.GetAll());
        Assert.True(saved.Held);
        Assert.Equal(3, saved.TabSwapPasses);
        Assert.Equal(5, saved.TabLeaves);
        Assert.Contains(saved.Flags, f => f.Contains("leaving the tab"));
    }

    [Fact]
    public async Task Closing_tab_mid_game_does_not_fabricate_a_pass_on_abandoned_Blitz_game()
    {
        var clock = new ManualClock();
        var metricsStore = _env.NewMetricsStore();
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var board = new TwentyFourBoard(_env, NullLogger<TwentyFourBoard>.Instance, () => clock.GetUtcNow().UtcDateTime, reviews, decisions);
        RegisterPageServices(clock, metricsStore, board, new FakePlayerStorage(Alice));

        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        page.Find("button.tf-go").Click();
        await page.InvokeAsync(() => clock.Tick(TimeSpan.FromSeconds(3)));

        // Browser fires visibilitychange(hidden) immediately before unloading/disposing the circuit.
        await page.Instance.OnTabHidden();
        await page.Instance.DisposeAsync();

        var allDays = metricsStore.Read().Days.Values;
        Assert.Equal(0, allDays.Sum(d => d.TwentyFour.HandsPassed));
        Assert.Equal(0, allDays.Sum(d => d.TwentyFour.HardHands.Count));
        Assert.Equal(1, allDays.Sum(d => d.TwentyFour.BlitzAbandoned));
    }

    [Fact]
    public async Task Brand_new_player_who_finishes_Blitz_before_browser_answers_still_gets_score_evaluated()
    {
        var clock = new ManualClock();
        var metricsStore = _env.NewMetricsStore();
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var board = new TwentyFourBoard(_env, NullLogger<TwentyFourBoard>.Instance, () => clock.GetUtcNow().UtcDateTime, reviews, decisions);
        var playerStorage = new InMemoryPlayerStorage { Hold = new TaskCompletionSource() };
        RegisterPageServices(clock, metricsStore, board, playerStorage);

        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        page.Find("button.tf-go").Click();
        await page.InvokeAsync(() => clock.Tick(TimeSpan.FromSeconds(3)));
        DealHand(page, 6, 6, 6, 6);
        clock.Skip(TimeSpan.FromSeconds(2));
        TypeIncrementallyAndSubmit(page, "6 + 6 + 6 + 6");
        page.Find("button.tf-end").Click();

        // Browser finally finishes initial read (no existing player) -> JoinAsync + FlushPendingBlitzRecord.
        await page.InvokeAsync(() => playerStorage.Hold.SetResult());

        Assert.NotNull(playerStorage.Player);
        Assert.Equal([(playerStorage.Player!, 1)], board.Blitz.ThisWeek.Select(e => (e.Player, e.Run)));
    }

    // ---- local /admin review UI --------------------------------------------------------------

    [Fact]
    public void Admin_BlitzReviewPanel_displays_held_games_saves_decisions_and_is_accessible()
    {
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var held = new BlitzGameRecord
        {
            Player = Alice,
            Score = 28,
            HandsPlayed = 28,
            PlayedAtUtc = _now,
            Outcome = BlitzOutcome.TimeUp,
            Held = true,
            HoneypotHits = 1,
            Flags = ["Honeypot hand played (1 hit)"],
            Hands = [Hand(HandDifficulty.Hard, BlitzMove.Solved, 1900, answer: "6 / (1 - 3 / 4)")],
        };
        reviews.Add(held);

        Services.AddSingleton(reviews);
        Services.AddSingleton(decisions);

        var panel = Render<BlitzReviewPanel>();
        Assert.Equal("status", panel.Find(".br-note").GetAttribute("role"));
        Assert.Equal("1 held", panel.Find(".br-pending-count").TextContent.Trim());
        Assert.Contains(Alice.Name, panel.Find(".br-player").TextContent);
        Assert.Contains("Honeypot hand played", panel.Find(".br-flags").TextContent);
        Assert.Contains(Alice.Name, panel.Find("button.br-approve").GetAttribute("aria-label"));

        panel.Find("button.br-approve").Click();
        Assert.Equal(BlitzDecision.Approved, decisions.GetDecision(held.Id));
        Assert.Contains("publish-decisions.sh", panel.Find(".br-note").TextContent);
        Assert.Empty(panel.FindAll(".br-pending-count"));

        panel.Find("button.br-reject").Click();
        Assert.Equal(BlitzDecision.Rejected, decisions.GetDecision(held.Id));
        Assert.Contains("Rejected (publish to apply)", panel.Find(".br-game-held .br-status").TextContent);

        panel.Find("button.br-trust").Click();
        Assert.True(decisions.IsPlayerCleared(Alice.Id));

        panel.Find("button.br-clear").Click();
        Assert.Null(decisions.GetDecision(held.Id));
    }

    [Fact]
    public void Admin_BlitzReviewPanel_can_reject_trust_and_clear_a_clean_high_scoring_replay()
    {
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var clean = new BlitzGameRecord
        {
            Player = Alice,
            Score = 48,
            HandsPlayed = 48,
            PlayedAtUtc = _now,
            Outcome = BlitzOutcome.TimeUp,
            Held = false,
            Flags = ["Fast overall median solve (1.8s across 10 solves)"],
            Hands = [Hand(HandDifficulty.Hard, BlitzMove.Solved, 4200, answer: "(((6 / (1 - (3 / 4)))))")],
        };
        reviews.Add(clean);

        Services.AddSingleton(reviews);
        Services.AddSingleton(decisions);

        var panel = Render<BlitzReviewPanel>();
        Assert.Contains("Clean", panel.Find(".br-game-clean .br-status").TextContent);
        Assert.Contains("Fast overall median", panel.Find(".br-game-clean .br-flags").TextContent);

        panel.Find("button.br-reject-clean").Click();
        Assert.Equal(BlitzDecision.Rejected, decisions.GetDecision(clean.Id));
        Assert.Contains("Rejected (publish to remove)", panel.Find(".br-game-clean .br-status").TextContent);
        Assert.Contains("remove it from the public board", panel.Find(".br-note").TextContent);
        Assert.True(panel.Find("button.br-reject-clean").HasAttribute("disabled"));

        panel.Find("button.br-trust-clean").Click();
        Assert.True(decisions.IsPlayerCleared(Alice.Id));
        panel.Find("button.br-trust-clean").Click();
        Assert.False(decisions.IsPlayerCleared(Alice.Id));

        panel.Find("button.br-clear-clean").Click();
        Assert.Null(decisions.GetDecision(clean.Id));
        Assert.Contains("Clean", panel.Find(".br-game-clean .br-status").TextContent);
    }

    // ---- post-review regression tests --------------------------------------------------------

    [Fact]
    public async Task Js_register_and_unregister_pass_matching_primitive_owner_token_for_Normal_and_Blitz()
    {
        var clock = new ManualClock();
        var metricsStore = _env.NewMetricsStore();
        var board = NewBoard();
        RegisterPageServices(clock, metricsStore, board, new FakePlayerStorage(Alice));

        var normal = Render<TwentyFour>(p => p.Add(c => c.Blitz, false));
        var normalReg = Assert.Single(JSInterop.Invocations["oadTwentyFour.register"]);
        var normalOwner = Assert.IsType<string>(normalReg.Arguments[1]);
        Assert.False(string.IsNullOrWhiteSpace(normalOwner));

        await normal.Instance.DisposeAsync();
        var normalUnreg = Assert.Single(JSInterop.Invocations["oadTwentyFour.unregister"]);
        Assert.Equal(normalOwner, normalUnreg.Arguments[0]);

        var blitz = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        var blitzReg = Assert.Single(JSInterop.Invocations["oadTwentyFour.registerBlitz"]);
        var blitzOwner = Assert.IsType<string>(blitzReg.Arguments[1]);
        Assert.False(string.IsNullOrWhiteSpace(blitzOwner));
        Assert.NotEqual(normalOwner, blitzOwner);

        await blitz.Instance.DisposeAsync();
        Assert.Equal(blitzOwner, JSInterop.Invocations["oadTwentyFour.unregister"].Last().Arguments[0]);
    }

    [Fact]
    public async Task Restart_excludes_paste_jump_bot_solves_from_OAD45_fastest_solves()
    {
        var clock = new ManualClock();
        var metricsStore = _env.NewMetricsStore();
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var board = new TwentyFourBoard(_env, NullLogger<TwentyFourBoard>.Instance, () => clock.GetUtcNow().UtcDateTime, reviews, decisions);
        RegisterPageServices(clock, metricsStore, board, new FakePlayerStorage(Alice));

        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        page.Find("button.tf-go").Click();
        await page.InvokeAsync(() => clock.Tick(TimeSpan.FromSeconds(3)));

        for (var i = 0; i < 3; i++)
        {
            DealHand(page, 6, 6, 6, 6);
            clock.Skip(TimeSpan.FromMilliseconds(200));
            page.Find("input.tf-input").Input("6 + 6 + 6 + 6");
            page.Find("button.oad-btn-green").Click();
        }
        page.Find("button.tf-restart").Click();

        var allDays = metricsStore.Read().Days.Values;
        Assert.Equal(0, allDays.Sum(d => d.TwentyFour.Blitz.FastestSolves.Count));
    }

    [Fact]
    public void Score_zero_flagged_run_is_not_recorded_as_clean_and_cannot_evict_calibration_replays()
    {
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var board = new TwentyFourBoard(_env, NullLogger<TwentyFourBoard>.Instance, () => _now, reviews, decisions);

        var eval = board.RecordBlitzGame(Alice, new BlitzGameRecord
        {
            Score = 0,
            HandsPlayed = 1,
            PlayedAtUtc = _now,
            HoneypotHits = 1,
        });

        Assert.False(eval.Hold);
        Assert.NotEmpty(eval.Flags);
        Assert.Empty(reviews.GetAll());
    }

    [Fact]
    public void ApplyDecisions_does_not_persist_promoted_state_when_board_update_throws()
    {
        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        var held = new BlitzGameRecord { Player = Alice, Score = 28, HandsPlayed = 28, PlayedAtUtc = _now, Held = true };
        reviews.Add(held);
        decisions.SetDecision(held.Id, BlitzDecision.Approved);

        Assert.Throws<IOException>(() =>
            reviews.ApplyDecisions(decisions, promoteToBoard: _ => throw new IOException("simulated disk error")));

        // On disk and in memory, the game must remain Held and unpromoted so the next restart retries it.
        var reloaded = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var saved = Assert.Single(reloaded.GetAll());
        Assert.True(saved.Held);
        Assert.False(saved.Promoted);

        // Succeeding retry promotes cleanly.
        var promoted = new List<BoardEntry>();
        Assert.Equal(1, reloaded.ApplyDecisions(decisions, promoteToBoard: e => promoted.Add(e)));
        Assert.Single(promoted);
        var afterRetry = Assert.Single(new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance).GetAll());
        Assert.False(afterRetry.Held);
        Assert.True(afterRetry.Promoted);
    }

    [Fact]
    public void Di_constructor_skips_ApplyDecisions_in_Development_and_applies_in_Production()
    {
        var clock = new ManualClock();
        clock.Skip(TimeSpan.FromHours(1));
        var now = clock.GetUtcNow().UtcDateTime;

        var reviews = new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance);
        var held = new BlitzGameRecord { Player = Alice, Score = 31, HandsPlayed = 31, PlayedAtUtc = now, Held = true };
        reviews.Add(held);

        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        decisions.SetDecision(held.Id, BlitzDecision.Approved);

        // Development (Mac): DI constructor skips ApplyDecisions so pulled games file stays untouched.
        _env.EnvironmentName = "Development";
        var devBoard = new TwentyFourBoard(
            _env,
            NullLogger<TwentyFourBoard>.Instance,
            new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance),
            decisions,
            Options.Create(new AnticheatOptions()),
            clock);
        Assert.Empty(devBoard.Blitz.AllTime);
        Assert.True(Assert.Single(new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance).GetAll()).Held);

        // Production (Fly): DI constructor applies approved decisions onto the public Blitz board.
        _env.EnvironmentName = "Production";
        var prodBoard = new TwentyFourBoard(
            _env,
            NullLogger<TwentyFourBoard>.Instance,
            new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance),
            decisions,
            Options.Create(new AnticheatOptions()),
            clock);
        Assert.Equal([(Alice, 31)], prodBoard.Blitz.AllTime.Select(e => (e.Player, e.Run)));
        Assert.True(Assert.Single(new BlitzReviewStore(_env, NullLogger<BlitzReviewStore>.Instance).GetAll()).Promoted);
    }

    [Fact]
    public void Legacy_normal_board_with_AllTime_rows_loads_cleanly_hides_AllTime_and_preserves_player_numbers_and_animal()
    {
        var legacyPlayer = new TwentyFourPlayer(Guid.Parse("42424242-4242-4242-8242-424242424242"), 42, "Otter");
        _env.WriteDataFile(TwentyFourBoard.FileName, $$"""
            {
              "Day": "2026-12-20",
              "Today": [],
              "AllTime": [
                {
                  "Player": { "Id": "{{legacyPlayer.Id}}", "Number": 42, "Animal": "Otter" },
                  "Run": 19,
                  "ReachedAtUtc": "2026-12-10T18:00:00Z"
                }
              ]
            }
            """);

        var board = NewBoard();
        Assert.Empty(board.AllTime);
        Assert.Equal("Otter", board.Known(new TwentyFourPlayer(legacyPlayer.Id, 42)).Animal);
        Assert.Equal(43, board.NewPlayer()!.Number);

        board.Record(Alice, 7);
        Assert.Equal([(Alice, 7)], board.ThisWeek.Select(e => (e.Player, e.Run)));
        Assert.Empty(board.AllTime);
    }

    [Fact]
    public void WithShadow_and_approved_promotion_preserve_earlier_timestamp_on_tied_scores_and_avoid_duplicates()
    {
        var board = NewBoard();
        var t10 = _now;
        var t11 = _now.AddHours(1);
        var t12 = _now.AddHours(2);

        // Alice posts a held 20 at 10:00, Bob posts a clean 20 at 11:00, Alice posts a clean 20 at 12:00.
        var aliceHeld = new BlitzGameRecord { Score = 20, HandsPlayed = 20, PlayedAtUtc = t10, HoneypotHits = 1 };
        board.RecordBlitzGame(Alice, aliceHeld);
        board.RecordBlitzGame(Bob, new BlitzGameRecord { Score = 20, HandsPlayed = 20, PlayedAtUtc = t11 });
        board.RecordBlitzGame(Alice, new BlitzGameRecord { Score = 20, HandsPlayed = 20, PlayedAtUtc = t12 });

        // Alice sees her earlier 10:00 held 20 ranked #1 ahead of Bob (no duplicate Alice row).
        var aliceView = board.BlitzThisWeekFor(Alice.Id);
        Assert.Equal([Alice, Bob], aliceView.Select(e => e.Player));
        Assert.Equal(t10, aliceView[0].ReachedAtUtc);

        // Bob sees public order: Bob (11:00) ahead of Alice (12:00).
        Assert.Equal([Bob, Alice], board.BlitzThisWeekFor(Bob.Id).Select(e => e.Player));

        // After approval, public board ALSO puts Alice (10:00) #1 ahead of Bob (11:00).
        var decisions = new BlitzDecisionStore(_env, NullLogger<BlitzDecisionStore>.Instance);
        decisions.SetDecision(aliceHeld.Id, BlitzDecision.Approved);
        var afterApproval = NewBoard();
        Assert.Equal([Alice, Bob], afterApproval.Blitz.ThisWeek.Select(e => e.Player));
        Assert.Equal(t10, afterApproval.Blitz.ThisWeek[0].ReachedAtUtc);

        // Higher public score beats lower held score without duplicating the player.
        afterApproval.RecordBlitzGame(Bob, new BlitzGameRecord { Score = 25, HandsPlayed = 25, PlayedAtUtc = t12.AddMinutes(5) });
        afterApproval.RecordBlitzGame(Bob, new BlitzGameRecord { Score = 18, HandsPlayed = 18, PlayedAtUtc = t12.AddMinutes(10), HoneypotHits = 1 });
        var bobView = afterApproval.BlitzThisWeekFor(Bob.Id);
        Assert.Single(bobView, e => e.Player == Bob);
        Assert.Equal(25, bobView.First(e => e.Player == Bob).Run);
    }

    [Fact]
    public void Paste_jump_ignores_backspace_carryover_within_grace_and_Median_rejects_empty()
    {
        Assert.False(BlitzAnticheat.IsPasteJump(
            previous: "",
            current: "(8-2)*(3+1",
            minNonSpaceChars: 7,
            justSubmittedAnswer: "(8-2)*(3+1)",
            msSinceDeal: 100));

        Assert.Throws<ArgumentException>(() => BlitzAnticheat.Median([]));
    }

    // ---- helpers -----------------------------------------------------------------------------

    private TwentyFourBoard NewBoard(AnticheatOptions? options = null) =>
        new(_env, NullLogger<TwentyFourBoard>.Instance, () => _now, anticheat: options);

    private void RegisterPageServices(ManualClock clock, MetricsStore metricsStore, TwentyFourBoard board, ITwentyFourPlayerStorage playerStorage)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddBunitPersistentComponentState();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(metricsStore);
        Services.AddSingleton<IBrowserNoteStorage>(new InMemoryNoteStorage());
        Services.AddScoped<MetricsCounter>();
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddSingleton(board);
        Services.AddScoped<ITwentyFourPlayerStorage>(_ => playerStorage);
    }

    private static void DealHand(IRenderedComponent<TwentyFour> page, params int[] hand)
    {
        HandField.SetValue(page.Instance, hand);
        page.Render();
    }

    private static int[] CurrentCards(IRenderedComponent<TwentyFour> page) =>
        page.FindAll(".tf-hand-cards .tf-pip").Select(p => int.Parse(p.TextContent.Trim())).ToArray();

    private static void TypeIncrementallyAndSubmit(IRenderedComponent<TwentyFour> page, string expression)
    {
        var input = page.Find("input.tf-input");
        for (var i = 1; i <= expression.Length; i++)
        {
            input.Input(expression[..i]);
        }
        page.Find("button.oad-btn-green").Click();
    }

    private static BlitzHandRecord Hand(
        HandDifficulty tier,
        BlitzMove move,
        int durationMs,
        bool byCards = false,
        int wrongAttempts = 0,
        bool tabLeft = false,
        int? returnedMs = null,
        string? answer = null) => new()
    {
        Hand = [1, 2, 3, 4],
        Difficulty = tier,
        RouteCount = tier switch { HandDifficulty.Easy => 12, HandDifficulty.Medium => 5, HandDifficulty.Hard => 1, _ => 0 },
        Move = move,
        DurationMs = durationMs,
        ByCards = byCards,
        WrongAttempts = wrongAttempts,
        TabLeft = tabLeft,
        ReturnedToSolveMs = returnedMs,
        Answer = answer,
    };

    private sealed class FakePlayerStorage(TwentyFourPlayer? stored) : ITwentyFourPlayerStorage
    {
        private TwentyFourPlayer? _stored = stored;
        public ValueTask<TwentyFourPlayer?> ReadAsync() => ValueTask.FromResult(_stored);
        public ValueTask WriteAsync(TwentyFourPlayer player) { _stored = player; return ValueTask.CompletedTask; }
    }

    private sealed class InMemoryNoteStorage : IBrowserNoteStorage
    {
        private BrowserNote? _note;
        public ValueTask<BrowserNote?> ReadAsync() => ValueTask.FromResult(_note);
        public ValueTask WriteAsync(BrowserNote note) { _note = note; return ValueTask.CompletedTask; }
    }
}
