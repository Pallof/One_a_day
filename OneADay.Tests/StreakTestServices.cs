using Microsoft.Extensions.DependencyInjection;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>A browser's streak held in memory, standing in for the browser's own storage.</summary>
public sealed class InMemoryStreakStorage : IStreakStorage
{
    public Streak? Streak { get; set; }

    /// <summary>How many times it was saved.</summary>
    public int Writes { get; private set; }

    /// <summary>When set, every read and write throws this: a page whose browser went away.</summary>
    public Exception? FailWith { get; set; }

    /// <summary>When set, reads work but saving throws this: storage that's full or blocked.</summary>
    public Exception? FailWritesWith { get; set; }

    /// <summary>
    /// When set, a read waits for it, as a read waits on a real browser. Meanwhile the page redraws,
    /// which a read that's done at once never lets it do.
    /// </summary>
    public TaskCompletionSource? HoldReads { get; set; }

    /// <summary>When set, a save waits for it before it's kept.</summary>
    public TaskCompletionSource? HoldWrites { get; set; }

    public async ValueTask<Streak?> ReadAsync()
    {
        if (HoldReads is { } hold)
        {
            await hold.Task;
        }
        return FailWith is null ? Streak : throw FailWith;
    }

    public async ValueTask WriteAsync(Streak streak)
    {
        if ((FailWith ?? FailWritesWith) is { } failure)
        {
            throw failure;
        }
        if (HoldWrites is { } hold)
        {
            await hold.Task;
        }
        Streak = streak;
        Writes++;
    }
}

public static class StreakTestServices
{
    /// <summary>What the challenge page needs to keep a streak, over in-memory storage.</summary>
    public static InMemoryStreakStorage AddStreaks(this IServiceCollection services, InMemoryStreakStorage? storage = null)
    {
        storage ??= new InMemoryStreakStorage();
        services.AddLogging();
        services.AddSingleton<IStreakStorage>(storage);
        services.AddScoped<StreakKeeper>();
        return storage;
    }
}
