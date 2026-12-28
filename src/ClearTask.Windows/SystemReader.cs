using ClearTask.Core;
using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ClearTask.Windows;

internal sealed record Sample(uint Pid, string Name, long Created, uint ParentPid,
    long CpuTicks, long? PrivateBytes, long? ReadBytes = null, long? WrittenBytes = null)
{
    public ProcessIdentity? Identity => Created > 0 ? new(Pid, Created) : null;
}

internal sealed record Frame(List<Sample> Processes, long Total, long Idle,
    long? Memory, long? Used, bool Elevated, long? Timestamp = null);

internal static class SystemReader
{
    // x64 SYSTEM_PROCESS_INFORMATION prefix. Keep the undocumented layout isolated.
    private const int HeaderSize = 0x100;
    [StructLayout(LayoutKind.Explicit, Size = HeaderSize)]
    private struct Header
    {
        [FieldOffset(0)] public uint Next;
        [FieldOffset(8)] public long PrivateWorkingSetSize;
        [FieldOffset(32)] public long Created;
        [FieldOffset(40)] public long User;
        [FieldOffset(48)] public long Kernel;
        [FieldOffset(56)] public ushort NameBytes;
        [FieldOffset(64)] public nint Name;
        [FieldOffset(80)] public nuint Pid;
        [FieldOffset(88)] public nuint Parent;
        // Transfer bytes follow the three operation counts. Checked against GetProcessIoCounters.
        [FieldOffset(0xE8)] public long ReadTransferCount;
        [FieldOffset(0xF0)] public long WriteTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Size, Load;
        public long Total, Available, PageFile, AvailablePageFile, Virtual, AvailableVirtual, Extended;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int kind, nint buffer, int size, out int returned);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    private static readonly bool Elevated = CheckElevation();

    private static bool CheckElevation()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var principal = new System.Security.Principal.WindowsPrincipal(identity);
        return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    internal static Frame Read()
    {
        var processes = Enumerate(out long timestamp);
        if (!GetSystemTimes(out long idle, out long kernel, out long user))
            throw new Win32Exception();
        var memory = new MemoryStatus { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
        bool known = GlobalMemoryStatusEx(ref memory);
        return new(processes, kernel + user, idle, known ? memory.Total : null,
            known ? memory.Total - memory.Available : null,
            Elevated, timestamp);
    }

    private static List<Sample> Enumerate(out long timestamp)
    {
        if (IntPtr.Size != 8) throw new PlatformNotSupportedException("An x64 process is required.");
        int size = 1024 * 1024;
        while (size <= 128 * 1024 * 1024)
        {
            byte[] rented = System.Buffers.ArrayPool<byte>.Shared.Rent(size);
            var pin = GCHandle.Alloc(rented, GCHandleType.Pinned);
            nint buffer = pin.AddrOfPinnedObject();
            try
            {
                int status = NtQuerySystemInformation(5, buffer, size, out int length);
                timestamp = Stopwatch.GetTimestamp();
                if (status == unchecked((int)0xC0000004))
                {
                    size = checked(Math.Max(length + 65536, size * 2));
                    continue;
                }
                if (status != 0 || length > size)
                    throw new InvalidOperationException($"SystemProcessInformation: {status:X8}");

                List<Sample> rows = [];
                for (int offset = 0; offset <= length - HeaderSize;)
                {
                    var h = Marshal.PtrToStructure<Header>(buffer + offset);
                    if (h.Pid != 0)
                    {
                        string? name = h.NameBytes > 0 && h.Name >= buffer &&
                            h.Name <= buffer + length - h.NameBytes
                            ? Marshal.PtrToStringUni(h.Name, h.NameBytes / 2) : null;
                        rows.Add(new((uint)h.Pid, name ?? $"PID {h.Pid}", h.Created,
                            (uint)h.Parent, h.User + h.Kernel,
                            h.PrivateWorkingSetSize >= 0 ? h.PrivateWorkingSetSize : null,
                            h.ReadTransferCount >= 0 ? h.ReadTransferCount : null,
                            h.WriteTransferCount >= 0 ? h.WriteTransferCount : null));
                    }
                    if (h.Next == 0) return rows;
                    if (h.Next < HeaderSize || h.Next > length - offset) break;
                    offset += (int)h.Next;
                }
                throw new InvalidDataException("Unexpected process information layout.");
            }
            finally
            {
                pin.Free();
                System.Buffers.ArrayPool<byte>.Shared.Return(rented);
            }
        }
        throw new InvalidDataException("Process information exceeds limit.");
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetProcessTimes(SafeProcessHandle process, out long creation,
        out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags,
        StringBuilder path, ref int size);
    [DllImport("kernel32.dll")]
    internal static extern bool IsProcessCritical(SafeProcessHandle process, out bool critical);

    // null indicates insufficient access, not evidence that the process has exited.
    internal static bool? StillAlive(ProcessIdentity id)
    {
        using var process = OpenProcess(0x1000, false, id.ProcessId);
        if (process.IsInvalid) return Marshal.GetLastWin32Error() == 87 ? false : null;
        if (!GetProcessTimes(process, out long created, out long exit, out _, out _)) return null;
        return created == id.CreationTimeUtcFileTime && exit == 0;
    }

    internal static ImageInfo Inspect(ProcessIdentity id)
    {
        if (id.ProcessId == 4) return new(null, true, true);
        using var handle = OpenProcess(0x1000, false, id.ProcessId); // QUERY_LIMITED_INFORMATION
        if (handle.IsInvalid || !GetProcessTimes(handle, out long created, out _, out _, out _))
            return new(null, null, Marshal.GetLastWin32Error() == 5);
        if (created != id.CreationTimeUtcFileTime) return new(null, null, false);
        bool? critical = IsProcessCritical(handle, out bool value) ? value : null;
        int length = 32768;
        var path = new StringBuilder(512, length);
        length = path.Capacity;
        if (!QueryFullProcessImageNameW(handle, 0, path, ref length))
        {
            if (Marshal.GetLastWin32Error() != 122)
                return new(null, critical, Marshal.GetLastWin32Error() == 5);
            length = path.EnsureCapacity(32768);
            if (!QueryFullProcessImageNameW(handle, 0, path, ref length))
                return new(null, critical, Marshal.GetLastWin32Error() == 5);
        }
        return new(path.ToString(), critical, false);
    }
}

internal sealed record ImageInfo(string? Path, bool? Critical, bool AccessDenied, SignatureInfo? Signature = null);
