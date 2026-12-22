using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Serialization;

namespace OneADay.Models;

/// <summary>
/// Structural difficulty tier of a four-card Twenty Four hand (OAD-33). Used to compare a Blitz
/// player's speed on easy hands against hard and deceptive impossible hands.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<HandDifficulty>))]
public enum HandDifficulty
{
    Easy,
    Medium,
    Hard,
    ObviousImpossible,
    DeceptiveImpossible,
}

/// <summary>Structural profile of a canonical four-card Twenty Four hand.</summary>
public sealed record HandProfile(HandDifficulty Tier, int RouteCount, bool RequiresFraction, bool Solvable);

/// <summary>
/// Classifies any 1..10 four-card Twenty Four hand by its distinct solution count, whether every
/// solution needs a fractional intermediate, and (when unsolvable) whether it is obviously or
/// deceptively impossible. Results are cached per canonical sorted hand (at most 715 distinct hands).
/// </summary>
public static class TwentyFourDifficulty
{
    private static readonly Fraction Target = new(TwentyFourGame.Target);
    private static readonly ConcurrentDictionary<string, HandProfile> Cache = new();

    /// <summary>Classifies a valid four-card hand (cards 1..10), caching the result by its sorted cards.</summary>
    public static HandProfile Classify(IReadOnlyList<int> hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        if (hand.Count != TwentyFourGame.HandSize)
        {
            throw new ArgumentException($"A Twenty Four hand must have exactly {TwentyFourGame.HandSize} cards.", nameof(hand));
        }
        for (var i = 0; i < hand.Count; i++)
        {
            if (hand[i] is < TwentyFourGame.LowestCard or > TwentyFourGame.HighestCard)
            {
                throw new ArgumentOutOfRangeException(nameof(hand),
                    $"Cards must be between {TwentyFourGame.LowestCard} and {TwentyFourGame.HighestCard}.");
            }
        }

        var sorted = hand.Order().ToArray();
        var key = string.Join(' ', sorted.Select(n => n.ToString(CultureInfo.InvariantCulture)));
        return Cache.GetOrAdd(key, _ => Compute(sorted));
    }

