using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace GitCodeSearch.Tests;

public class BatchingExtensionsTests
{
    private static readonly TimeSpan _timeSlice = TimeSpan.FromMilliseconds(10);

    private static async IAsyncEnumerable<int> Range(int count, TimeSpan delay = default, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        for (int i = 0; i < count; i++)
        {
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, cancellationToken);
            else
                await Task.Yield();

            cancellationToken.ThrowIfCancellationRequested();
            yield return i;
        }
    }

    [Fact]
    public async Task PassesAllItemsInOrder()
    {
        List<int> items = [];

        await Range(5000).ForEachInTimeSlicesAsync(items.Add, TimeSpan.Zero);

        Assert.Equal(Enumerable.Range(0, 5000), items);
    }

    [Fact]
    public async Task BothBufferStagesPreserveOneHundredThousandItemsInOrder()
    {
        const int PerRepository = 5_000;
        static async IAsyncEnumerable<int> Repository(int number)
        {
            await Task.Yield();
            for (int i = 0; i < PerRepository; i++)
                yield return number * PerRepository + i;
        }

        int next = 0;
        await Enumerable.Range(0, 20).Select(Repository).ConcatAsync(4)
            .ForEachInTimeSlicesAsync(value => Assert.Equal(next++, value), _timeSlice)
            .WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(100_000, next);
    }

    [Fact]
    public async Task EmptySourcePassesNoItem()
    {
        int items = 0;

        await Range(0).ForEachInTimeSlicesAsync(_ => items++, _timeSlice);

        Assert.Equal(0, items);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FullBufferReleasesProducerWhenConsumerStops(bool cancel)
    {
        using var cts = new CancellationTokenSource();
        using var full = new ManualResetEventSlim();
        int produced = 0;
        bool disposed = false;

        async IAsyncEnumerable<int> Many()
        {
            await Task.Yield();
            try
            {
                for (int i = 0; i < 10_000; i++)
                {
                    // One delivered item, one waiting writer and a full channel.
                    if (++produced == BatchingExtensions.BufferCapacity + 2)
                        full.Set();
                    yield return i;
                }
            }
            finally
            {
                disposed = true;
            }
        }

        void Stop(int item)
        {
            Assert.Equal(0, item);
            Assert.True(full.Wait(TimeSpan.FromSeconds(30)));
            if (cancel)
                cts.Cancel();
            else
                throw new InvalidOperationException("consumer failed");
        }

        var task = Many().ForEachInTimeSlicesAsync(Stop, _timeSlice, cts.Token).WaitAsync(TimeSpan.FromSeconds(30));
        if (cancel)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        else
            Assert.Equal("consumer failed", (await Assert.ThrowsAsync<InvalidOperationException>(() => task)).Message);

        Assert.True(disposed);
        Assert.Equal(BatchingExtensions.BufferCapacity + 2, produced);
    }

    [Fact]
    public async Task PropagatesSourceException()
    {
        static async IAsyncEnumerable<int> Failing()
        {
            yield return 1;
            await Task.Yield();
            throw new InvalidOperationException("source failed");
        }

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Failing().ForEachInTimeSlicesAsync(_ => { }, _timeSlice));

        Assert.Equal("source failed", exception.Message);
    }

    [Fact]
    public async Task CancellationStopsItemsAndThrows()
    {
        using var cts = new CancellationTokenSource();
        int items = 0;

        var task = Range(int.MaxValue, TimeSpan.FromMilliseconds(1)).ForEachInTimeSlicesAsync(_ =>
        {
            if (++items == 10)
                cts.Cancel();
        }, _timeSlice, cts.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);

        await Task.Delay(_timeSlice * 3);
        Assert.Equal(10, items);
    }

    /// <summary>
    /// Input is dispatched below the priority of the awaited continuations, so it runs only if the items yield explicitly.
    /// </summary>
    [Fact]
    public void SlowItemsLetInputRunOnDispatcher()
    {
        const int Count = 50;
        int itemsWhenInputRan = -1;
        DispatcherTest.Run(async () =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            int items = 0;
            await Range(Count).ForEachInTimeSlicesAsync(_ =>
            {
                Thread.Sleep(5);
                if (++items == 1)
                    dispatcher.BeginInvoke(DispatcherPriority.Input, () => itemsWhenInputRan = items);
            }, _timeSlice);
        });

        Assert.InRange(itemsWhenInputRan, 1, Count - 1);
    }
}
