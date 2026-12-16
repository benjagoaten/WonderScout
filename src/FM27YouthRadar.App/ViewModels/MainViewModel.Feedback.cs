using FM27YouthRadar.App.Mvvm;
using FM27YouthRadar.App.Services;
using FM27YouthRadar.Core.Localization;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>"Send feedback" (sidebar): a bug, an idea or something else, sent to the developer's Discord.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Hidden when this build has no feedback.json.</summary>
    public bool CanGiveFeedback => FeedbackSender.IsConfigured;

    private bool _isFeedbackOpen;
    public bool IsFeedbackOpen { get => _isFeedbackOpen; set => Set(ref _isFeedbackOpen, value); }

    private FeedbackKind _feedbackKind = FeedbackKind.Bug;
    public bool FeedbackIsBug { get => _feedbackKind == FeedbackKind.Bug; set { if (value) SetKind(FeedbackKind.Bug); } }
    public bool FeedbackIsIdea { get => _feedbackKind == FeedbackKind.Idea; set { if (value) SetKind(FeedbackKind.Idea); } }
    public bool FeedbackIsOther { get => _feedbackKind == FeedbackKind.Other; set { if (value) SetKind(FeedbackKind.Other); } }
    private void SetKind(FeedbackKind k)
    {
        _feedbackKind = k;
        OnPropertyChanged(nameof(FeedbackIsBug)); OnPropertyChanged(nameof(FeedbackIsIdea)); OnPropertyChanged(nameof(FeedbackIsOther));
        OnPropertyChanged(nameof(FeedbackHint));
    }

    /// <summary>What to write, for the chosen type.</summary>
    public string FeedbackHint => L.T(_feedbackKind switch
    {
        FeedbackKind.Bug => "Hvad skete der, og hvad gjorde du lige før? Jo mere præcist, jo hurtigere kan det rettes.",
        FeedbackKind.Idea => "Hvad mangler du i appen? Alle idéer er velkomne.",
        _ => "Ros, ris eller noget helt tredje.",
    });

    private string _feedbackText = "";
    public string FeedbackText { get => _feedbackText; set { if (Set(ref _feedbackText, value)) System.Windows.Input.CommandManager.InvalidateRequerySuggested(); } }

    private string _feedbackContact = "";
    public string FeedbackContact { get => _feedbackContact; set => Set(ref _feedbackContact, value); }

    private bool _feedbackAttachLog;
    public bool FeedbackAttachLog { get => _feedbackAttachLog; set => Set(ref _feedbackAttachLog, value); }

    private string _feedbackStatus = "";
    public string FeedbackStatus { get => _feedbackStatus; private set => Set(ref _feedbackStatus, value); }

    private bool _feedbackSending, _feedbackSent;
    public bool FeedbackSent { get => _feedbackSent; private set => Set(ref _feedbackSent, value); }

    private RelayCommand? _openFeedback, _closeFeedback, _sendFeedback;
    public RelayCommand OpenFeedbackCommand => _openFeedback ??= new RelayCommand(() =>
    {
        if (FeedbackSent) { FeedbackText = ""; FeedbackSent = false; }
        FeedbackStatus = "";
        IsFeedbackOpen = true;
    });
    public RelayCommand CloseFeedbackCommand => _closeFeedback ??= new RelayCommand(() => IsFeedbackOpen = false);
    public RelayCommand SendFeedbackCommand => _sendFeedback ??= new RelayCommand(SendFeedbackAsync,
        () => !_feedbackSending && FeedbackText.Trim().Length >= 5);

    private async Task SendFeedbackAsync()
    {
        if (FeedbackSender.WaitSeconds > 0)
        {
            FeedbackStatus = L.F("Vent {0} sekunder, før du sender igen.", FeedbackSender.WaitSeconds);
            return;
        }
        _feedbackSending = true;
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        FeedbackStatus = L.T("Sender …");
        bool ok = await FeedbackSender.SendAsync(_feedbackKind, FeedbackText, FeedbackContact, FeedbackAttachLog,
            AppInfo.Version, _lastOutcome?.Version?.SteamBuildId ?? "?", L.Current.NativeName);
        _feedbackSending = false;
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        if (ok)
        {
            FeedbackSent = true;
            FeedbackStatus = L.T("Tak! Din besked er sendt.");
            await Task.Delay(1600);
            if (FeedbackSent) IsFeedbackOpen = false;
        }
        else FeedbackStatus = L.T("Beskeden kunne ikke sendes. Er du på nettet? Prøv igen om lidt.");
    }
}
