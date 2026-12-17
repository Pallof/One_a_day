using System.Text.Json;

namespace OneADay.Services;

/// <summary>Read-only snapshot of one teaser's answer statistics.</summary>
public record StatsSnapshot(int TotalSubmissions, int SuccessfulSubmissions);

/// <summary>
/// File-backed statistics per teaser: how many answers were submitted, and how many were
/// correct. Stored in App_Data/stats.json alongside the teasers.
/// </summary>
/// <remarks>
/// <para><b>Counts only — never who answered.</b> An earlier version also kept the anonymous id
/// of every visitor who tried each teaser, to show how many different people had taken it on
/// ("466 minds have taken on this challenge"). Those ids were never pruned, and every answer
/// rewrote the whole file, so recording one answer got slower for as long as the site ran —
/// roughly 9 MB of ids a year at 500 visitors a day. Replaced on 2026-09-22 by two numbers per
/// teaser (author's decision): the file now grows only when a teaser is written, never with
/// visitors.</para>
///
/// <para>The cost is that a count of <i>people</i> is no longer possible. Someone who answers
/// five times is counted five times — and re-solving is allowed on purpose, so a re-solve is
/// another successful attempt.</para>
///
/// <para><b>Saved in batches.</b> Recording an answer touches memory only; <see cref="StatsFlusher"/>
/// writes <c>stats.json</c> about once a minute and on shutdown, matching <see cref="MetricsStore"/>,
/// so a burst of submissions never contends on a full-file rewrite per click.</para>
///
/// <para>Files written by the old version still load: their <c>Attempters</c> lists are ignored
/// on read and gone after the next write.</para>
/// </remarks>
public class StatsStore : IDisposable
{
    private class TeaserStats
    {
        public int TotalSubmissions { get; set; }
        public int SuccessfulSubmissions { get; set; }
    }

    private readonly string _filePath;
    private readonly object _lock = new();
    private readonly Dictionary<Guid, TeaserStats> _stats;
    private bool _dirty;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public StatsStore(IWebHostEnvironment env)
    {
        var dataDir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);
        _filePath = Path.Combine(dataDir, "stats.json");
        _stats = File.Exists(_filePath)
            ? JsonSerializer.Deserialize<Dictionary<Guid, TeaserStats>>(File.ReadAllText(_filePath), JsonOptions) ?? []
            : [];
    }

    public void RecordSubmission(Guid teaserId, bool success)
    {
        lock (_lock)
        {
            if (!_stats.TryGetValue(teaserId, out var stats))
            {
                stats = new TeaserStats();
                _stats[teaserId] = stats;
            }
            stats.TotalSubmissions++;
            if (success)
            {
                stats.SuccessfulSubmissions++;
            }
            _dirty = true;
        }
    }

    public StatsSnapshot Get(Guid teaserId)
    {
        lock (_lock)
        {
            return _stats.TryGetValue(teaserId, out var stats)
                ? new StatsSnapshot(stats.TotalSubmissions, stats.SuccessfulSubmissions)
                : new StatsSnapshot(0, 0);
        }
    }

    /// <summary>Drop stats for a deleted teaser so the file doesn't collect orphans.</summary>
    public void Remove(Guid teaserId)
    {
        lock (_lock)
        {
            if (_stats.Remove(teaserId))
            {
                _dirty = true;
                FlushLocked();
            }
        }
    }

    /// <summary>Saves if any counts changed since the last save.</summary>
    public void Flush()
    {
        lock (_lock)
        {
            FlushLocked();
        }
    }

    public void Dispose() => Flush();

    private void FlushLocked()
    {
        if (!_dirty)
        {
            return;
        }
        AtomicFile.WriteAllText(_filePath, JsonSerializer.Serialize(_stats, JsonOptions));
        _dirty = false;
    }
}

/// <summary>
/// Saves per-teaser answer statistics about once a minute and on shutdown, mirroring
/// <see cref="MetricsFlusher"/>.
/// </summary>
public sealed class StatsFlusher(StatsStore stats, ILogger<StatsFlusher> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            SaveNow();
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        SaveNow();
    }

    /// <summary>Saves any pending counts. Public so tests needn't wait a minute.</summary>
    public void SaveNow()
    {
        try
        {
            stats.Flush();
        }
        catch (Exception ex)
        {
            // A failed save keeps the counts in memory for the next try.
            log.LogError(ex, "Saving stats failed; will retry.");
        }
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken token)
    {
        try
        {
            return await timer.WaitForNextTickAsync(token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
