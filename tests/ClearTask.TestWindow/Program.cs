using System.Runtime.InteropServices;

namespace ClearTask.TestWindow;

// No visible UI, files, network or system actions. A watchdog bounds orphan lifetimes.
internal static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length != 1 || args[0] is not ("normal" or "hung" or "responsive" or "windowless")) return 1;
        using var watchdog = new Timer(_ => Environment.Exit(2), null, 30000, Timeout.Infinite);
        if (args[0] == "windowless")
        {
            Console.WriteLine("ready");
            Thread.Sleep(Timeout.Infinite);
        }
        nint hwnd = CreateWindowExW(0, "STATIC", "ClearTask isolated test", 0,
            0, 0, 10, 10, 0, 0, 0, 0);
        if (hwnd == 0) return 3;
        Console.WriteLine("ready");
        if (args[0] == "hung") Thread.Sleep(Timeout.Infinite);
        var message = Marshal.AllocHGlobal(64);
        try
        {
            while (IsWindow(hwnd) && GetMessageW(message, 0, 0, 0) > 0)
            {
                // Simulate an app waiting for a save decision while still pumping messages.
                if (args[0] == "responsive" && Marshal.ReadInt32(message, IntPtr.Size) == 0x10) continue;
                DispatchMessageW(message);
            }
        }
        finally { Marshal.FreeHGlobal(message); }
        return 0;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint ex, string type, string title, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")]
    private static extern int GetMessageW(nint msg, nint window, uint start, uint end);
    [DllImport("user32.dll")]
    private static extern nint DispatchMessageW(nint msg);
}
