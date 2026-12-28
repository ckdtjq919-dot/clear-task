using System.Runtime.InteropServices;

namespace ClearTask.Windows;

internal static class ServiceMap
{
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint OpenSCManagerW(string? machine, string? database, uint access);
    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(nint handle);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool EnumServicesStatusExW(nint manager, int infoLevel, uint type,
        uint state, nint buffer, int size, out int needed, out int count, ref int resume, string? group);

    [StructLayout(LayoutKind.Sequential)]
    private struct Entry
    {
        public nint Name, DisplayName;
        public uint Type, State, Controls, Error, ServiceError, CheckPoint, WaitHint, Pid, Flags;
    }

    internal static IReadOnlyList<string>? Lookup(uint pid)
    {
        var map = ReadAll();
        return map == null ? null : map.GetValueOrDefault(pid) ?? [];
    }

    internal static Dictionary<uint, List<string>>? ReadAll()
    {
        var manager = OpenSCManagerW(null, null, 4); // SC_MANAGER_ENUMERATE_SERVICE
        if (manager == 0) return null;
        try
        {
            const int size = 256 * 1024;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                Dictionary<uint, List<string>> names = [];
                int resume = 0;
                while (true)
                {
                    bool done = EnumServicesStatusExW(manager, 0, 0x30, 1, buffer, size,
                        out _, out int count, ref resume, null);
                    if (!done && (Marshal.GetLastWin32Error() != 234 || count == 0)) return null;
                    for (int i = 0; i < count; i++)
                    {
                        var entry = Marshal.PtrToStructure<Entry>(buffer + i * Marshal.SizeOf<Entry>());
                        if (entry.Pid != 0 && Marshal.PtrToStringUni(entry.Name) is string name)
                        {
                            if (!names.TryGetValue(entry.Pid, out var group)) names[entry.Pid] = group = [];
                            group.Add(name);
                        }
                    }
                    if (done) return names;
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        finally { CloseServiceHandle(manager); }
    }
}
