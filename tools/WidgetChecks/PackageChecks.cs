using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

static class PackageChecks
{
    public static void Verify(string directory, Assembly tested)
    {
        var binaries = Directory.GetFiles(directory, "*.dll")
            .Where(p => Path.GetFileName(p) != "libSkiaSharp.dll").Append(Path.Combine(directory,"DenoBattery.exe"))
            .ToDictionary(p => Path.GetFileNameWithoutExtension(p), StringComparer.OrdinalIgnoreCase);
        foreach (var (name,path) in binaries)
        {
            using var file = File.OpenRead(path);
            using var pe = new PEReader(file);
            var meta = pe.GetMetadataReader();
            foreach (var handle in meta.AssemblyReferences)
            {
                var reference = meta.GetAssemblyReference(handle);
                var dependency = meta.GetString(reference.Name);
                Console.WriteLine($"{name} -> {dependency} {reference.Version}");
                // These are operating system WinRT contracts, not distributable DLLs.
                if (name == "DenoBattery" && (reference.Flags & AssemblyFlags.WindowsRuntime) != 0 &&
                    dependency is "Windows.Foundation.FoundationContract" or "Windows.Foundation.UniversalApiContract")
                    continue;
                // ProtectedData is provided by the Windows .NET Framework 4.8 installation.
                if (name=="DenoBattery" && dependency=="System.Security" &&
                    reference.Version==new Version(4,0,0,0) &&
                    Convert.ToHexString(meta.GetBlobBytes(reference.PublicKeyOrToken))=="B03F5F7F11D50A3A" &&
                    !binaries.ContainsKey(dependency)) continue;
                if (binaries.TryGetValue(dependency, out var dll))
                {
                    if (AssemblyName.GetAssemblyName(dll).Version != reference.Version)
                        throw new InvalidDataException($"Binding mismatch for {dependency}");
                }
                else if (dependency is not ("mscorlib" or "System" or "System.Core" or "System.Net.Http" or "System.Windows.Forms" or "System.Drawing" or "System.Numerics" or "System.IO.Compression" or "System.Runtime.Serialization" or "System.Xml" or "System.Runtime.InteropServices.RuntimeInformation"))
                    throw new InvalidDataException($"Missing dependency {dependency}");
            }
            if (name != "DenoBattery") continue;
            if (pe.PEHeaders.CoffHeader.Machine != Machine.Amd64)
                throw new InvalidDataException("Expected AMD64");
            var resources = pe.PEHeaders.PEHeader!.ResourceTableDirectory;
            var native = pe.GetSectionData(resources.RelativeVirtualAddress).GetContent(0, resources.Size);
            if (native.AsSpan().IndexOf("UTF-8</activeCodePage>"u8) < 0)
                throw new InvalidDataException("Missing Windows UTF-8 manifest for Unicode install paths");
            var expected = tested.GetManifestResourceNames().Where(n => n == "Companion.bin" ||
                n.StartsWith("Christmas.") || n.StartsWith("Idle.") || n.StartsWith("Left_") || n.StartsWith("Right_")).ToHashSet();
            var data = pe.GetSectionData(pe.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress);
            foreach (var handle in meta.ManifestResources)
            {
                var resource = meta.GetManifestResource(handle);
                var key = meta.GetString(resource.Name);
                var reader = data.GetReader((int)resource.Offset, data.Length - (int)resource.Offset);
                var bytes = reader.ReadBytes(reader.ReadInt32());
                using var original = tested.GetManifestResourceStream(key)!;
                using var copy = new MemoryStream();
                original.CopyTo(copy);
                if (!bytes.SequenceEqual(copy.ToArray())) throw new InvalidDataException(key);
                expected.Remove(key);
            }
            if (expected.Count != 0) throw new InvalidDataException(string.Join(", ",expected));
        }
    }
}
