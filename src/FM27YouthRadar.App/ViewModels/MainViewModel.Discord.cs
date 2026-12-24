using FM27YouthRadar.App.Services;
using FM27YouthRadar.Core.Localization;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// Discord status ("Playing WonderScout · Manager for Brøndby IF · Season 2035/36"): updated after every scan,
/// when the club or language changes. Settings can switch it off.
/// </summary>
public sealed partial class MainViewModel
{
    private DiscordPresence? _discord;

    /// <summary>The Settings switch is only shown when this build has a Discord application id.</summary>
    public bool CanUseDiscord => DiscordPresence.IsConfigured;

    public bool DiscordStatus
    {
        get => _settings.DiscordPresence;
        set
        {
            if (_settings.DiscordPresence == value) return;
            _settings.DiscordPresence = value;
            _settings.Save();
            if (_discord != null) _discord.Enabled = value;
            OnPropertyChanged();
        }
    }

    private void HookDiscord()
    {
        if (!DiscordPresence.IsConfigured) return;
        _discord = new DiscordPresence(AppInfo.DiscordClientId) { Enabled = _settings.DiscordPresence };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MyClub) or nameof(GameDateText) or nameof(IsConnected) or "")
                UpdatePresence();
        };
        UpdatePresence();
    }

    private void UpdatePresence()
    {
        if (_discord == null) return;
        string details = _myClub is { } club ? L.F("Manager for {0}", club.Name) : L.T("Scouter i Football Manager 27");
        string state;
        if (IsConnected && _lastResult?.GameDate is DateOnly d)
        {
            int start = d.Month >= 7 ? d.Year : d.Year - 1;   // FM seasons run from July
            state = L.F("Sæson {0}/{1} · {2}", start, (start + 1) % 100, d.ToString(L.T("d. MMMM yyyy"), L.Culture));
        }
        else state = L.T("Venter på FM27");
        _discord.Set(new PresenceInfo(details, state, L.T("Find de største talenter i dit FM27-save, før alle andre gør.")));
    }
}
