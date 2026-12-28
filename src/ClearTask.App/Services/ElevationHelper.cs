using System.ComponentModel;
using System.Diagnostics;

namespace ClearTask.App.Services;

public enum ElevationRelaunchStatus
{
    Launched,
    CancelledByUser,
    Unavailable,
    Failed
}

public sealed record ElevationRelaunchResult(ElevationRelaunchStatus Status, string? ErrorMessage = null);

public static class ElevationHelper
{
    private const int ErrorCancelled = 1223;

    public static ElevationRelaunchResult TryRelaunchElevated()
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
            return new(ElevationRelaunchStatus.Unavailable, "현재 실행 파일 경로를 확인할 수 없습니다.");

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            };

            Process.Start(startInfo);
            return new(ElevationRelaunchStatus.Launched);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return new(ElevationRelaunchStatus.CancelledByUser);
        }
        catch (Exception ex)
        {
            return new(ElevationRelaunchStatus.Failed, ex.Message);
        }
    }
}
