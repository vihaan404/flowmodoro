using System;
using System.IO;
using Microsoft.Win32;

namespace Flowmodoro.Services;

public static class StartupHelper
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryName = "Flowmodoro";

    public static bool IsRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            var val = key?.GetValue(AppRegistryName) as string;
            if (string.IsNullOrWhiteSpace(val)) return false;

            string unquoted = val.Trim().Trim('"');
            return !string.IsNullOrWhiteSpace(unquoted) && File.Exists(unquoted);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetStartup(bool enable, string? customExecutablePath = null)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key == null) return false;

            if (enable)
            {
                string? exePath = customExecutablePath ?? Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath) || exePath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
                {
                    string candidate = Path.Combine(AppContext.BaseDirectory, "Flowmodoro.exe");
                    if (File.Exists(candidate))
                    {
                        exePath = candidate;
                    }
                }

                if (string.IsNullOrWhiteSpace(exePath)) return false;

                key.SetValue(AppRegistryName, $"\"{exePath}\"");
            }
            else
            {
                if (key.GetValue(AppRegistryName) != null)
                {
                    key.DeleteValue(AppRegistryName, throwOnMissingValue: false);
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
