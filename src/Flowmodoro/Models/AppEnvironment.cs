using System;
using System.IO;

namespace Flowmodoro.Models;

public static class AppEnvironment
{
    private const string BaseAppGuid = "Flowmodoro-Native-Wpf-App";
    private const string BaseWakeEvent = "Flowmodoro-Wake-Event";
    private const string BaseCloseEvent = "Flowmodoro-Close-Event";
    private const string SuffixId = "34ee8457";

    public static string ProfileName { get; private set; } = "live";
    public static bool IsCustomProfile => !ProfileName.Equals("live", StringComparison.OrdinalIgnoreCase);

    public static string MutexName => IsCustomProfile
        ? $"{BaseAppGuid}-{ProfileName}-{SuffixId}"
        : $"{BaseAppGuid}-{SuffixId}";

    public static string WakeEventName => IsCustomProfile
        ? $"{BaseWakeEvent}-{ProfileName}-{SuffixId}"
        : $"{BaseWakeEvent}-{SuffixId}";

    public static string CloseEventName => IsCustomProfile
        ? $"{BaseCloseEvent}-{ProfileName}-{SuffixId}"
        : $"{BaseCloseEvent}-{SuffixId}";

    public static string DataDirectory { get; private set; } = string.Empty;

    static AppEnvironment()
    {
        ResetToDefaults();
    }

    public static void ResetToDefaults()
    {
        ProfileName = "live";
        DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Flowmodoro"
        );
    }

    public static void Initialize(string[] args)
    {
        ResetToDefaults();

        string? specifiedProfile = Environment.GetEnvironmentVariable("FLOWMODORO_PROFILE");
        string? customDataDir = Environment.GetEnvironmentVariable("FLOWMODORO_DATA_DIR");

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];

            if ((arg.Equals("--profile", StringComparison.OrdinalIgnoreCase) ||
                 arg.Equals("-p", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < args.Length)
            {
                specifiedProfile = args[++i];
            }
            else if (arg.Equals("--data-dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                customDataDir = args[++i];
            }
        }

        if (!string.IsNullOrWhiteSpace(specifiedProfile))
        {
            ProfileName = specifiedProfile.Trim().ToLowerInvariant();
        }

        if (!string.IsNullOrWhiteSpace(customDataDir))
        {
            DataDirectory = customDataDir;
        }
        else if (IsCustomProfile)
        {
            DataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Flowmodoro",
                "Profiles",
                ProfileName
            );
        }
        else
        {
            DataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Flowmodoro"
            );
        }
    }
}
