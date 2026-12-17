using System;
using System.Collections.Generic;

namespace GitCodeSearch.Search.Index;

/// <summary>
/// Trigrams of bytes: every 3 consecutive bytes of a file, with the ASCII letters in lower case. Bytes, not characters,
/// as git grep matches the bytes of a file, which need not be UTF-8. A key holds the 3 bytes in its lower 24 bits.
/// </summary>
internal static class Trigrams
{
    /// <summary>
    /// The number of different keys.
    /// </summary>
    public const int KeyCount = 1 << 24;

    private const int KeyMask = KeyCount - 1;

    public static byte Fold(byte value) => value is >= (byte)'A' and <= (byte)'Z' ? (byte)(value | 0x20) : value;

    public static int Key(byte first, byte second, byte third) => (Fold(first) << 16) | (Fold(second) << 8) | Fold(third);

    /// <summary>
    /// Adds the keys of all trigrams of <paramref name="bytes"/>, each once, to <paramref name="keys"/>.
    /// </summary>
    /// <param name="asciiOnly">Leaves out the trigrams with a byte which is not ASCII: a search ignoring case
    /// matches other bytes for them, e.g. "Ą" for "ą".</param>
    public static void AddKeys(ReadOnlySpan<byte> bytes, ISet<int> keys, bool asciiOnly = false)
    {
        for (int i = 0; i + 2 < bytes.Length; i++)
        {
            if (asciiOnly && (bytes[i] >= 0x80 || bytes[i + 1] >= 0x80 || bytes[i + 2] >= 0x80))
                continue;

            keys.Add(Key(bytes[i], bytes[i + 1], bytes[i + 2]));
        }
    }

    /// <summary>
    /// Collects the different trigrams of one file after another; it keeps a bit per key, 2 MB, which it clears after each file.
    /// </summary>
    internal sealed class Collector
    {
        private readonly ulong[] seen_ = new ulong[KeyCount / 64];
        private readonly List<int> keys_ = [];

        /// <summary>
        /// The keys of the different trigrams of <paramref name="content"/>, valid until the next call.
        /// </summary>
        public IReadOnlyList<int> Collect(ReadOnlySpan<byte> content)
        {
            foreach (int key in keys_)
                seen_[key >> 6] = 0;

            keys_.Clear();

            if (content.Length < 3)
                return keys_;

            int rolling = (Fold(content[0]) << 8) | Fold(content[1]);

            for (int i = 2; i < content.Length; i++)
            {
                rolling = ((rolling << 8) | Fold(content[i])) & KeyMask;
                ulong bit = 1UL << (rolling & 63);
                ref ulong word = ref seen_[rolling >> 6];

                if ((word & bit) == 0)
                {
                    word |= bit;
                    keys_.Add(rolling);
                }
            }

            return keys_;
        }
    }
}
