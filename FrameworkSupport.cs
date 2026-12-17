using System.Runtime.InteropServices;

namespace DenoBattery
{
    static class DesktopRuntime
    {
#if !NETFRAMEWORK
        [System.Runtime.Versioning.SupportedOSPlatformGuard("windows")]
#endif
        public static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern ulong GetTickCount64();
        public static long Milliseconds => (long)GetTickCount64();

        public static void FillBuffer(this Stream stream, byte[] buffer)
        {
            int offset = 0;
            while (offset < buffer.Length)
            {
                int count = stream.Read(buffer, offset, buffer.Length - offset);
                if (count == 0) throw new EndOfStreamException();
                offset += count;
            }
        }
    }
}

#if NETFRAMEWORK
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}

namespace System.Runtime.Versioning
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    internal sealed class SupportedOSPlatformAttribute : Attribute
    {
        public SupportedOSPlatformAttribute(string platform) { }
    }
}
#endif
