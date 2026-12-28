using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace GitCodeSearch.Utilities;

internal static class OrderedParallel
{
    internal const int BufferCapacity = 256;

    /// <summary>
    /// Returns the items of the sources one source after another, as if they were read one by one, while up to
    /// <paramref name="maxParallel"/> of them are read on the thread pool. The items of the source whose turn it is come
    /// as they are read, those of the later ones are kept until their turn. An error of a source comes after its items.
    /// Sources still read when the enumeration ends early are cancelled, and it ends when they have.
    /// </summary>
    public static async IAsyncEnumerable<T> ConcatAsync<T>(this IEnumerable<IAsyncEnumerable<T>> sources, int maxParallel,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxParallel);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var slots = new SemaphoreSlim(maxParallel);
        using var remaining = sources.GetEnumerator();
        Queue<(ChannelReader<T> Items, Task Reading)> started = new();

        try
        {
            // Let short searches free slots behind a slow first repository, but also bound
            // the number of completed channels waiting for their turn.
            bool exhausted = false;
            while (true)
            {
                while (!exhausted && started.Count < 2L * maxParallel)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (remaining.MoveNext())
                        started.Enqueue(Start(remaining.Current, slots, stop.Token));
                    else
                        exhausted = true;
                }

                if (!started.TryPeek(out var current))
                    yield break;

                await foreach (var item in current.Items.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                    yield return item;

                await current.Reading.ConfigureAwait(false);
                started.Dequeue();
            }
        }
        finally
        {
            await stop.CancelAsync()
                .ConfigureAwait(false);
            // they do not fail, their errors are in the channels
            await Task.WhenAll(started.Select(s => s.Reading))
                .ConfigureAwait(false);
        }
    }

    private static (ChannelReader<T> Items, Task Reading) Start<T>(IAsyncEnumerable<T> source, SemaphoreSlim slots, CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<T>(new BoundedChannelOptions(BufferCapacity) { SingleReader = true, SingleWriter = true });

        // queued here rather than on the thread pool, so the sources begin in their order
        var slot = slots.WaitAsync(cancellationToken);

        return (channel.Reader, Task.Run(() => ReadAsync(source, channel.Writer, slot, slots, cancellationToken), CancellationToken.None));
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types",
        Justification = "Every error is passed on to the reader of the channel.")]
    private static async Task ReadAsync<T>(IAsyncEnumerable<T> source, ChannelWriter<T> writer, Task slot, SemaphoreSlim slots,
        CancellationToken cancellationToken)
    {
        try
        {
            await slot
                .ConfigureAwait(false);

            try
            {
                // the slot may be the one a cancelled source has just left
                cancellationToken.ThrowIfCancellationRequested();

                await foreach (var item in source.WithCancellation(cancellationToken)
                    .ConfigureAwait(false))
                    await writer.WriteAsync(item, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                slots.Release();
            }

            writer.Complete();
        }
        catch (Exception e)
        {
            writer.Complete(e);
        }
    }
}
