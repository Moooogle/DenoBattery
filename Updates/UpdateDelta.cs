using System.IO.Compression;
using System.Security.Cryptography;

namespace DenoBattery;

static class UpdateDelta
{
    // Counterpart to tools/update_delta.py. An offset of -1 means literal data.
    // Every other instruction copies a range of this same file in the old install.
    internal static void Restore(byte[] patch, string root, string folder)
    {
        PortableUpdate.CheckDirectory(root);
        using var gzip = new GZipStream(new MemoryStream(patch, false), CompressionMode.Decompress);
        using var input = new BinaryReader(gzip);
        if (input.ReadUInt32() != 0x31444e44) throw new InvalidDataException(); // DND1
        using var sha = SHA256.Create();
        Directory.CreateDirectory(Path.Combine(folder, "Support"));
        long oldBudget = PortableUpdate.MaxUnpacked, newBudget = PortableUpdate.MaxUnpacked;
        int instructions = 100000;
        foreach (string name in PortableUpdate.Files.OrderBy(n => n, StringComparer.Ordinal))
        {
            int oldSize = input.ReadInt32(), size = input.ReadInt32();
            if (oldSize <= 0 || size <= 0 || oldSize > oldBudget || size > newBudget)
                throw new InvalidDataException();
            oldBudget -= oldSize;
            newBudget -= size;
            using var source = File.OpenRead(Path.Combine(root, name));
            if (source.Length != oldSize) throw new InvalidDataException();
            var original = new byte[oldSize];
            source.FillBuffer(original);
            if (!sha.ComputeHash(original).SequenceEqual(input.ReadBytes(32))) throw new CryptographicException();
            var expected = input.ReadBytes(32);
            var result = new byte[size];
            int pos = 0;
            while (pos < size)
            {
                int offset = input.ReadInt32(), length = input.ReadInt32();
                if (--instructions < 0 || length <= 0 || length > size-pos ||
                    offset < -1 || (offset >= 0 && offset > oldSize-length))
                    throw new InvalidDataException();
                if (offset == -1)
                {
                    while (length > 0)
                    {
                        int count = input.Read(result, pos, length);
                        if (count == 0) throw new EndOfStreamException();
                        length -= count;
                        pos += count;
                    }
                }
                else
                {
                    Buffer.BlockCopy(original, offset, result, pos, length);
                    pos += length;
                }
            }
            if (!sha.ComputeHash(result).SequenceEqual(expected)) throw new CryptographicException();
            using var target = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write);
            target.Write(result, 0, result.Length);
        }
        if (gzip.ReadByte() != -1) throw new InvalidDataException();
    }
}
