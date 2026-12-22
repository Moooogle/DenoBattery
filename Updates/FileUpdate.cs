using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography;

namespace DenoBattery;

sealed partial class UpdateFeed
{
    [DataMember] internal FileEntry[]? files;

    [DataContract]
    internal sealed class FileEntry
    {
        [DataMember] internal string name = "";
        [DataMember] internal int size, packed;
        [DataMember] internal string sha256 = "", digest = "";
        internal string Asset(Version version) => $"Deno-{version}-{digest}.part";
        internal void VerifyPacked(byte[] data) => VerifyHash(data, packed, digest);
        internal void Verify(byte[] data) => VerifyHash(data, size, sha256);

        internal byte[] Extract(byte[] data)
        {
            VerifyPacked(data);
            using var gzip = new GZipStream(new MemoryStream(data, false), CompressionMode.Decompress);
            var bytes = new byte[size];
            gzip.FillBuffer(bytes);
            if (gzip.ReadByte() != -1) throw new InvalidDataException();
            Verify(bytes);
            return bytes;
        }

        internal bool Matches(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != size) return false;
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() == sha256;
        }
    }

    private void ValidateFiles()
    {
        if (files == null) return; // Original signed manifests remain supported.
        var names = new HashSet<string>(PortableUpdate.Files, StringComparer.Ordinal);
        long budget = PortableUpdate.MaxUnpacked;
        foreach (var file in files)
        {
            if (file == null || !names.Remove(file.name) || file.size <= 0 || file.size > budget ||
                file.packed <= 0 || file.packed > MaxZip || !ValidHash(file.sha256) || !ValidHash(file.digest))
                throw new InvalidDataException();
            budget -= file.size;
        }
        if (names.Count != 0 || size == 0) throw new InvalidDataException();
    }

    // The helper derives the install set itself from the verified manifest.
    // A missing staged file is permissible only if the installed copy matches.
    internal HashSet<string> VerifyStaged(string root, string folder, UpdateLog? log = null)
    {
        PortableUpdate.CheckDirectory(root);
        PortableUpdate.CheckDirectory(folder);
        var changes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files ?? throw new InvalidDataException())
        {
            var staged = Path.Combine(folder, file.name);
            bool replace = File.Exists(staged);
            var path = replace ? staged : Path.Combine(root, file.name);
            try
            {
                if (!file.Matches(path)) throw new CryptographicException();
                if (file.name == PortableUpdate.Exe &&
                    AssemblyName.GetAssemblyName(path).Version!.ToString(3) != version)
                    throw new InvalidDataException();
            }
            catch (Exception e) { log?.Write("staged-verification-failed", file.name, e); throw; }
            if (replace) changes.Add(file.name);
        }
        return changes;
    }

    internal static void Stage(string folder, Dictionary<string, byte[]> changes)
    {
        Directory.CreateDirectory(Path.Combine(folder, "Support"));
        foreach (string name in PortableUpdate.Files)
        {
            if (!changes.TryGetValue(name, out var data)) continue;
            using var output = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write);
            output.Write(data, 0, data.Length);
        }
    }

    private async Task<Dictionary<string, byte[]>?> BuildChanges(string root, Version source,
        HttpClient client, IProgress<UpdateProgress> progress, CancellationToken token, UpdateLog? log)
    {
        PortableUpdate.CheckDirectory(root);
        var needed = new HashSet<string>(StringComparer.Ordinal);
        var changes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in files!)
        {
            token.ThrowIfCancellationRequested();
            var path = Path.Combine(root, file.name);
            if (file.Matches(path)) continue;
            needed.Add(file.name);
            if (!File.Exists(path)) log?.Write("missing", file.name);
        }
        log?.Write($"reuse={files!.Length - needed.Count} changed={needed.Count}");
        var patch = PatchFor(source);
        if (patch == null) log?.Write("no-matching-patch use-files");
        else if (patch.size < files.Where(f => needed.Contains(f.name)).Sum(f => (long)f.packed))
        {
            string stage = "patch-download";
            try
            {
                var data = await FetchAsset(client, patch.Name(Version), patch.size, patch.Verify,
                    progress, token, true, log).ConfigureAwait(false);
                stage = "patch-decode";
                foreach (var (name, bytes) in UpdateDelta.Decode(data, root, needed, log))
                {
                    token.ThrowIfCancellationRequested();
                    var file = files.Single(f => f.name == name);
                    file.Verify(bytes);
                    changes.Add(name, bytes);
                    needed.Remove(name);
                }
            }
            catch (Exception e) when (UpdateTransfer.CanRetry(e))
            {
                token.ThrowIfCancellationRequested();
                log?.Write(stage + "-failed use-files", error: e);
            }
        }
        else log?.Write("individual-files-smaller-than-patch");

        var repairs = files.Where(f => needed.Contains(f.name)).ToArray();
        if (repairs.Sum(f => (long)f.packed) >= size)
        {
            log?.Write("fallback=full reason=files-not-smaller");
            return null;
        }
        foreach (var file in repairs)
        {
            token.ThrowIfCancellationRequested();
            log?.Write("repair", file.name);
            try
            {
                var data = await FetchAsset(client, file.Asset(Version), file.packed, file.VerifyPacked,
                    progress, token, false, log, file.name).ConfigureAwait(false);
                changes.Add(file.name, file.Extract(data));
            }
            catch (Exception e) when (UpdateTransfer.CanRetry(e))
            {
                token.ThrowIfCancellationRequested();
                log?.Write("fallback=full reason=file-repair-failed", file.name, e);
                return null;
            }
        }
        return changes;
    }
}
