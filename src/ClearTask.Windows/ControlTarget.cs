using ClearTask.Core;
using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;
using static ClearTask.Core.ProcessActionOutcome;

namespace ClearTask.Windows;

internal sealed class ControlTarget : IControlTarget
{
    private readonly ProcessIdentity id;
    private readonly SafeProcessHandle handle;
    private readonly int openError;
    private SafeFileHandle? imageLock;
    private const uint WaitTimeout = 258;
    private const uint WaitFailed = uint.MaxValue;

    public ControlTarget(ProcessIdentity id, bool force)
    {
        this.id = id;
        // SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION. Termination right only on second request.
        handle = SystemReader.OpenProcess(0x101000u | (force ? 1u : 0u), false, id.ProcessId);
        openError = Marshal.GetLastWin32Error();
    }

    public void Dispose()
    {
        imageLock?.Dispose();
        handle.Dispose();
    }

    public ProcessActionOutcome? Check()
    {
        if (handle.IsInvalid) return openError switch
        {
            5 => AccessDenied, 87 => ProcessExitedOrReused, _ => Failed
        };
        if (!SystemReader.GetProcessTimes(handle, out long created, out long exit, out _, out _))
            return Marshal.GetLastWin32Error() == 5 ? AccessDenied : BlockedBySafetyPolicy;
        if (created != id.CreationTimeUtcFileTime || exit != 0 || WaitForSingleObject(handle, 0) == 0)
            return ProcessExitedOrReused;
        if (!SystemReader.IsProcessCritical(handle, out bool critical) || critical ||
            WaitForSingleObject(handle, 0) != WaitTimeout) return BlockedBySafetyPolicy;
        return null;
    }

    public ProcessEvidence Inspect()
    {
        var image = SystemReader.Inspect(id);
        if (image.AccessDenied) throw new UnauthorizedAccessException();
        if (image.Path == null || image.Critical != false || image.Path.StartsWith(@"\\", StringComparison.Ordinal)
            || new DriveInfo(image.Path).DriveType != DriveType.Fixed)
            return new("", null, new(SignatureState.Unknown), ParentState.Unavailable, null, null, image.Critical);

        var frame = SystemReader.Read();
        var current = frame.Processes.Find(p => p.Identity == id);
        if (current == null || !string.Equals(current.Name, Path.GetFileName(image.Path), StringComparison.OrdinalIgnoreCase))
            return new("", null, new(SignatureState.Unknown), ParentState.Unavailable, null, null, image.Critical);
        var parent = frame.Processes.Find(p => p.Pid == current.ParentPid);
        var state = ProcessRules.Parent(current.Created, parent?.Created, current.ParentPid != 0 && parent == null);
        imageLock = File.OpenHandle(image.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var trust = Authenticode.Check(image.Path);
        return new(current.Name, image.Path, trust, state, parent?.Name, ServiceMap.Lookup(id.ProcessId), image.Critical);
    }

    public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellation)
    {
        long end = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            uint result = WaitForSingleObject(handle, 0);
            if (result == 0) return true;
            if (result == WaitFailed) throw new Win32Exception();
            long left = end - Environment.TickCount64;
            if (left <= 0) return false;
            await Task.Delay((int)Math.Min(50, left), cancellation).ConfigureAwait(false);
        }
    }

    private List<nint> Windows()
    {
        List<nint> windows = [];
        if (!EnumWindows((hwnd, _) =>
        {
            if (Owned(hwnd)) windows.Add(hwnd);
            return true;
        }, 0)) throw new Win32Exception();
        return windows;
    }

    private bool Owned(nint hwnd) =>
        GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == id.ProcessId;

    public ProcessActionOutcome? RequestClose(out bool windowless)
    {
        var windows = Windows();
        windowless = windows.Count == 0;
        if (windowless) return null;
        bool sent = false;
        foreach (var hwnd in windows)
        {
            if (Check() is { } invalid)
                return sent && invalid == ProcessExitedOrReused ? null : invalid;
            if (!Owned(hwnd)) continue;
            if (PostMessageW(hwnd, 0x0010, 0, 0)) sent = true; // WM_CLOSE
            else if (Marshal.GetLastWin32Error() == 5) return AccessDenied;
        }
        return sent ? null : BlockedBySafetyPolicy;
    }

    public ProcessActionOutcome? ForceClose(bool allowResponsive)
    {
        if (!allowResponsive && !AllWindowsHung()) return BlockedBySafetyPolicy;
        if (Check() is { } invalid) return invalid;
        if (!TerminateProcess(handle, 1)) throw new Win32Exception();
        return null;
    }

    private bool AllWindowsHung()
    {
        // A responsive window could be asking the user to save. Only accept actual timeouts.
        var windows = Windows();
        if (windows.Count == 0) return false;
        foreach (var hwnd in windows)
        {
            if (!Owned(hwnd) || SendMessageTimeoutW(hwnd, 0, 0, 0, 0x22, 500, out _) != 0 ||
                Marshal.GetLastWin32Error() != 1460) return false;
        }
        return Windows().ToHashSet().SetEquals(windows);
    }

    public ProcessActionOutcome RestartExplorer() => ExplorerRestart.Run(id, Check);

    private delegate bool WindowCallback(nint hwnd, nint data);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessageW(nint hwnd, uint msg, nuint wParam, nint lParam);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SendMessageTimeoutW(nint hwnd, uint msg, nuint wParam, nint lParam,
        uint flags, uint timeout, out nuint result);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle process, uint timeout);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(SafeProcessHandle process, uint code);
}
