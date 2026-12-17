using System;
using System.Buffers;
using System.Collections.Generic;

namespace GitCodeSearch.Search.Index;

/// <summary>
/// A posting list: the ascending numbers of the files which have a trigram. On disk each number is stored as its
/// difference to the one before, in 7 bits a byte (a varint), so the numbers of a long list take a byte or two each.
/// </summary>
internal static class PostingLists
{
    public static void Encode(IReadOnlyList<int> ascending, IBufferWriter<byte> writer)
    {
        int previous = -1;

        foreach (int id in ascending)
        {
            if (id <= previous)
                throw new ArgumentException("The numbers must ascend.", nameof(ascending));

            uint delta = (uint)(id - previous);
            previous = id;

            var span = writer.GetSpan(5);
            int written = 0;

            while (delta >= 0x80)
            {
                span[written++] = (byte)(delta | 0x80);
                delta >>= 7;
            }

            span[written++] = (byte)delta;
            writer.Advance(written);
        }
    }

    public static List<int> Decode(ReadOnlySpan<byte> bytes)
    {
        var ids = new List<int>();
        int previous = -1;
        int i = 0;

        while (i < bytes.Length)
        {
            uint delta = 0;
            int shift = 0;
            byte value;

            do
            {
                if (i >= bytes.Length || shift > 28)
                    throw new FormatException("A posting list ends within a number.");

                value = bytes[i++];
                delta |= (uint)(value & 0x7F) << shift;
                shift += 7;
            }
            while ((value & 0x80) != 0);

            previous += (int)delta;
            ids.Add(previous);
        }

        return ids;
    }

    /// <summary>
    /// The numbers which are in both ascending lists, ascending.
    /// </summary>
    public static List<int> Intersect(IReadOnlyList<int> first, IReadOnlyList<int> second)
    {
        var result = new List<int>(Math.Min(first.Count, second.Count));
        int i = 0;
        int j = 0;

        while (i < first.Count && j < second.Count)
        {
            int compare = first[i].CompareTo(second[j]);

            if (compare == 0)
            {
                result.Add(first[i]);
                i++;
                j++;
            }
            else if (compare < 0)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return result;
    }
}
