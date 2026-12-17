using Microsoft.Win32.SafeHandles;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GitCodeSearch.Search.Index;

/// <summary>
/// A file of the index: the blobs it holds, and for each trigram the blobs which have it (<see cref="PostingLists"/>).
/// The blobs and the table of trigrams are read when it is opened, a posting list only when a search needs it.
/// A file which is not indexed, e.g. one too large, is in no posting list; it is a candidate of every search.
/// </summary>
/// <remarks>
/// The format: "GCSI", the version, the blobs (name, whether indexed), the trigrams (key, offset, length) in ascending order
/// of the keys, and then the posting lists, which the offsets count from.
/// </remarks>
internal sealed class IndexSegment : IDisposable
{
    private const int Magic = 0x49534347; // "GCSI"
    private const int Version = 1;

    private readonly SafeFileHandle handle_;
    private readonly int[] keys_;
    private readonly long[] offsets_;
    private readonly int[] lengths_;
    private readonly long dataStart_;

    private IndexSegment(string path, SafeFileHandle handle, string[] blobs, int[] unindexed, int[] keys, long[] offsets, int[] lengths, long dataStart)
    {
        Path = path;
        handle_ = handle;
        Blobs = blobs;
        UnindexedBlobs = unindexed;
        keys_ = keys;
        offsets_ = offsets;
        lengths_ = lengths;
        dataStart_ = dataStart;
    }

    public string Path { get; }

    /// <summary>
    /// The names of the blobs; a blob's number is its index.
    /// </summary>
    public IReadOnlyList<string> Blobs { get; }

    /// <summary>
    /// The ascending numbers of the blobs whose content is not indexed.
    /// </summary>
    public IReadOnlyList<int> UnindexedBlobs { get; }

    public long Size => RandomAccess.GetLength(handle_);

    /// <summary>
    /// Opened so that the file can be deleted while it is open, e.g. by an update which replaces it.
    /// </summary>
    public static IndexSegment Open(string path)
    {
        SafeFileHandle? handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

        try
        {
            // a stream of its own: one made of the handle would close it
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 64 * 1024);
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);

            if (reader.ReadInt32() != Magic || reader.ReadInt32() != Version)
                throw new InvalidDataException($"{path} is no index file of this version.");

            int blobCount = reader.ReadInt32();
            var blobs = new string[blobCount];
            var unindexed = new List<int>();

            for (int i = 0; i < blobCount; i++)
            {
                blobs[i] = reader.ReadString();

                if (!reader.ReadBoolean())
                    unindexed.Add(i);
            }

            int keyCount = reader.ReadInt32();
            var keys = new int[keyCount];
            var offsets = new long[keyCount];
            var lengths = new int[keyCount];

            for (int i = 0; i < keyCount; i++)
            {
                keys[i] = reader.ReadInt32();
                offsets[i] = reader.ReadInt64();
                lengths[i] = reader.ReadInt32();
            }

            var segment = new IndexSegment(path, handle, blobs, [.. unindexed], keys, offsets, lengths, stream.Position);
            handle = null;
            return segment;
        }
        finally
        {
            handle?.Dispose();
        }
    }

    /// <summary>
    /// The ascending numbers of the blobs which have all the trigrams, and of those not indexed.
    /// </summary>
    public List<int> FindCandidates(IReadOnlyList<int> trigrams)
    {
        List<int>? candidates = null;

        // the shortest lists first, the intersection only gets shorter
        foreach (int index in trigrams.Select(FindKey).OrderBy(index => index < 0 ? -1 : lengths_[index]))
        {
            if (index < 0)
            {
                candidates = [];
                break;
            }

            var list = ReadPostingList(index);
            candidates = candidates == null ? list : PostingLists.Intersect(candidates, list);

            if (candidates.Count == 0)
                break;
        }

        candidates ??= [.. Enumerable.Range(0, Blobs.Count)];

        if (UnindexedBlobs.Count == 0)
            return candidates;

        return [.. candidates.Union(UnindexedBlobs).Order()];
    }

    private int FindKey(int key) => Array.BinarySearch(keys_, key);

    private List<int> ReadPostingList(int index)
    {
        var bytes = ArrayPool<byte>.Shared.Rent(lengths_[index]);

        try
        {
            var span = bytes.AsSpan(0, lengths_[index]);
            int read = 0;

            while (read < span.Length)
            {
                int count = RandomAccess.Read(handle_, span[read..], dataStart_ + offsets_[index] + read);

                if (count == 0)
                    throw new InvalidDataException($"{Path} ends within a posting list.");

                read += count;
            }

            return PostingLists.Decode(span);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    public void Dispose() => handle_.Dispose();

    /// <summary>
    /// Collects the blobs of a new segment and writes it; see <see cref="IndexSegment"/>.
    /// </summary>
    internal sealed class Builder
    {
        private readonly List<string> blobs_ = [];
        private readonly List<bool> indexed_ = [];
        private readonly Dictionary<int, List<int>> postings_ = [];
        private readonly Trigrams.Collector collector_;

        public Builder(Trigrams.Collector collector)
        {
            collector_ = collector;
        }

        public int BlobCount => blobs_.Count;

        /// <summary>
        /// The bytes of the content added, by which the caller decides when to write a segment and start the next one.
        /// </summary>
        public long ContentSize { get; private set; }

        public void Add(string blob, ReadOnlySpan<byte> content)
        {
            int id = blobs_.Count;
            blobs_.Add(blob);
            indexed_.Add(true);
            ContentSize += content.Length;

            foreach (int key in collector_.Collect(content))
            {
                if (!postings_.TryGetValue(key, out var list))
                {
                    list = [];
                    postings_.Add(key, list);
                }

                list.Add(id);
            }
        }

        public void AddUnindexed(string blob)
        {
            blobs_.Add(blob);
            indexed_.Add(false);
        }

        /// <summary>
        /// Writes the segment to a temporary file first and then moves it, so a segment file is always complete.
        /// </summary>
        public void Write(string path)
        {
            string temporary = path + ".tmp";
            var data = new ArrayBufferWriter<byte>();
            var table = new List<(int Key, long Offset, int Length)>(postings_.Count);

            foreach (var (key, list) in postings_.OrderBy(p => p.Key))
            {
                int offset = data.WrittenCount;
                PostingLists.Encode(list, data);
                table.Add((key, offset, data.WrittenCount - offset));
            }

            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024))
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write(Magic);
                writer.Write(Version);
                writer.Write(blobs_.Count);

                for (int i = 0; i < blobs_.Count; i++)
                {
                    writer.Write(blobs_[i]);
                    writer.Write(indexed_[i]);
                }

                writer.Write(table.Count);

                foreach (var (key, offset, length) in table)
                {
                    writer.Write(key);
                    writer.Write(offset);
                    writer.Write(length);
                }

                writer.Write(data.WrittenSpan);
            }

            File.Move(temporary, path, overwrite: true);
        }
    }
}