    /// <summary>
    /// Picks a solvable four-card decoy hand for the Blitz honeypot (OAD-33). Prefers a decoy
    /// sharing at most 1 card with <paramref name="realHand"/> (so a 1-digit typo on the real hand
    /// cannot accidentally match the decoy) and always guarantees a different sorted multiset.
    /// </summary>
    public static int[] PickHoneypotHand(IReadOnlyList<int> realHand, Random random)
    {
        var realSorted = realHand.Order().ToArray();
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var candidate = TwentyFourGame.Deal(random);
            var maxOverlap = attempt < 100 ? 1 : 2;
            if (MultisetOverlap(candidate, realSorted) <= maxOverlap
                && !candidate.Order().SequenceEqual(realSorted)
                && TwentyFourGame.HasSolution(candidate))
            {
                return candidate;
            }
        }
        // Fallback guaranteed solvable and low-overlap with any real hand.
        int[][] fallbacks = [[1, 2, 3, 4], [6, 6, 6, 6], [5, 7, 8, 9], [1, 4, 5, 10]];
        return fallbacks
            .Where(f => !f.SequenceEqual(realSorted))
            .OrderBy(f => MultisetOverlap(f, realSorted))
            .First();
    }

    /// <summary>Whether <paramref name="expression"/> uses the exact four numbers of <paramref name="decoyHand"/>.</summary>
    public static bool MatchesHandNumbers(string? expression, IReadOnlyList<int> decoyHand)
    {
        if (string.IsNullOrWhiteSpace(expression) || decoyHand.Count != TwentyFourGame.HandSize)
        {
            return false;
        }
        var used = Arithmetic.Operands(expression);
        if (used.Count != TwentyFourGame.HandSize)
        {
            return false;
        }
        var decoy = decoyHand.Select(n => (decimal)n).OrderBy(n => n).ToList();
        return used.SequenceEqual(decoy);
    }

    /// <summary>Number of cards shared between two hands, counting duplicates.</summary>
    public static int MultisetOverlap(IReadOnlyList<int> first, IReadOnlyList<int> second)
    {
        var counts = new Dictionary<int, int>();
        foreach (var n in first)
        {
            counts[n] = counts.GetValueOrDefault(n) + 1;
        }
        var shared = 0;
        foreach (var n in second)
        {
            if (counts.TryGetValue(n, out var left) && left > 0)
            {
                shared++;
                counts[n] = left - 1;
            }
        }
        return shared;
    }

    private static HandProfile Compute(int[] sorted)
    {
        var routes = new HashSet<string>(StringComparer.Ordinal);
        var hasIntegerRoute = false;
        var canReachTargetOrMore = false;

        var start = new (Fraction Value, string Key, bool AllInteger)[sorted.Length];
        for (var i = 0; i < sorted.Length; i++)
        {
            start[i] = (new Fraction(sorted[i]), sorted[i].ToString(CultureInfo.InvariantCulture), true);
        }

        Search(start, routes, ref hasIntegerRoute, ref canReachTargetOrMore);

        var distinctCards = sorted.Distinct().Count();
        var sum = sorted[0] + sorted[1] + sorted[2] + sorted[3];
        var product = sorted[0] * sorted[1] * sorted[2] * sorted[3];
        var directSumOrProduct = sum == TwentyFourGame.Target || product == TwentyFourGame.Target;

        var solvable = routes.Count > 0;
        var requiresFraction = solvable && !hasIntegerRoute;

        HandDifficulty tier;
        if (solvable)
        {
            // Identical cards collapse symmetric expressions into 1-2 canonical keys, making trivial
            // mental-math hands like 3 3 3 3, 4 4 4 4, 5 5 5 5, or 1 1 1 8 look low-route. Only count
            // a non-fraction hand as Hard when it has at least 3 distinct card values and no direct
            // sum/product to 24.
            if (requiresFraction || (routes.Count <= 2 && distinctCards >= 3 && !directSumOrProduct))
            {
                tier = HandDifficulty.Hard;
            }
            else if (routes.Count >= 10 || directSumOrProduct)
            {
                tier = HandDifficulty.Easy;
            }
            else
            {
                tier = HandDifficulty.Medium;
            }
        }
        else
        {
            // Four-of-a-kind impossible hands (7 7 7 7, 8 8 8 8, 9 9 9 9, 10 10 10 10) and three-1s
            // hands (1 1 1 9, 1 1 1 10) are quickly spotted by humans, as are hands that cannot even
            // reach 24.
            var obviouslyImpossible = !canReachTargetOrMore
                || distinctCards == 1
                || (sorted[0] == 1 && sorted[1] == 1 && sorted[2] == 1);
            tier = obviouslyImpossible ? HandDifficulty.ObviousImpossible : HandDifficulty.DeceptiveImpossible;
        }

        return new HandProfile(tier, routes.Count, requiresFraction, solvable);
    }

    private static void Search(
        (Fraction Value, string Key, bool AllInteger)[] items,
        HashSet<string> routes,
        ref bool hasIntegerRoute,
        ref bool canReachTargetOrMore)
    {
        if (items.Length == 1)
        {
            var only = items[0];
            if (only.Value.Numerator >= Target.Numerator * only.Value.Denominator)
            {
                canReachTargetOrMore = true;
            }
            if (only.Value == Target)
            {
                routes.Add(only.Key);
                if (only.AllInteger)
                {
                    hasIntegerRoute = true;
                }
            }
            return;
        }

        var next = new (Fraction Value, string Key, bool AllInteger)[items.Length - 1];
        for (var i = 0; i < items.Length; i++)
        {
            for (var j = i + 1; j < items.Length; j++)
            {
                var idx = 0;
                for (var k = 0; k < items.Length; k++)
                {
                    if (k != i && k != j)
                    {
                        next[idx++] = items[k];
                    }
                }

                var a = items[i];
                var b = items[j];
                var bothInt = a.AllInteger && b.AllInteger;

                // Commutative ops: order children alphabetically so a+b and b+a collapse to one route.
                var (leftKey, rightKey) = string.CompareOrdinal(a.Key, b.Key) <= 0
                    ? (a.Key, b.Key)
                    : (b.Key, a.Key);

                // Addition
                next[idx] = (a.Value + b.Value, $"({leftKey}+{rightKey})", bothInt);
                Search(next, routes, ref hasIntegerRoute, ref canReachTargetOrMore);

                // Multiplication
                next[idx] = (a.Value * b.Value, $"({leftKey}*{rightKey})", bothInt);
                Search(next, routes, ref hasIntegerRoute, ref canReachTargetOrMore);

                // Subtraction (both orders; skip duplicate when equal)
                next[idx] = (a.Value - b.Value, $"({a.Key}-{b.Key})", bothInt);
                Search(next, routes, ref hasIntegerRoute, ref canReachTargetOrMore);
                if (a.Key != b.Key)
                {
                    next[idx] = (b.Value - a.Value, $"({b.Key}-{a.Key})", bothInt);
                    Search(next, routes, ref hasIntegerRoute, ref canReachTargetOrMore);
                }

                // Division (both orders when divisor != 0; track whether result stayed whole)
                if (!b.Value.IsZero)
                {
                    var q = a.Value / b.Value;
                    next[idx] = (q, $"({a.Key}/{b.Key})", bothInt && q.IsWhole);
                    Search(next, routes, ref hasIntegerRoute, ref canReachTargetOrMore);
                }
                if (!a.Value.IsZero && a.Key != b.Key)
                {
                    var q = b.Value / a.Value;
                    next[idx] = (q, $"({b.Key}/{a.Key})", bothInt && q.IsWhole);
                    Search(next, routes, ref hasIntegerRoute, ref canReachTargetOrMore);
                }
            }
        }
    }
}
