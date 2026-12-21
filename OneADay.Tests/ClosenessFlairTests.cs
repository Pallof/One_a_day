using OneADay.Models;
using static OneADay.Models.ClosenessBand;

namespace OneADay.Tests;

/// <summary>
/// Rotating playful copy for the closeness flair (PRD 02; OAD47): every band and direction draws
/// from its own pool, reaches every line in that pool, and never repeats the previous line twice
/// in a row on the same page.
/// </summary>
public class ClosenessFlairTests
{
    [Fact]
    public void Every_pool_has_distinct_non_empty_lines()
    {
        IReadOnlyList<string>[] pools =
        [
            ClosenessFlair.ColdLines,
            ClosenessFlair.StillColdLines,
            ClosenessFlair.WarmLines,
            ClosenessFlair.StillWarmLines,
            ClosenessFlair.CloseLines,
            ClosenessFlair.StillCloseLines,
            ClosenessFlair.WarmerLines,
            ClosenessFlair.ColderLines,
        ];

        foreach (var pool in pools)
        {
            Assert.NotEmpty(pool);
            Assert.All(pool, line => Assert.False(string.IsNullOrWhiteSpace(line)));
            Assert.Equal(pool.Count, pool.Distinct(StringComparer.Ordinal).Count());
        }

        // No accidental overlap between distinct pools.
        var all = pools.SelectMany(p => p).ToList();
        Assert.Equal(all.Count, all.Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData(Cold, false)]
    [InlineData(Cold, true)]
    [InlineData(Warm, false)]
    [InlineData(Warm, true)]
    [InlineData(Close, false)]
    [InlineData(Close, true)]
    public void BandLine_reaches_every_line_in_its_pool(ClosenessBand band, bool again)
    {
        var expected = ClosenessFlair.LinesFor(band, again);
        var random = new Random(42);
        var seen = new HashSet<string>();

        for (var i = 0; i < 200; i++)
        {
            var line = ClosenessFlair.BandLine(band, again, random);
            Assert.Contains(line, expected);
            seen.Add(line);
        }

        Assert.Equal(expected.ToHashSet(), seen);
    }

    [Theory]
    [InlineData(Cold, false)]
    [InlineData(Cold, true)]
    [InlineData(Warm, false)]
    [InlineData(Warm, true)]
    [InlineData(Close, false)]
    [InlineData(Close, true)]
    public void BandLine_never_repeats_the_avoided_line_when_a_pool_has_alternatives(ClosenessBand band, bool again)
    {
        var pool = ClosenessFlair.LinesFor(band, again);
        var random = new Random(7);

        if (pool.Count == 1)
        {
            Assert.Equal(pool[0], ClosenessFlair.BandLine(band, again, random, avoid: pool[0]));
            return;
        }

        foreach (var avoided in pool)
        {
            var seen = new HashSet<string>();
            for (var i = 0; i < 100; i++)
            {
                var line = ClosenessFlair.BandLine(band, again, random, avoid: avoided);
                Assert.NotEqual(avoided, line);
                Assert.Contains(line, pool);
                seen.Add(line);
            }

            Assert.Equal(pool.Where(l => l != avoided).ToHashSet(), seen);
        }
    }

    [Fact]
    public void BandLine_reaches_every_line_when_avoid_is_from_another_pool()
    {
        var random = new Random(19);
        var seen = new HashSet<string>();

        for (var i = 0; i < 200; i++)
        {
            seen.Add(ClosenessFlair.BandLine(Warm, again: false, random, avoid: ClosenessFlair.ColdLines[0]));
        }

        Assert.Equal(ClosenessFlair.WarmLines.ToHashSet(), seen);
    }

    [Theory]
    [InlineData(null, Cold)]
    [InlineData(null, Warm)]
    [InlineData(null, Close)]
    [InlineData(Cold, Cold)]
    [InlineData(Warm, Warm)]
    [InlineData(Close, Close)]
    public void DirectionLine_is_null_for_a_first_reading_or_the_same_band(ClosenessBand? previous, ClosenessBand current)
    {
        Assert.Null(ClosenessFlair.DirectionLine(previous, current, new Random(1)));
    }

    [Theory]
    [InlineData(Cold, Warm, true)]
    [InlineData(Cold, Close, true)]
    [InlineData(Warm, Close, true)]
    [InlineData(Close, Warm, false)]
    [InlineData(Close, Cold, false)]
    [InlineData(Warm, Cold, false)]
    public void DirectionLine_picks_warmer_or_colder_only_when_the_band_moves_and_respects_avoid(
        ClosenessBand previous, ClosenessBand current, bool warmer)
    {
        var pool = ClosenessFlair.DirectionLines(warmer);
        var random = new Random(99);

        foreach (var avoided in pool)
        {
            var seen = new HashSet<string>();
            for (var i = 0; i < 100; i++)
            {
                var line = ClosenessFlair.DirectionLine(previous, current, random, avoid: avoided);
                Assert.NotNull(line);
                Assert.NotEqual(avoided, line);
                Assert.Contains(line, pool);
                seen.Add(line);
            }

            Assert.Equal(pool.Where(l => l != avoided).ToHashSet(), seen);
        }
    }

    [Fact]
    public void Close_lines_never_mention_cold_or_warm()
    {
        foreach (var line in ClosenessFlair.CloseLines.Concat(ClosenessFlair.StillCloseLines))
        {
            Assert.DoesNotContain("cold", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("warm", line, StringComparison.OrdinalIgnoreCase);
        }
    }
}
