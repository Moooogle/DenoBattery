namespace DenoBattery;

// Record only our own stage names, allowlisted files, versions and error codes.
// Never include exception messages, URLs, device details or user folder paths.
sealed class UpdateLog(Version from, Version to, string? directory = null)
{
    private readonly object gate = new();
    internal static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DenoBattery");
    internal static string FilePath => Path.Combine(Folder, "update.log");

    internal void Write(string stage, string? file = null, Exception? error = null)
    {
        lock (gate) Append(stage, file, error);
    }

    private void Append(string stage, string? file, Exception? error)
    {
        try
        {
            var path = Path.Combine(directory ?? Folder, "update.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path) && new FileInfo(path).Length >= 256 * 1024)
            {
                File.Delete(path + ".1");
                File.Move(path, path + ".1");
            }
            var cause = error?.GetBaseException();
            string name = file != null && PortableUpdate.Files.Contains(file) ? " file=" + file : "";
            string code = cause == null ? "" : $" error={cause.GetType().Name} 0x{cause.HResult:X8}";
            File.AppendAllText(path, $"{DateTimeOffset.Now:O} {from}->{to} {stage}{name}{code}\r\n");
        }
        catch (Exception) { } // Diagnostics must not block installation or rollback.
    }
}
