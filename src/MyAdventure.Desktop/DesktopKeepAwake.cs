using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using MyAdventure.Shared.Services;

namespace MyAdventure.Desktop;

public sealed partial class DesktopKeepAwake(ILogger<DesktopKeepAwake> logger) : IKeepAwake, IDisposable
{
    private const uint EsContinuous = 0x8000_0000;
    private const uint EsSystemRequired = 0x0000_0001;

    private readonly Lock _gate = new();
    private Process? _inhibitor;
    private bool _active;
    private bool _disposed;

    public void SetActive(bool active)
    {
        lock (_gate)
        {
            if (_disposed || _active == active) return;
            _active = active;

            try
            {
                if (OperatingSystem.IsWindows())
                {
                    if (SetThreadExecutionState(active ? EsContinuous | EsSystemRequired : EsContinuous) == 0)
                    {
                        logger.LogWarning("Could not change the system sleep state");
                    }
                }
                else if (active)
                {
                    _inhibitor = StartInhibitor();
                    if (_inhibitor is null) logger.LogDebug("No sleep inhibitor available; the system may sleep during auto play");
                }
                else
                {
                    StopInhibitor();
                }
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
            {
                logger.LogWarning(ex, "Could not change the system sleep state");
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (_active && OperatingSystem.IsWindows()) SetThreadExecutionState(EsContinuous);
            _active = false;
            StopInhibitor();
        }
    }

    private static Process? StartInhibitor()
    {
        var pid = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

        ProcessStartInfo? info = null;
        if (OperatingSystem.IsMacOS() && ExecutablePath.Find("caffeinate") is { } caffeinate)
        {
            info = new ProcessStartInfo(caffeinate) { ArgumentList = { "-i", "-w", pid } };
        }
        else if (ExecutablePath.Find("systemd-inhibit") is { } inhibit && ExecutablePath.Find("tail") is { } tail)
        {
            info = new ProcessStartInfo(inhibit)
            {
                ArgumentList =
                {
                    "--what=sleep:idle", "--who=MyAdventure", "--why=Auto play is running", "--mode=block",
                    tail, $"--pid={pid}", "-f", "/dev/null",
                },
            };
        }

        if (info is null) return null;
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        return Process.Start(info);
    }

    private void StopInhibitor()
    {
        if (_inhibitor is not { } process) return;
        _inhibitor = null;

        using (process)
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                logger.LogDebug(ex, "Sleep inhibitor already stopped");
            }
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);
}
