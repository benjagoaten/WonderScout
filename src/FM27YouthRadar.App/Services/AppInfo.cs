using System.Reflection;

namespace FM27YouthRadar.App.Services;

/// <summary>Where the app lives on GitHub, and its version. The one place to change if the repo moves.</summary>
public static class AppInfo
{
    /// <summary>
    /// "owner/repo" on GitHub. Updates (new app versions) and new offsets (after FM patches) come from here.
    /// Empty = both are switched off and the app only uses what it was installed with.
    /// </summary>
    public const string GitHubRepo = "benjagoaten/WonderScout";

    /// <summary>
    /// The Discord application (discord.com/developers) whose name and "logo" image the Discord status shows.
    /// Public id, not a secret. Empty = the Discord status is switched off.
    /// </summary>
    public const string DiscordClientId = "";

    public static bool HasRepo => GitHubRepo.Contains('/');
    public static string RepoUrl => $"https://github.com/{GitHubRepo}";

    /// <summary>The newest offsets file on the main branch (raw text).</summary>
    public static string RemoteOffsetsUrl => $"https://raw.githubusercontent.com/{GitHubRepo}/main/config/offsets.json";

    public static string Version =>
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split('+')[0] ?? "?";
}
