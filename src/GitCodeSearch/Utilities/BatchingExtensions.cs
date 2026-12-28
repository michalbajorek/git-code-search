using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace GitCodeSearch.Utilities;

internal static class BatchingExtensions
{
    internal const int BufferCapacity = 512;

    /// <summary>
    /// Enumerates <paramref name="source"/> on the thread pool and passes its items in order to <paramref name="onItem"/>
    /// in the context of the caller. After every <paramref name="timeSlice"/> of work the caller's thread is yielded
    /// below input and render priority, so a slow <paramref name="onItem"/> does not freeze the UI.
    /// No item is passed once <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    public static async Task ForEachInTimeSlicesAsync<T>(this IAsyncEnumerable<T> source, Action<T> onItem, TimeSpan timeSlice,
        CancellationToken cancellationToken = default)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var channel = Channel.CreateBounded<T>(new BoundedChannelOptions(BufferCapacity) { SingleReader = true, SingleWriter = true });

        var producer = Task.Run(async () =>
        {
            try
            {
                await foreach (var item in source.WithCancellation(stop.Token).ConfigureAwait(false))
                {
                    await channel.Writer.WriteAsync(item, stop.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // The consumer reports its own error or cancellation after the producer exits.
            }
            finally
            {
                channel.Writer.Complete();
            }
        }, CancellationToken.None);

        try
        {
            await DeliverAsync(channel.Reader, onItem, timeSlice, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // If onItem throws, a writer blocked on a full channel must still be released.
            if (!producer.IsCompleted)
                await stop.CancelAsync().ConfigureAwait(false);
            await producer.ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private static async Task DeliverAsync<T>(ChannelReader<T> reader, Action<T> onItem, TimeSpan timeSlice, CancellationToken cancellationToken)
    {
        var slice = new Stopwatch();

        // onItem runs in the context of the caller
        while (!cancellationToken.IsCancellationRequested && await reader.WaitToReadAsync(CancellationToken.None)
            .ConfigureAwait(true))
        {
            slice.Restart();

            while (!cancellationToken.IsCancellationRequested && reader.TryRead(out var item))
            {
                onItem(item);

                if (slice.Elapsed >= timeSlice)
                {
                    await YieldAsync()
                        .ConfigureAwait(true);
                    slice.Restart();
                }
            }
        }
    }

    private static async Task YieldAsync()
    {
        if (SynchronizationContext.Current is DispatcherSynchronizationContext)
            await Dispatcher.Yield(DispatcherPriority.Background);
        else
            await Task.Yield();
    }
}
