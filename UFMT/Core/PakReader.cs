using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace UFMT.Core
{
    internal sealed class PakEntry
    {
        public string Path = string.Empty;
        public long Offset;
        public long CompressedSize;
        public long Size;
        public uint Method;
        public bool Encrypted;
        public uint BlockSize;
        public List<(long Start, long End)> Blocks = new();
    }

    internal sealed class PakIndex
    {
        public string MountPoint = string.Empty;
        public List<PakEntry> Entries = new();
    }

    internal static class PakReader
    {
        private const uint PakMagic = 0x5A6F12E1;
        private const int FooterSize = 44;
        private const int SupportedVersion = 3;

        internal static PakIndex ReadIndex(Stream stream)
        {
            if (stream.Length < FooterSize) throw new InvalidDataException("The file is too small to be a pak file.");

            stream.Seek(-FooterSize, SeekOrigin.End);
            uint magic;
            int version;
            long indexOffset;
            long indexSize;
            using (var footer = new BinaryReader(stream, Encoding.UTF8, true))
            {
                magic = footer.ReadUInt32();
                version = footer.ReadInt32();
                indexOffset = footer.ReadInt64();
                indexSize = footer.ReadInt64();
            }

            if (magic != PakMagic) throw new InvalidDataException("The file is not a valid pak file.");
            if (version != SupportedVersion) throw new NotSupportedException($"Pak version {version} is not supported. Only version {SupportedVersion} paks created by UFMT can be bundled.");
            if (indexOffset < 0 || indexSize <= 0 || indexOffset + indexSize > stream.Length - FooterSize) throw new InvalidDataException("The pak index is corrupted.");
            if (indexSize > int.MaxValue) throw new InvalidDataException("The pak index is too large.");

            stream.Seek(indexOffset, SeekOrigin.Begin);
            byte[] indexBytes = new byte[indexSize];
            ReadExactly(stream, indexBytes, 0, indexBytes.Length);

            var index = new PakIndex();
            using var ms = new MemoryStream(indexBytes, false);
            using var br = new BinaryReader(ms, Encoding.UTF8, true);

            index.MountPoint = ReadFString(br);
            int count = br.ReadInt32();
            if (count < 0 || count > 10_000_000) throw new InvalidDataException("The pak index has an invalid entry count.");

            for (int i = 0; i < count; i++)
            {
                var entry = new PakEntry { Path = ReadFString(br) };
                entry.Offset = br.ReadInt64();
                entry.CompressedSize = br.ReadInt64();
                entry.Size = br.ReadInt64();
                entry.Method = br.ReadUInt32();
                br.ReadBytes(20);
                if (entry.Method != 0)
                {
                    int blockCount = br.ReadInt32();
                    if (blockCount < 0 || blockCount > 1_000_000) throw new InvalidDataException($"Invalid compression block count for {entry.Path}.");
                    for (int b = 0; b < blockCount; b++)
                    {
                        long start = br.ReadInt64();
                        long end = br.ReadInt64();
                        entry.Blocks.Add((start, end));
                    }
                }
                entry.Encrypted = br.ReadByte() != 0;
                entry.BlockSize = br.ReadUInt32();
                index.Entries.Add(entry);
            }

            return index;
        }

        internal static byte[] ReadEntry(Stream stream, PakEntry entry)
        {
            if (entry.Encrypted) throw new NotSupportedException($"{entry.Path} is encrypted and cannot be bundled.");
            if (entry.Size < 0 || entry.Size > int.MaxValue) throw new InvalidDataException($"{entry.Path} has an invalid size.");

            byte[] output = new byte[entry.Size];

            if (entry.Method == 0)
            {
                long headerSize = 8 + 8 + 8 + 4 + 20 + 1 + 4;
                long dataOffset = entry.Offset + headerSize;
                if (dataOffset < 0 || dataOffset + entry.Size > stream.Length) throw new InvalidDataException($"{entry.Path} points outside of the pak file.");
                stream.Seek(dataOffset, SeekOrigin.Begin);
                ReadExactly(stream, output, 0, output.Length);
                return output;
            }

            if (entry.Method != 1) throw new NotSupportedException($"{entry.Path} uses an unsupported compression method ({entry.Method}).");

            int written = 0;
            foreach (var (start, end) in entry.Blocks)
            {
                long length = end - start;
                if (start < 0 || length <= 0 || end > stream.Length) throw new InvalidDataException($"{entry.Path} has an invalid compression block.");

                byte[] compressed = new byte[length];
                stream.Seek(start, SeekOrigin.Begin);
                ReadExactly(stream, compressed, 0, compressed.Length);

                using var input = new MemoryStream(compressed, false);
                using var zlib = new ZLibStream(input, CompressionMode.Decompress);
                while (true)
                {
                    int read = zlib.Read(output, written, output.Length - written);
                    if (read == 0) break;
                    written += read;
                    if (written == output.Length) break;
                }
            }

            if (written != output.Length) throw new InvalidDataException($"{entry.Path} could not be fully decompressed.");
            return output;
        }

        private static string ReadFString(BinaryReader br)
        {
            int length = br.ReadInt32();
            if (length == 0) return string.Empty;
            if (length > 0)
            {
                if (length > 65536) throw new InvalidDataException("Invalid string length in the pak index.");
                byte[] bytes = br.ReadBytes(length);
                if (bytes.Length != length) throw new EndOfStreamException();
                return Encoding.UTF8.GetString(bytes, 0, length - 1);
            }
            int chars = -length;
            if (chars > 65536) throw new InvalidDataException("Invalid string length in the pak index.");
            byte[] wide = br.ReadBytes(chars * 2);
            if (wide.Length != chars * 2) throw new EndOfStreamException();
            return Encoding.Unicode.GetString(wide, 0, (chars - 1) * 2);
        }

        private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read == 0) throw new EndOfStreamException("Unexpected end of the pak file.");
                total += read;
            }
        }
    }
}
