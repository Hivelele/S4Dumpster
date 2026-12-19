using System;
using System.IO;

namespace Netsphere.Network
{
    /// <summary>
    /// Managed LZO1X compressor for platforms without a native MiniLzo binary
    /// </summary>
    internal static class Lzo1X
    {
        private const int HashBits = 14;
        private const int MinMatch = 4;
        private const int MaxNearDistance = 0x4000;
        private const int MaxDistance = 0xBFFF;

        public static byte[] Compress(byte[] data)
        {
            using (var output = new MemoryStream(data.Length / 2 + 64))
            {
                var lastPositions = new int[1 << HashBits]; // position + 1, 0 = unused
                var literalStart = 0;
                var i = 0;

                while (i + MinMatch <= data.Length)
                {
                    var hash = (int)((BitConverter.ToUInt32(data, i) * 2654435761u) >> (32 - HashBits));
                    var candidate = lastPositions[hash] - 1;
                    lastPositions[hash] = i + 1;

                    var length = 0;
                    if (candidate >= 0 && i - candidate <= MaxDistance)
                    {
                        while (i + length < data.Length && data[candidate + length] == data[i + length])
                            ++length;
                    }

                    if (length < MinMatch)
                    {
                        ++i;
                        continue;
                    }

                    WriteLiterals(output, data, literalStart, i - literalStart);
                    WriteMatch(output, i - candidate, length);
                    i += length;
                    literalStart = i;
                }

                WriteLiterals(output, data, literalStart, data.Length - literalStart);

                // End of stream marker
                output.WriteByte(17);
                output.WriteByte(0);
                output.WriteByte(0);
                return output.ToArray();
            }
        }

        private static void WriteLiterals(MemoryStream output, byte[] data, int offset, int count)
        {
            if (count == 0)
                return;

            if (output.Length == 0 && count <= 238)
            {
                output.WriteByte((byte)(17 + count));
            }
            else if (count <= 3)
            {
                // Short runs are stored in the low bits of the previous match
                output.Position -= 2;
                var value = output.ReadByte();
                output.Position -= 1;
                output.WriteByte((byte)(value | count));
                output.Position = output.Length;
            }
            else if (count <= 18)
            {
                output.WriteByte((byte)(count - 3));
            }
            else
            {
                output.WriteByte(0);
                WriteLength(output, count - 18);
            }

            output.Write(data, offset, count);
        }

        private static void WriteMatch(MemoryStream output, int distance, int length)
        {
            int marker, maxShortLength;
            if (distance <= MaxNearDistance)
            {
                distance -= 1;
                marker = 32;
                maxShortLength = 33;
            }
            else
            {
                distance -= MaxNearDistance;
                marker = 16 | ((distance >> 11) & 8);
                maxShortLength = 9;
            }

            if (length <= maxShortLength)
            {
                output.WriteByte((byte)(marker | (length - 2)));
            }
            else
            {
                output.WriteByte((byte)marker);
                WriteLength(output, length - maxShortLength);
            }

            output.WriteByte((byte)(distance << 2));
            output.WriteByte((byte)(distance >> 6));
        }

        private static void WriteLength(MemoryStream output, int length)
        {
            for (; length > 255; length -= 255)
                output.WriteByte(0);

            output.WriteByte((byte)length);
        }
    }
}
