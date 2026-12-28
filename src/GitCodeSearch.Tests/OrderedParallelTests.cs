using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public class OrderedParallelTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Sources which give their number when they are let go, and tell which of them run.
    /// </summary>
    private sealed class Sources(int count)
    {
        private readonly TaskCompletionSource[] _gates = [.. Enumerable.Range(0, count).Select(_ => NewSource())];
        private readonly TaskCompletionSource[] _started = [.. Enumerable.Range(0, count).Select(_ => NewSource())];
        private int _ended;

        private static TaskCompletionSource NewSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IEnumerable<IAsyncEnumerable<int>> All => Enumerable.Range(0, count).Select(i => RunAsync(i));

        public int Ended => Volatile.Read(ref _ended);

        public bool HasStarted(int index) => _started[index].Task.IsCompleted;

        public Task StartOf(int index) => _started[index].Task.WaitAsync(_timeout);

        public void Finish(int index) => _gates[index].TrySetResult();

        public void Fail(int index) => _gates[index].TrySetException(new InvalidOperationException($"source {index} failed"));

        private async IAsyncEnumerable<int> RunAsync(int index, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            _started[index].TrySetResult();
            try
            {
                yield return index;
                await _gates[index].Task.WaitAsync(cancellationToken);
                yield return index;
            }
            finally
            {
                Interlocked.Increment(ref _ended);
            }
        }
    }

    private static async Task CollectAsync(IAsyncEnumerable<int> items, List<int> result)
    {
        await foreach (int item in items)
            result.Add(item);
    }

    [Fact]
    public async Task ItemsKeepTheOrderOfTheSourcesWhicheverEndsFirst()
    {
        var sources = new Sources(3);
        List<int> items = [];
        var reading = CollectAsync(sources.All.ConcatAsync(3), items);

        foreach (int i in (int[])[2, 1, 0])
        {
            await sources.StartOf(i);
            sources.Finish(i);
        }
        await reading.WaitAsync(_timeout);

        Assert.Equal([0, 0, 1, 1, 2, 2], items);
    }

    [Fact]
    public async Task NextSourceStartsWhenAnyOfTheRunningOnesEnds()
    {
        var sources = new Sources(4);
        List<int> items = [];
        var reading = CollectAsync(sources.All.ConcatAsync(2), items);

        await sources.StartOf(0);
        await sources.StartOf(1);
        await Task.Delay(50);
        Assert.False(sources.HasStarted(2));

        // the first one still runs: a slow repository does not hold up the search of the others
        sources.Finish(1);
        await sources.StartOf(2);
        await Task.Delay(50);
        Assert.False(sources.HasStarted(3));

        for (int i = 0; i < 4; i++)
            sources.Finish(i);
        await reading.WaitAsync(_timeout);

        Assert.Equal([0, 0, 1, 1, 2, 2, 3, 3], items);
    }

    [Fact]
    public async Task ItemsOfTheFirstSourceComeWhileItIsRead()
    {
        var sources = new Sources(2);
        await using var items = sources.All.ConcatAsync(2).GetAsyncEnumerator();

        Assert.True(await items.MoveNextAsync().AsTask().WaitAsync(_timeout));
        Assert.Equal(0, items.Current);
        Assert.Equal(0, sources.Ended);
    }

    [Fact]
    public async Task ErrorComesAfterTheItemsBeforeItAndStopsTheOthers()
    {
        var sources = new Sources(4);
        List<int> items = [];
        var reading = CollectAsync(sources.All.ConcatAsync(3), items);
        await sources.StartOf(2);

        sources.Fail(1);
        sources.Finish(0);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => reading.WaitAsync(_timeout));

        Assert.Equal("source 1 failed", exception.Message);
        Assert.Equal([0, 0, 1], items);
        Assert.Equal(Enumerable.Range(0, 4).Count(sources.HasStarted), sources.Ended);
    }

    [Fact]
    public async Task CancellationStopsTheRunningSourcesAndStartsNoOther()
    {
        var sources = new Sources(4);
        using var cts = new CancellationTokenSource();
        var reading = CollectAsync(sources.All.ConcatAsync(2, cts.Token), []);
        await sources.StartOf(0);
        await sources.StartOf(1);

        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading.WaitAsync(_timeout));

        Assert.Equal(2, sources.Ended);
        Assert.False(sources.HasStarted(2));
        Assert.False(sources.HasStarted(3));
    }

    [Fact]
    public async Task LaterSourceBlocksAtCapacityAndStopsWhenTheReaderLeaves()
    {
        int produced = 0;
        bool disposed = false;
        var full = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async IAsyncEnumerable<int> Many()
        {
            await Task.Yield();
            try
            {
                for (int i = 0; i < 10_000; i++)
                {
                    if (++produced == OrderedParallel.BufferCapacity + 1)
                        full.SetResult();
                    yield return i;
                }
            }
            finally
            {
                disposed = true;
            }
        }

        var sources = new Sources(1);
        var reader = sources.All.Append(Many()).ConcatAsync(2).GetAsyncEnumerator();
        Assert.True(await reader.MoveNextAsync().AsTask().WaitAsync(_timeout));
        await full.Task.WaitAsync(_timeout);
        await reader.DisposeAsync().AsTask().WaitAsync(_timeout);

        Assert.True(disposed);
        Assert.Equal(OrderedParallel.BufferCapacity + 1, produced);
    }

    [Fact]
    public async Task SlowFirstSourceBoundsTheNumberOfWaitingRepositories()
    {
        var sources = new Sources(100);
        for (int i = 1; i < 100; i++)
            sources.Finish(i);

        await using var reader = sources.All.ConcatAsync(2).GetAsyncEnumerator();
        Assert.True(await reader.MoveNextAsync().AsTask().WaitAsync(_timeout));
        await sources.StartOf(3);
        Assert.False(sources.HasStarted(4));

        sources.Finish(0);
        List<int> remaining = [];
        while (await reader.MoveNextAsync().AsTask().WaitAsync(_timeout))
            remaining.Add(reader.Current);
        Assert.Equal(Enumerable.Range(0, 200).Skip(1).Select(i => i / 2), remaining);
    }

    [Fact]
    public async Task LeavingEarlyStopsTheSources()
    {
        var sources = new Sources(2);
        var items = sources.All.ConcatAsync(2).GetAsyncEnumerator();
        await items.MoveNextAsync().AsTask().WaitAsync(_timeout);
        await sources.StartOf(1);

        await items.DisposeAsync().AsTask().WaitAsync(_timeout);

        Assert.Equal(2, sources.Ended);
    }
}
