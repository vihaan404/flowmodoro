using System;
using System.Diagnostics;

namespace Flowmodoro.Services;

public static class BrowserLauncher
{
    public static bool LaunchPortal(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "msedge.exe",
                Arguments = $"\"{url.Trim()}\"",
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            try
            {
                // Fallback to default browser if msedge isn't found
                Process.Start(new ProcessStartInfo
                {
                    FileName = url.Trim(),
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public static bool LaunchFullscreenTest(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "msedge.exe",
                Arguments = $"--new-window --start-fullscreen \"{url.Trim()}\"",
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url.Trim(),
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
