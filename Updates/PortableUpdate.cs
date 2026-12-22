using System.IO.Compression;
using System.Reflection;

namespace DenoBattery;

static class PortableUpdate
{
    internal const string Exe = "DenoBattery.exe";
    internal const int MaxUnpacked = 96 * 1024 * 1024;
    // This list is also the boundary of the files an update can change.
    internal static readonly string[] Files = [
        Exe, Exe + ".config", "SkiaSharp.dll", "libSkiaSharp.dll", "System.Buffers.dll",
        "System.Memory.dll", "System.Numerics.Vectors.dll", "System.Runtime.CompilerServices.Unsafe.dll",
        "Check-USB.cmd", "Demo.cmd", "QUICKSTART.txt", "LICENSE.txt", "THIRD-PARTY-NOTICES.txt",
        "Support/Check-Startup.cmd"
    ];

    internal static void Unpack(UpdateFeed feed, byte[] data, string folder, string? root = null, Version? from = null)
    {
        if (data.Length == feed.size) UnpackZip(feed, data, folder);
        else
        {
            var patch = feed.PatchFor(from ?? UpdateFeed.Current);
            if (root == null || patch == null) throw new InvalidDataException();
            patch.Verify(data);
            UpdateDelta.Restore(data, root, folder);
        }
        if (AssemblyName.GetAssemblyName(Path.Combine(folder, Exe)).Version!.ToString(3)
            != feed.Version.ToString()) throw new InvalidDataException();
    }

    private static void UnpackZip(UpdateFeed feed, byte[] data, string folder)
    {
        feed.VerifyZip(data);
        using var zip = new ZipArchive(new MemoryStream(data, false), ZipArchiveMode.Read);
        var remaining = new HashSet<string>(Files, StringComparer.Ordinal);
        long budget = MaxUnpacked;
        Directory.CreateDirectory(Path.Combine(folder, "Support"));
        foreach (var entry in zip.Entries)
        {
            if (!remaining.Remove(entry.FullName) || entry.Length <= 0 || entry.Length > budget)
                throw new InvalidDataException();
            budget -= entry.Length;
            using var source = entry.Open();
            using var target = new FileStream(Path.Combine(folder, entry.FullName), FileMode.CreateNew, FileAccess.Write);
            byte[] buffer = new byte[65536];
            int count;
            while ((count = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (target.Length + count > entry.Length) throw new InvalidDataException();
                target.Write(buffer, 0, count);
            }
            if (target.Length != entry.Length) throw new InvalidDataException();
        }
        if (remaining.Count != 0) throw new InvalidDataException();
    }

    internal static void CheckDirectory(string root)
    {
        string support = Path.Combine(root, "Support");
        if (Directory.Exists(support) && (File.GetAttributes(support) & FileAttributes.ReparsePoint) != 0)
            throw new IOException();
        foreach (string name in Files)
        {
            string path = Path.Combine(root, name);
            if (Directory.Exists(path) || (File.Exists(path) &&
                (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) != 0))
                throw new IOException();
        }
    }

    internal static void Install(string root, string work, Action launchAndConfirm, HashSet<string>? changed = null)
    {
        CheckDirectory(root);
        string backup = Path.Combine(work, "backup");
        Directory.CreateDirectory(Path.Combine(backup, "Support"));
        Directory.CreateDirectory(Path.Combine(root, "Support"));
        var undo = new Stack<Action>();
        try
        {
            foreach (string file in Files)
            {
                if (changed != null && !changed.Contains(file)) continue;
                string destination = Path.Combine(root, file);
                string original = Path.Combine(backup, file);
                if (File.Exists(destination))
                {
                    File.Move(destination, original);
                    undo.Push(() => File.Move(original, destination));
                }
                File.Move(Path.Combine(work, "new", file), destination);
                undo.Push(() => File.Delete(destination));
            }
            launchAndConfirm();
        }
        catch (Exception error)
        {
            var failures = new List<Exception>();
            foreach (var action in undo)
                try { action(); } catch (Exception e) { failures.Add(e); }
            if (failures.Count > 0) throw new AggregateException("Rollback", failures.Prepend(error));
            throw;
        }
    }
}
