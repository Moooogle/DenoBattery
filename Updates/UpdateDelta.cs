using System.IO.Compression;
using System.Security.Cryptography;

namespace DenoBattery;

static class UpdateDelta
{
    // Counterpart to tools/update_delta.py. An offset of -1 means literal data.
    // Every other instruction copies a range of this same file in the old install.
    internal static void Restore(byte[] patch, string root, string folder)
    {
        Directory.CreateDirectory(Path.Combine(folder, "Support"));
        foreach (var (name, result) in Decode(patch, root))
        {
            using var target = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write);
            target.Write(result, 0, result.Length);
        }
    }

    // DND1 records are independent. Consume the instructions even when a file
    // is already current or its original cannot be used as a patch source.
    internal static IEnumerable<(string Name, byte[] Bytes)> Decode(byte[] patch, string root,
        HashSet<string>? needed = null, UpdateLog? log = null)
    {
        PortableUpdate.CheckDirectory(root);
        using var gzip = new GZipStream(new MemoryStream(patch, false), CompressionMode.Decompress);
        using var input = new BinaryReader(gzip);
        if (input.ReadUInt32() != 0x31444e44) throw new InvalidDataException(); // DND1
        using var sha = SHA256.Create();
        long oldBudget = PortableUpdate.MaxUnpacked, newBudget = PortableUpdate.MaxUnpacked;
        int instructions = 100000;
        foreach (string name in PortableUpdate.Files.OrderBy(n => n, StringComparer.Ordinal))
        {
            int oldSize = input.ReadInt32(), size = input.ReadInt32();
            if (oldSize <= 0 || size <= 0 || oldSize > oldBudget || size > newBudget)
                throw new InvalidDataException();
            oldBudget -= oldSize;
            newBudget -= size;
            var before = input.ReadBytes(32);
            var expected = input.ReadBytes(32);
            byte[]? original = null;
            if (needed == null || needed.Contains(name))
            {
                try
                {
                    using var source = File.OpenRead(Path.Combine(root, name));
                    if (source.Length != oldSize) throw new InvalidDataException();
                    var bytes = new byte[oldSize];
                    source.FillBuffer(bytes);
                    if (!sha.ComputeHash(bytes).SequenceEqual(before)) throw new CryptographicException();
                    original = bytes;
                }
                catch (Exception e) when (needed != null && e is IOException or InvalidDataException or CryptographicException)
                {
                    string reason = e switch {
                        FileNotFoundException or DirectoryNotFoundException => "missing",
                        CryptographicException => "hash-mismatch",
                        InvalidDataException => "length-mismatch",
                        _ => "read-failed"
                    };
                    log?.Write("source-unusable reason=" + reason, name, e);
                }
            }
            var result = new byte[original == null ? Math.Min(size, 65536) : size];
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
                        int count = input.Read(result, original == null ? 0 : pos, Math.Min(result.Length, length));
                        if (count == 0) throw new EndOfStreamException();
                        length -= count;
                        pos += count;
                    }
                }
                else
                {
                    if (original != null) Buffer.BlockCopy(original, offset, result, pos, length);
                    pos += length;
                }
            }
            if (original == null) continue;
            if (!sha.ComputeHash(result).SequenceEqual(expected))
            {
                if (needed == null) throw new CryptographicException();
                log?.Write("patch-result-mismatch", name);
                continue;
            }
            yield return (name, result);
        }
        if (gzip.ReadByte() != -1) throw new InvalidDataException();
    }
}
