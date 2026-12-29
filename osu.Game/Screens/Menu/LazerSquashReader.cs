// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.IO.Compression;
using static System.Buffers.Binary.BinaryPrimitives;

namespace osu.Game.Screens.Menu
{
    // Only the fixed usr/bin layout used by the official gzip SquashFS 4 AppImage.
    // Never follow symlinks, mount the image or write its contents to disk.
    internal sealed class LazerSquashReader
    {
        private const int metadata_size = 8192;
        private readonly Stream input;
        private readonly long start;
        private readonly long inodes;
        private readonly long directories;
        private readonly int blockSize;
        private readonly byte[] encoded;

        internal LazerSquashReader(Stream input, int start, ReadOnlySpan<byte> header)
        {
            this.input = input;
            this.start = start;
            blockSize = ReadInt32LittleEndian(header[12..]);
            if (blockSize is < 4096 or > 1048576 || (blockSize & (blockSize - 1)) != 0)
                throw new InvalidDataException();

            encoded = new byte[Math.Max(blockSize, metadata_size)];
            inodes = checked(start + ReadInt64LittleEndian(header[64..]));
            directories = checked(start + ReadInt64LittleEndian(header[72..]));
        }

        internal Stream ReadResources(ulong root)
        {
            var usr = lookup(root, "usr"u8);
            var bin = lookup(usr, "bin"u8);
            lookup(bin, "osu!"u8);
            lookup(bin, "osu.Game.dll"u8);
            ulong resource = lookup(bin, "osu.Game.Resources.dll"u8);
            var inode = metadata(inodes, resource, 32);
            // The large resource DLL uses a basic file inode with no shared tail fragment.
            if (ReadUInt16LittleEndian(inode) != 2 || ReadUInt32LittleEndian(inode[20..]) != uint.MaxValue)
                throw new InvalidDataException();

            int length = ReadInt32LittleEndian(inode[28..]);
            if (length is <= 0 or > 256 * 1024 * 1024)
                throw new InvalidDataException();

            int blocks = (length + blockSize - 1) / blockSize;
            long data = start + ReadUInt32LittleEndian(inode[16..]);
            var sizes = metadata(inodes, resource, 32 + blocks * 4)[32..];
            input.Position = data;
            byte[] result = new byte[length];
            for (int i = 0; i < blocks; i++)
            {
                int size = ReadInt32LittleEndian(sizes[(4 * i)..]);
                var output = result.AsSpan(i * blockSize, Math.Min(blockSize, length - i * blockSize));
                if (size != 0 && readBlock(size & ~(1 << 24), (size & (1 << 24)) != 0, output) != output.Length)
                    throw new InvalidDataException();
            }

            return new MemoryStream(result, false);
        }

        private ulong lookup(ulong reference, ReadOnlySpan<byte> name)
        {
            var inode = metadata(inodes, reference, 32);
            uint block;
            int length;
            ushort offset;
            switch (ReadUInt16LittleEndian(inode))
            {
                case 1:
                    block = ReadUInt32LittleEndian(inode[16..]);
                    length = ReadUInt16LittleEndian(inode[24..]);
                    offset = ReadUInt16LittleEndian(inode[26..]);
                    break;

                case 8:
                    inode = metadata(inodes, reference, 40);
                    block = ReadUInt32LittleEndian(inode[24..]);
                    length = ReadInt32LittleEndian(inode[20..]);
                    offset = ReadUInt16LittleEndian(inode[34..]);
                    break;

                default:
                    throw new InvalidDataException();
            }

            // SquashFS directory lengths include three virtual bytes for dot entries.
            var entries = metadata(directories, ((ulong)block << 16) | offset, checked(length - 3));
            while (!entries.IsEmpty)
            {
                int last = ReadInt32LittleEndian(entries);
                if (last is < 0 or > 255)
                    throw new InvalidDataException();

                ulong high = (ulong)ReadUInt32LittleEndian(entries[4..]) << 16;
                entries = entries[12..];
                for (int i = 0; i <= last; i++)
                {
                    int size = ReadUInt16LittleEndian(entries[6..]) + 1;
                    if (entries.Slice(8, size).SequenceEqual(name))
                        return high | ReadUInt16LittleEndian(entries);

                    entries = entries[(8 + size)..];
                }
            }

            throw new InvalidDataException();
        }

        private ReadOnlySpan<byte> metadata(long table, ulong reference, int length)
        {
            int offset = (ushort)reference;
            if (offset >= metadata_size || length is < 0 or > 1048576)
                throw new InvalidDataException();

            input.Position = checked(table + (long)(reference >> 16));
            byte[] buffer = new byte[offset + length + metadata_size];
            int used = 0;
            while (used < offset + length)
            {
                input.ReadExactly(encoded.AsSpan(0, 2));
                int size = ReadUInt16LittleEndian(encoded);
                int count = readBlock(size & 0x7fff, (size & 0x8000) != 0, buffer.AsSpan(used, metadata_size));
                if (count < metadata_size && used + count < offset + length)
                    throw new InvalidDataException();

                used += count;
            }

            return buffer.AsSpan(offset, length);
        }

        private int readBlock(int size, bool raw, Span<byte> output)
        {
            if (size <= 0 || size > output.Length)
                throw new InvalidDataException();

            if (raw)
            {
                input.ReadExactly(output[..size]);
                return size;
            }

            input.ReadExactly(encoded.AsSpan(0, size));
            using var compressed = new MemoryStream(encoded, 0, size, false);
            using var inflater = new ZLibStream(compressed, CompressionMode.Decompress);
            return inflater.ReadAtLeast(output, output.Length, throwOnEndOfStream: false);
        }
    }
}
