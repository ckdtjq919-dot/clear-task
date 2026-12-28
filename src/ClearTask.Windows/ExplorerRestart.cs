using System.Runtime.InteropServices;
using System.Text;
using ClearTask.Core;
using static ClearTask.Core.ProcessActionOutcome;

namespace ClearTask.Windows;

internal static class ExplorerRestart
{
    // RM_UNIQUE_PROCESS embeds FILETIME with 4-byte alignment.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct UniqueProcess { public uint Pid; public long Created; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Application
    {
        public UniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Service;
        public uint Type, Status, Session;
        public int Restartable;
    }

    private static uint ShellPid()
    {
        var shell = GetShellWindow();
        return shell != 0 && ControlTarget.GetWindowThreadProcessId(shell, out var pid) != 0 ? pid : 0;
    }

    internal static ProcessActionOutcome Run(ProcessIdentity id, Func<ProcessActionOutcome?> check)
    {
        if (ShellPid() != id.ProcessId) return BlockedBySafetyPolicy;
        uint status = RmStartSession(out uint session, 0, new StringBuilder(33));
        if (status != 0) return status == 5 ? AccessDenied : Failed;
        try
        {
            var process = new UniqueProcess { Pid = id.ProcessId, Created = id.CreationTimeUtcFileTime };
            status = RmRegisterResources(session, 0, 0, 1, ref process, 0, 0);
            if (status != 0) return status == 5 ? AccessDenied : Failed;
            var list = new Application[1];
            uint count = 1;
            if (RmGetList(session, out _, ref count, list, out uint reboot) != 0 || reboot != 0 ||
                count != 1 || list[0].Type != 4 || list[0].Restartable == 0 ||
                list[0].Process.Pid != process.Pid || list[0].Process.Created != process.Created ||
                ShellPid() != id.ProcessId) return BlockedBySafetyPolicy;
            if (check() is { } invalid) return invalid;

            // No force flag. Always attempt recovery, even after a partial shutdown.
            uint restart;
            try { status = RmShutdown(session, 0x10, 0); }
            finally { restart = RmRestart(session, 0, 0); }
            if (status != 0) return status == 5 ? AccessDenied : Failed;
            if (restart == 5) return AccessDenied;
            for (int attempt = 0; attempt < 50; attempt++)
            {
                var pid = ShellPid();
                if (pid != 0 && pid != id.ProcessId) return Restarted;
                Thread.Sleep(100);
            }
            return Failed;
        }
        finally { RmEndSession(session); }
    }

    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint RmStartSession(out uint session, uint flags, StringBuilder key);
    [DllImport("rstrtmgr.dll")]
    private static extern uint RmRegisterResources(uint session, uint fileCount, nint files,
        uint processCount, ref UniqueProcess process, uint serviceCount, nint services);
    [DllImport("rstrtmgr.dll")]
    private static extern uint RmGetList(uint session, out uint needed, ref uint count,
        [In, Out] Application[] applications, out uint reboot);
    [DllImport("rstrtmgr.dll")]
    private static extern uint RmShutdown(uint session, uint flags, nint progress);
    [DllImport("rstrtmgr.dll")]
    private static extern uint RmRestart(uint session, uint flags, nint progress);
    [DllImport("rstrtmgr.dll")]
    private static extern uint RmEndSession(uint session);
}
