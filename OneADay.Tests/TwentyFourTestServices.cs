using Microsoft.AspNetCore.Components.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>A player held in memory, standing in for the browser's own storage.</summary>
public sealed class InMemoryPlayerStorage : ITwentyFourPlayerStorage
{
    public TwentyFourPlayer? Player { get; set; }

    /// <summary>When set, every read and write throws this: a browser that stores nothing.</summary>
    public Exception? FailWith { get; set; }

    /// <summary>When set, reads work but saving throws this: storage that's full or read-only.</summary>
    public Exception? FailWritesWith { get; set; }

    /// <summary>When set, a save is kept and then throws this: the browser kept it, but its reply was lost.</summary>
    public Exception? LoseWriteRepliesWith { get; set; }

    /// <summary>When set, a read waits for it: a browser slow to answer.</summary>
    public TaskCompletionSource? Hold { get; set; }

    /// <summary>When set, a save waits for it: a browser slow to keep a new player.</summary>
    public TaskCompletionSource? HoldWrites { get; set; }

    public async ValueTask<TwentyFourPlayer?> ReadAsync()
    {
        if (Hold is { } hold)
        {
            await hold.Task;
        }
        return FailWith is null ? Player : throw FailWith;
    }

    public async ValueTask WriteAsync(TwentyFourPlayer player)
    {
        if (HoldWrites is { } hold)
        {
            await hold.Task;
        }
        if ((FailWith ?? FailWritesWith) is { } failure)
        {
            throw failure;
        }
        Player = player;
        if (LoseWriteRepliesWith is { } lost)
        {
            throw lost;
        }
    }
}

public static class TwentyFourTestServices
{
    /// <summary>
    /// What the Twenty Four page needs besides metrics: its boards, a player, a clock, and the page
    /// state the site's first copy of a page hands the live one, registered as the site does it.
    /// Nothing's carried over unless a test asks (bUnit's AddBunitPersistentComponentState).
    /// </summary>
    public static TwentyFourBoard AddTwentyFour(this IServiceCollection services, TestEnvironment env,
        InMemoryPlayerStorage? player = null)
    {
        var board = new TwentyFourBoard(env, NullLogger<TwentyFourBoard>.Instance);
        services.AddSingleton(board);
        services.AddSingleton<ITwentyFourPlayerStorage>(player ?? new InMemoryPlayerStorage());
        services.TryAddSingleton(TimeProvider.System);   // Blitz tests put their own clock in first
        services.TryAddScoped<ComponentStatePersistenceManager>();
        services.TryAddScoped(provider => provider.GetRequiredService<ComponentStatePersistenceManager>().State);
        return board;
    }
}
