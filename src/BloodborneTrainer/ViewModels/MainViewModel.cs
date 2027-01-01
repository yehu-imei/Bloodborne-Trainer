using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Media;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using BloodborneTrainer.Localization;
using BloodborneTrainer.Native;
using BloodborneTrainer.Services;

namespace BloodborneTrainer.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly BloodborneTrainerService _service = new();
    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _footerBannerTimer;
    private GlobalHotkeyManager? _hotkeyManager;
    private TrainerLanguage _language = TrainerLanguage.Simplified;
    private string? _transientFooterMessage;

    private string _processNameDisplay = "bb-probe.exe";
    private string _pidDisplay = "--";
    private string _gameVersionDisplay = "CUSA03173 (v1.09)";
    private string _launcherDisplay = "Lantern Engine";
    private string _statusDisplay = "";
    private string _characterDisplay = "-";
    private string _levelDisplay = "-";
    private string _hpDisplay = "-";
    private string _staminaDisplay = "-";
    private string _echoesDisplay = "-";
    private string _insightDisplay = "-";
    private string _updateStatusDisplay = "";
    private string _updateActionUrl = UpdateCheckerService.ReleasesPageUrl;
    private bool _isAttached;
    private bool _hotkeysEnabled = true;
    private bool _isCheckingUpdate;
    private int _envRefreshCounter;
    private int _disposed;

    public ObservableCollection<TrainerItemViewModel> LeftItems { get; } = new();
    public ObservableCollection<TrainerItemViewModel> RightItems { get; } = new();
    public ICommand CheckUpdateCommand { get; }
    public ICommand OpenAuthorProfileCommand { get; }

    public TrainerLanguage CurrentLanguage
    {
        get => _language;
        set
        {
            if (_language != value)
            {
                _language = value;
                RefreshLocalizedText();
            }
        }
    }

    public bool IsSimplified
    {
        get => _language == TrainerLanguage.Simplified;
        set { if (value) CurrentLanguage = TrainerLanguage.Simplified; }
    }

    public bool IsTraditional
    {
        get => _language == TrainerLanguage.Traditional;
        set { if (value) CurrentLanguage = TrainerLanguage.Traditional; }
    }

    public bool IsEnglish
    {
        get => _language == TrainerLanguage.English;
        set { if (value) CurrentLanguage = TrainerLanguage.English; }
    }

    public string TitleText => L("Title");
    public string SubtitleText => L("Subtitle");
    public string StatusLabelText => L("StatusLabel");
    public string ProcessLabelText => L("ProcessLabel");
    public string PidLabelText => L("PidLabel");
    public string GameVerLabelText => L("GameVerLabel");
    public string LauncherLabelText => L("LauncherLabel");
    public string TrainerVerLabelText => L("TrainerVerLabel");
    public string TrainerVerValueText => UpdateCheckerService.TrainerBuildVersion;
    public string AuthorLabelText => L("AuthorLabel");
    public string AuthorNameText => UpdateCheckerService.AuthorName;
    public string AuthorProfileUrl => UpdateCheckerService.AuthorProfileUrl;
    public string CheckUpdateBtnText => L("CheckUpdateBtn");
    public string TelemetryHeaderText => L("TelemetryHeader");
    public string CharNameLabel => L("CharName");
    public string LevelLabel => L("Level");
    public string HpLabel => L("Hp");
    public string StaminaLabel => L("Stamina");
    public string EchoesLabel => L("Echoes");
    public string InsightLabel => L("Insight");
    public string HeaderHotkeyText => L("HeaderHotkey");
    public string HeaderFeatureText => L("HeaderFeature");
    public string FooterNoteText => string.IsNullOrEmpty(_transientFooterMessage) ? L("FooterNote") : _transientFooterMessage;
    public string HotkeyStatusText => _hotkeysEnabled ? L("HotkeysOn") : L("HotkeysOff");

    public string ProcessNameDisplay { get => _processNameDisplay; private set { _processNameDisplay = value; OnPropertyChanged(); } }
    public string PidDisplay { get => _pidDisplay; private set { _pidDisplay = value; OnPropertyChanged(); } }
    public string GameVersionDisplay { get => _gameVersionDisplay; private set { _gameVersionDisplay = value; OnPropertyChanged(); } }
    public string LauncherDisplay { get => _launcherDisplay; private set { _launcherDisplay = value; OnPropertyChanged(); } }
    public string StatusDisplay { get => _statusDisplay; private set { _statusDisplay = value; OnPropertyChanged(); } }
    public string CharacterDisplay { get => _characterDisplay; private set { _characterDisplay = value; OnPropertyChanged(); } }
    public string LevelDisplay { get => _levelDisplay; private set { _levelDisplay = value; OnPropertyChanged(); } }
    public string HpDisplay { get => _hpDisplay; private set { _hpDisplay = value; OnPropertyChanged(); } }
    public string StaminaDisplay { get => _staminaDisplay; private set { _staminaDisplay = value; OnPropertyChanged(); } }
    public string EchoesDisplay { get => _echoesDisplay; private set { _echoesDisplay = value; OnPropertyChanged(); } }
    public string InsightDisplay { get => _insightDisplay; private set { _insightDisplay = value; OnPropertyChanged(); } }
    public string UpdateStatusDisplay { get => _updateStatusDisplay; private set { _updateStatusDisplay = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasUpdateStatus)); } }
    public bool HasUpdateStatus => !string.IsNullOrEmpty(_updateStatusDisplay);
    public bool IsAttached { get => _isAttached; private set { _isAttached = value; OnPropertyChanged(); } }
    public bool HotkeysEnabled { get => _hotkeysEnabled; private set { _hotkeysEnabled = value; OnPropertyChanged(); OnPropertyChanged(nameof(HotkeyStatusText)); } }

    public MainViewModel()
    {
        CheckUpdateCommand = new RelayCommand(_ => _ = CheckForUpdateAsync());
        OpenAuthorProfileCommand = new RelayCommand(_ => UpdateCheckerService.OpenUrl(UpdateCheckerService.AuthorProfileUrl));
        BuildTrainerItems();
        RefreshLocalizedText();
        RefreshEnvironmentMetadata();

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _pollTimer.Tick += (_, _) => UpdateTelemetry();
        _pollTimer.Start();

        _footerBannerTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _footerBannerTimer.Tick += (_, _) =>
        {
            _footerBannerTimer.Stop();
            _transientFooterMessage = null;
            OnPropertyChanged(nameof(FooterNoteText));
        };

        UpdateTelemetry();
    }

    private void ShowFooterStatus(string message, bool autoClear = true)
    {
        void Apply()
        {
            _transientFooterMessage = message;
            OnPropertyChanged(nameof(FooterNoteText));
            _footerBannerTimer.Stop();
            if (autoClear)
                _footerBannerTimer.Start();
        }

        if (_pollTimer.Dispatcher.CheckAccess())
            Apply();
        else
            _pollTimer.Dispatcher.BeginInvoke(Apply);
    }

    private void PlaySuccessFeedback()
    {
        try
        {
            SystemSounds.Asterisk.Play();
        }
        catch
        {
            // Ignore audio device absence
        }
    }

    private async Task RunQuickSaveAsync()
    {
        ShowFooterStatus(L("QS_Saving"), autoClear: false);
        QuickSaveLoadOutcome outcome = await _service.QuickSaveAsync();
        switch (outcome)
        {
            case QuickSaveLoadOutcome.SuccessSaved:
                ShowFooterStatus(string.Format(L("QS_Saved"), DateTime.Now.ToString("HH:mm:ss")));
                PlaySuccessFeedback();
                break;
            case QuickSaveLoadOutcome.Busy:
                ShowFooterStatus(L("QL_Busy"));
                break;
            case QuickSaveLoadOutcome.SaveNotAllowedNow:
                ShowFooterStatus(L("QS_NotAllowed"));
                PlayFeedback(false);
                break;
            case QuickSaveLoadOutcome.SaveDirNotFound:
                ShowFooterStatus(L("QS_NoSaveDir"));
                PlayFeedback(false);
                break;
            case QuickSaveLoadOutcome.SaveTimedOut:
                ShowFooterStatus(L("QS_Timeout"));
                PlayFeedback(false);
                break;
            default:
                ShowFooterStatus(L("QS_IoFailed"));
                PlayFeedback(false);
                break;
        }
    }

    private async Task RunQuickLoadAsync()
    {
        QuickSaveLoadOutcome outcome = await _service.QuickLoadAsync(
            onReturningToTitle: () => ShowFooterStatus(L("QL_Returning"), autoClear: false));
        HandleLoadOutcome(outcome);
    }

    private async Task RunUndoQuickLoadAsync()
    {
        QuickSaveLoadOutcome outcome = await _service.UndoQuickLoadAsync(
            onReturningToTitle: () => ShowFooterStatus(L("QL_Returning"), autoClear: false));
        HandleLoadOutcome(outcome);
    }

    private void HandleLoadOutcome(QuickSaveLoadOutcome outcome)
    {
        switch (outcome)
        {
            case QuickSaveLoadOutcome.SuccessLoadedAtTitle:
                ShowFooterStatus(L("QL_LoadedTitle"));
                PlaySuccessFeedback();
                break;
            case QuickSaveLoadOutcome.SuccessLoadedReturnedToTitle:
                ShowFooterStatus(L("QL_LoadedReturned"));
                PlaySuccessFeedback();
                break;
            case QuickSaveLoadOutcome.SuccessUndoAtTitle:
                ShowFooterStatus(L("QL_UndoTitle"));
                PlaySuccessFeedback();
                break;
            case QuickSaveLoadOutcome.SuccessUndoReturnedToTitle:
                ShowFooterStatus(L("QL_UndoReturned"));
                PlaySuccessFeedback();
                break;
            case QuickSaveLoadOutcome.Busy:
                ShowFooterStatus(L("QL_Busy"));
                break;
            case QuickSaveLoadOutcome.NoQuickSaveFound:
                ShowFooterStatus(L("QL_NoBackup"));
                PlayFeedback(false);
                break;
            case QuickSaveLoadOutcome.NoUndoSaveFound:
                ShowFooterStatus(L("QL_NoUndo"));
                PlayFeedback(false);
                break;
            case QuickSaveLoadOutcome.SaveDirNotFound:
                ShowFooterStatus(L("QS_NoSaveDir"));
                PlayFeedback(false);
                break;
            case QuickSaveLoadOutcome.ReturnToTitleTimedOut:
                ShowFooterStatus(L("QL_ReturnTimeout"));
                PlayFeedback(false);
                break;
            default:
                ShowFooterStatus(L("QS_IoFailed"));
                PlayFeedback(false);
                break;
        }
        UpdateTelemetry();
    }

    private string L(string key) => TrainerStrings.Get(key, _language);

    private void PlayFeedback(bool ok)
    {
        try
        {
            if (!ok) SystemSounds.Hand.Play();
        }
        catch
        {
            // Ignore audio device absence
        }
    }

    private void RefreshEnvironmentMetadata()
    {
        RuntimeEnvironmentInfo info = RuntimeEnvironmentDetector.Detect(_service.CurrentProcessPath);
        GameVersionDisplay = info.GameDisplay;
        LauncherDisplay = info.LauncherDisplay;
    }

    private async Task CheckForUpdateAsync()
    {
        if (_isCheckingUpdate)
        {
            UpdateCheckerService.OpenUrl(_updateActionUrl);
            return;
        }

        _isCheckingUpdate = true;
        _updateActionUrl = UpdateCheckerService.ReleasesPageUrl;
        UpdateStatusDisplay = L("UpdateChecking");

        try
        {
            UpdateCheckResult res = await UpdateCheckerService.CheckForUpdatesAsync();
            _updateActionUrl = res.ReleaseUrl;

            switch (res.Outcome)
            {
                case UpdateCheckOutcome.UpToDate:
                    UpdateStatusDisplay = string.Format(L("UpdateLatest"), res.LatestTag);
                    break;
                case UpdateCheckOutcome.UpdateAvailable:
                    UpdateStatusDisplay = string.Format(L("UpdateAvailable"), res.LatestTag);
                    UpdateCheckerService.OpenUrl(res.ReleaseUrl);
                    break;
                case UpdateCheckOutcome.NoReleaseFound:
                    UpdateStatusDisplay = L("UpdateNoRelease");
                    break;
                default:
                    UpdateStatusDisplay = L("UpdateFailed");
                    break;
            }
        }
        finally
        {
            _isCheckingUpdate = false;
        }
    }

    private void BuildTrainerItems()
    {
        // Left Column (19 options)
        LeftItems.Add(new TrainerItemViewModel { Id = "GodMode", HotkeyKey = "HK_Num1", LabelKey = "F_GodMode", TooltipKey = "Tip_GodMode", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetGodModeNoHit(vm.IsEnabled)) });
        LeftItems.Add(new TrainerItemViewModel { Id = "InfHealth", HotkeyKey = "HK_Num2", LabelKey = "F_InfHealth", TooltipKey = "Tip_InfHealth", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetInfiniteHealth(vm.IsEnabled)) });
        LeftItems.Add(new TrainerItemViewModel { Id = "InfStamina", HotkeyKey = "HK_Num3", LabelKey = "F_InfStamina", TooltipKey = "Tip_InfStamina", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetInfStamina(vm.IsEnabled)) });
        LeftItems.Add(new TrainerItemViewModel { Id = "InfBullets", HotkeyKey = "HK_Num4", LabelKey = "F_InfBullets", TooltipKey = "Tip_InfBullets", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetInfBullets(vm.IsEnabled)) });
        LeftItems.Add(new TrainerItemViewModel { Id = "InfItems", HotkeyKey = "HK_Num5", LabelKey = "F_InfItems", TooltipKey = "Tip_InfItems", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetInfItems(vm.IsEnabled)) });
        LeftItems.Add(new TrainerItemViewModel { Id = "NoRally", HotkeyKey = "HK_Num6", LabelKey = "F_NoRally", TooltipKey = "Tip_NoRally", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetNoRallyDecay(vm.IsEnabled)) });
        LeftItems.Add(new TrainerItemViewModel { Id = "KeepEchoes", HotkeyKey = "HK_Num7", LabelKey = "F_KeepEchoes", TooltipKey = "Tip_KeepEchoes", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetKeepEchoesOnDeath(vm.IsEnabled)) });
        LeftItems.Add(new TrainerItemViewModel { Id = "InfEchoes", HotkeyKey = "HK_Num8", LabelKey = "F_InfEchoes", TooltipKey = "Tip_InfEchoes", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetInfBloodEchoes(vm.IsEnabled)) });
        LeftItems.Add(new TrainerItemViewModel { Id = "MaxDrop", HotkeyKey = "HK_Num9", LabelKey = "F_MaxDrop", TooltipKey = "Tip_MaxDrop", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetMaxDropRate(vm.IsEnabled)) });
        LeftItems.Add(new TrainerItemViewModel { Id = "OneHitKill", HotkeyKey = "HK_Num0", LabelKey = "F_OneHitKill", TooltipKey = "Tip_OneHitKill", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetOneHitKill(vm.IsEnabled)) });

        LeftItems.Add(new TrainerItemViewModel
        {
            Id = "FreezeInsight", HotkeyKey = "HK_NumDot", LabelKey = "F_FreezeInsight", TooltipKey = "Tip_FreezeInsight", Kind = TrainerControlKind.Toggle,
            OnChanged = vm => PlayFeedback(_service.SetFreezeInsight(vm.IsEnabled))
        });
        LeftItems.Add(new TrainerItemViewModel
        {
            Id = "DmgMult", HotkeyKey = "HK_NumPlus", LabelKey = "F_DmgMult", TooltipKey = "Tip_DmgMult", Kind = TrainerControlKind.ToggleWithFloatStepper, InputValueText = "2.0", FloatStep = 0.5f, MinFloatValue = 0.5f, MaxFloatValue = 100.0f,
            OnChanged = vm =>
            {
                float m = float.TryParse(vm.InputValueText, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 2.0f;
                PlayFeedback(_service.SetDamageMultiplier(vm.IsEnabled, m));
            }
        });
        LeftItems.Add(new TrainerItemViewModel
        {
            Id = "EchoesMult", HotkeyKey = "HK_NumMinus", LabelKey = "F_EchoesMult", TooltipKey = "Tip_EchoesMult", Kind = TrainerControlKind.ToggleWithFloatStepper, InputValueText = "2.0", FloatStep = 0.5f, MinFloatValue = 0.5f, MaxFloatValue = 100.0f,
            OnChanged = vm =>
            {
                float m = float.TryParse(vm.InputValueText, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 2.0f;
                PlayFeedback(_service.SetEchoesMultiplier(vm.IsEnabled, m));
            }
        });

        LeftItems.Add(new TrainerItemViewModel
        {
            Id = "PlayerSpeed", HotkeyKey = "HK_PageUp", LabelKey = "F_PlayerSpeed", TooltipKey = "Tip_PlayerSpeed", Kind = TrainerControlKind.ToggleWithFloatStepper, InputValueText = "1.5", FloatStep = 0.5f, MinFloatValue = 0.5f, MaxFloatValue = 20.0f, HasSpacingAbove = true,
            OnChanged = vm =>
            {
                float m = float.TryParse(vm.InputValueText, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 1.5f;
                PlayFeedback(_service.SetPlayerSpeed(vm.IsEnabled, m));
            }
        });
        LeftItems.Add(new TrainerItemViewModel
        {
            Id = "MoveSpeed", HotkeyKey = "HK_End", LabelKey = "F_MoveSpeed", TooltipKey = "Tip_MoveSpeed", Kind = TrainerControlKind.ToggleWithFloatStepper, InputValueText = "1.5", FloatStep = 0.5f, MinFloatValue = 0.5f, MaxFloatValue = 20.0f,
            OnChanged = vm =>
            {
                float m = float.TryParse(vm.InputValueText, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 1.5f;
                PlayFeedback(_service.SetMoveSpeed(vm.IsEnabled, m));
            }
        });
        LeftItems.Add(new TrainerItemViewModel
        {
            Id = "GameSpeed", HotkeyKey = "HK_PageDown", LabelKey = "F_GameSpeed", TooltipKey = "Tip_GameSpeed", Kind = TrainerControlKind.ToggleWithFloatStepper, InputValueText = "2.0", FloatStep = 0.5f, MinFloatValue = 0.5f, MaxFloatValue = 20.0f,
            OnChanged = vm =>
            {
                float m = float.TryParse(vm.InputValueText, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 2.0f;
                PlayFeedback(_service.SetGameSpeed(vm.IsEnabled, m));
            }
        });

        LeftItems.Add(new TrainerItemViewModel { Id = "SavePos", HotkeyKey = "HK_F1", LabelKey = "F_SavePos", TooltipKey = "Tip_SavePos", Kind = TrainerControlKind.Action, HasSpacingAbove = true, OnChanged = _ => PlayFeedback(_service.SavePosition()) });
        LeftItems.Add(new TrainerItemViewModel { Id = "Teleport", HotkeyKey = "HK_F2", LabelKey = "F_Teleport", TooltipKey = "Tip_Teleport", Kind = TrainerControlKind.Action, OnChanged = _ => PlayFeedback(_service.TeleportToSaved()) });
        LeftItems.Add(new TrainerItemViewModel { Id = "UndoTp", HotkeyKey = "HK_F3", LabelKey = "F_UndoTp", TooltipKey = "Tip_UndoTp", Kind = TrainerControlKind.Action, OnChanged = _ => PlayFeedback(_service.UndoTeleport()) });

        // Right Column (16 options)
        RightItems.Add(new TrainerItemViewModel { Id = "AddVit", HotkeyKey = "HK_Ctrl1", LabelKey = "F_AddVit", TooltipKey = "Tip_Stat", Kind = TrainerControlKind.Action, OnChanged = _ => { PlayFeedback(_service.AddAttribute(BloodborneAddresses.PgdVitality, 5)); UpdateTelemetry(); } });
        RightItems.Add(new TrainerItemViewModel { Id = "AddEnd", HotkeyKey = "HK_Ctrl2", LabelKey = "F_AddEnd", TooltipKey = "Tip_Stat", Kind = TrainerControlKind.Action, OnChanged = _ => { PlayFeedback(_service.AddAttribute(BloodborneAddresses.PgdEndurance, 5)); UpdateTelemetry(); } });
        RightItems.Add(new TrainerItemViewModel { Id = "AddStr", HotkeyKey = "HK_Ctrl3", LabelKey = "F_AddStr", TooltipKey = "Tip_Stat", Kind = TrainerControlKind.Action, OnChanged = _ => { PlayFeedback(_service.AddAttribute(BloodborneAddresses.PgdStrength, 5)); UpdateTelemetry(); } });
        RightItems.Add(new TrainerItemViewModel { Id = "AddSkl", HotkeyKey = "HK_Ctrl4", LabelKey = "F_AddSkl", TooltipKey = "Tip_Stat", Kind = TrainerControlKind.Action, OnChanged = _ => { PlayFeedback(_service.AddAttribute(BloodborneAddresses.PgdSkill, 5)); UpdateTelemetry(); } });
        RightItems.Add(new TrainerItemViewModel { Id = "AddBlt", HotkeyKey = "HK_Ctrl5", LabelKey = "F_AddBlt", TooltipKey = "Tip_Stat", Kind = TrainerControlKind.Action, OnChanged = _ => { PlayFeedback(_service.AddAttribute(BloodborneAddresses.PgdBloodtinge, 5)); UpdateTelemetry(); } });
        RightItems.Add(new TrainerItemViewModel { Id = "AddArc", HotkeyKey = "HK_Ctrl6", LabelKey = "F_AddArc", TooltipKey = "Tip_Stat", Kind = TrainerControlKind.Action, OnChanged = _ => { PlayFeedback(_service.AddAttribute(BloodborneAddresses.PgdArcane, 5)); UpdateTelemetry(); } });

        RightItems.Add(new TrainerItemViewModel
        {
            Id = "AddInsight", HotkeyKey = "HK_Ctrl7", LabelKey = "F_AddInsight", TooltipKey = "Tip_AddInsight", Kind = TrainerControlKind.ActionWithIntInput, InputValueText = "10", HasSpacingAbove = true,
            OnChanged = vm =>
            {
                int val = int.TryParse(vm.InputValueText, out int v) ? v : 10;
                PlayFeedback(_service.AddInsight(val));
                UpdateTelemetry();
            }
        });
        RightItems.Add(new TrainerItemViewModel
        {
            Id = "AddEchoes", HotkeyKey = "HK_Ctrl8", LabelKey = "F_AddEchoes", TooltipKey = "Tip_AddEchoes", Kind = TrainerControlKind.ActionWithIntInput, InputValueText = "50000",
            OnChanged = vm =>
            {
                int val = int.TryParse(vm.InputValueText, out int v) ? v : 50000;
                PlayFeedback(_service.AddBloodEchoes(val));
                UpdateTelemetry();
            }
        });
        RightItems.Add(new TrainerItemViewModel { Id = "HealNow", HotkeyKey = "HK_Ctrl9", LabelKey = "F_HealNow", TooltipKey = "Tip_HealNow", Kind = TrainerControlKind.Action, OnChanged = _ => { PlayFeedback(_service.RestoreHealthAndStamina()); UpdateTelemetry(); } });

        RightItems.Add(new TrainerItemViewModel { Id = "Stealth", HotkeyKey = "HK_Alt1", LabelKey = "F_Stealth", TooltipKey = "Tip_Stealth", Kind = TrainerControlKind.Toggle, HasSpacingAbove = true, OnChanged = vm => PlayFeedback(_service.SetStealth(vm.IsEnabled)) });
        RightItems.Add(new TrainerItemViewModel { Id = "Silent", HotkeyKey = "HK_Alt2", LabelKey = "F_Silent", TooltipKey = "Tip_Silent", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetSilent(vm.IsEnabled)) });
        RightItems.Add(new TrainerItemViewModel { Id = "NoAttack", HotkeyKey = "HK_Alt3", LabelKey = "F_NoAttack", TooltipKey = "Tip_NoAttack", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetNoEnemyAttack(vm.IsEnabled)) });
        RightItems.Add(new TrainerItemViewModel { Id = "FreezeAi", HotkeyKey = "HK_Alt4", LabelKey = "F_FreezeAi", TooltipKey = "Tip_FreezeAi", Kind = TrainerControlKind.Toggle, OnChanged = vm => PlayFeedback(_service.SetFreezeEnemyAi(vm.IsEnabled)) });

        RightItems.Add(new TrainerItemViewModel { Id = "QuickSave", HotkeyKey = "HK_F4", LabelKey = "F_QuickSave", TooltipKey = "Tip_QuickSave", Kind = TrainerControlKind.Action, HasSpacingAbove = true, OnChanged = vm => { _ = RunQuickSaveAsync(); } });
        RightItems.Add(new TrainerItemViewModel { Id = "QuickLoad", HotkeyKey = "HK_F5", LabelKey = "F_QuickLoad", TooltipKey = "Tip_QuickLoad", Kind = TrainerControlKind.Action, OnChanged = vm => { _ = RunQuickLoadAsync(); } });
        RightItems.Add(new TrainerItemViewModel { Id = "UndoQuickLoad", HotkeyKey = "HK_F6", LabelKey = "F_UndoQuickLoad", TooltipKey = "Tip_UndoQuickLoad", Kind = TrainerControlKind.Action, OnChanged = vm => { _ = RunUndoQuickLoadAsync(); } });
    }

    public void RegisterHotkeys(IntPtr hwnd)
    {
        _hotkeyManager?.Dispose();
        _hotkeyManager = new GlobalHotkeyManager(hwnd);
        _hotkeyManager.RegisterMasterToggle(() => HotkeysEnabled = _hotkeyManager.ToggleFeatureHotkeys());

        TrainerItemViewModel ById(string id)
        {
            foreach (var x in LeftItems) if (x.Id == id) return x;
            foreach (var x in RightItems) if (x.Id == id) return x;
            throw new InvalidOperationException(id);
        }

        const uint NONE = GlobalHotkeyManager.MOD_NONE;
        const uint ALT = GlobalHotkeyManager.MOD_ALT;
        const uint CTRL = GlobalHotkeyManager.MOD_CONTROL;

        // Numpad 0..9 = 0x60..0x69, Add = 0x6B, Subtract = 0x6D, Decimal = 0x6E
        // PageUp = 0x21, PageDown = 0x22, End = 0x23, F1..F3 = 0x70..0x72
        _hotkeyManager.AddFeatureHotkey(NONE, 0x61, () => ById("GodMode").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x62, () => ById("InfHealth").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x63, () => ById("InfStamina").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x64, () => ById("InfBullets").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x65, () => ById("InfItems").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x66, () => ById("NoRally").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x67, () => ById("KeepEchoes").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x68, () => ById("InfEchoes").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x69, () => ById("MaxDrop").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x60, () => ById("OneHitKill").TriggerFromHotkey());

        _hotkeyManager.AddFeatureHotkey(NONE, 0x6E, () => ById("FreezeInsight").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x6B, () => ById("DmgMult").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x6D, () => ById("EchoesMult").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x21, () => ById("PlayerSpeed").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x23, () => ById("MoveSpeed").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x22, () => ById("GameSpeed").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x70, () => ById("SavePos").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x71, () => ById("Teleport").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x72, () => ById("UndoTp").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x73, () => ById("QuickSave").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x74, () => ById("QuickLoad").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(NONE, 0x75, () => ById("UndoQuickLoad").TriggerFromHotkey());

        _hotkeyManager.AddFeatureHotkey(CTRL, 0x61, () => ById("AddVit").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(CTRL, 0x62, () => ById("AddEnd").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(CTRL, 0x63, () => ById("AddStr").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(CTRL, 0x64, () => ById("AddSkl").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(CTRL, 0x65, () => ById("AddBlt").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(CTRL, 0x66, () => ById("AddArc").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(CTRL, 0x67, () => ById("AddInsight").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(CTRL, 0x68, () => ById("AddEchoes").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(CTRL, 0x69, () => ById("HealNow").TriggerFromHotkey());

        _hotkeyManager.AddFeatureHotkey(ALT, 0x61, () => ById("Stealth").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(ALT, 0x62, () => ById("Silent").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(ALT, 0x63, () => ById("NoAttack").TriggerFromHotkey());
        _hotkeyManager.AddFeatureHotkey(ALT, 0x64, () => ById("FreezeAi").TriggerFromHotkey());
    }

    private void UpdateTelemetry()
    {
        bool prevAttached = IsAttached;
        PlayerTelemetry t = _service.PollTelemetry();
        IsAttached = t.IsAttached;
        ProcessNameDisplay = string.IsNullOrEmpty(t.ProcessName) ? "bb-probe.exe" : t.ProcessName;
        PidDisplay = t.IsAttached ? t.ProcessId.ToString() : "--";

        if (prevAttached != t.IsAttached || (++_envRefreshCounter % 15 == 0))
            RefreshEnvironmentMetadata();

        if (!t.IsAttached)
        {
            StatusDisplay = L("StatusWaiting");
            CharacterDisplay = "-";
            LevelDisplay = "-";
            HpDisplay = "-";
            StaminaDisplay = "-";
            EchoesDisplay = "-";
            InsightDisplay = "-";
            return;
        }

        if (!t.InGame)
        {
            StatusDisplay = L("StatusMenu");
            CharacterDisplay = "-";
            LevelDisplay = "-";
            HpDisplay = "-";
            StaminaDisplay = "-";
            EchoesDisplay = "-";
            InsightDisplay = "-";
            return;
        }

        StatusDisplay = L("StatusInGame");
        CharacterDisplay = t.CharacterName;
        LevelDisplay = t.Level.ToString();
        HpDisplay = $"{t.Hp} / {t.MaxHp}";
        StaminaDisplay = $"{t.Stamina} / {t.MaxStamina}";
        EchoesDisplay = t.BloodEchoes.ToString("N0");
        InsightDisplay = t.Insight.ToString();
    }

    private void RefreshLocalizedText()
    {
        foreach (var item in LeftItems)
        {
            item.HotkeyText = L(item.HotkeyKey);
            item.LabelText = L(item.LabelKey);
            item.TooltipText = item.TooltipKey != null ? L(item.TooltipKey) : string.Empty;
        }
        foreach (var item in RightItems)
        {
            item.HotkeyText = L(item.HotkeyKey);
            item.LabelText = L(item.LabelKey);
            item.TooltipText = item.TooltipKey != null ? L(item.TooltipKey) : string.Empty;
        }

        OnPropertyChanged(nameof(IsSimplified));
        OnPropertyChanged(nameof(IsTraditional));
        OnPropertyChanged(nameof(IsEnglish));
        OnPropertyChanged(nameof(TitleText));
        OnPropertyChanged(nameof(SubtitleText));
        OnPropertyChanged(nameof(StatusLabelText));
        OnPropertyChanged(nameof(ProcessLabelText));
        OnPropertyChanged(nameof(PidLabelText));
        OnPropertyChanged(nameof(GameVerLabelText));
        OnPropertyChanged(nameof(LauncherLabelText));
        OnPropertyChanged(nameof(TrainerVerLabelText));
        OnPropertyChanged(nameof(AuthorLabelText));
        OnPropertyChanged(nameof(CheckUpdateBtnText));
        OnPropertyChanged(nameof(TelemetryHeaderText));
        OnPropertyChanged(nameof(CharNameLabel));
        OnPropertyChanged(nameof(LevelLabel));
        OnPropertyChanged(nameof(HpLabel));
        OnPropertyChanged(nameof(StaminaLabel));
        OnPropertyChanged(nameof(EchoesLabel));
        OnPropertyChanged(nameof(InsightLabel));
        OnPropertyChanged(nameof(HeaderHotkeyText));
        OnPropertyChanged(nameof(HeaderFeatureText));
        OnPropertyChanged(nameof(FooterNoteText));
        OnPropertyChanged(nameof(HotkeyStatusText));
        UpdateTelemetry();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        try
        {
            if (_pollTimer.Dispatcher.CheckAccess())
            {
                _pollTimer.Stop();
                _footerBannerTimer.Stop();
            }
            else
            {
                _pollTimer.Dispatcher.BeginInvoke(() =>
                {
                    _pollTimer.Stop();
                    _footerBannerTimer.Stop();
                });
            }
        }
        catch
        {
            // Ignore timer shutdown failure
        }

        try
        {
            if (_pollTimer.Dispatcher.CheckAccess())
                _hotkeyManager?.Dispose();
        }
        catch
        {
            // Never allow hotkey teardown failure to skip memory restoration
        }

        _service.Dispose();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
