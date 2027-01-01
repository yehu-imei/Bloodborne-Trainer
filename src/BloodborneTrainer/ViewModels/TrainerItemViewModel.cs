using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace BloodborneTrainer.ViewModels;

public enum TrainerControlKind
{
    Toggle,
    Action,
    ActionWithIntInput,
    ToggleWithFloatStepper
}

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    public RelayCommand(Action<object?> execute) => _execute = execute;
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _execute(parameter);
}

public sealed class TrainerItemViewModel : INotifyPropertyChanged
{
    private bool _isEnabled;
    private string _hotkeyText = string.Empty;
    private string _labelText = string.Empty;
    private string _tooltipText = string.Empty;
    private string _inputValueText = "50000";
    private float _floatStep = 0.5f;

    public required string Id { get; init; }
    public required string HotkeyKey { get; init; }
    public required string LabelKey { get; init; }
    public string? TooltipKey { get; init; }
    public TrainerControlKind Kind { get; init; }
    public bool HasSpacingAbove { get; init; }
    public Action<TrainerItemViewModel>? OnChanged { get; init; }

    public string HotkeyText
    {
        get => _hotkeyText;
        set { _hotkeyText = value; OnPropertyChanged(); }
    }

    public string LabelText
    {
        get => _labelText;
        set { _labelText = value; OnPropertyChanged(); }
    }

    public string TooltipText
    {
        get => _tooltipText;
        set { _tooltipText = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasTooltip)); }
    }

    public bool HasTooltip => !string.IsNullOrEmpty(_tooltipText);

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (Kind == TrainerControlKind.Action || Kind == TrainerControlKind.ActionWithIntInput)
            {
                OnChanged?.Invoke(this);
                return;
            }
            if (_isEnabled != value)
            {
                _isEnabled = value;
                OnPropertyChanged();
                OnChanged?.Invoke(this);
            }
        }
    }

    public void TriggerFromHotkey()
    {
        if (Kind == TrainerControlKind.Action || Kind == TrainerControlKind.ActionWithIntInput)
            OnChanged?.Invoke(this);
        else
            IsEnabled = !IsEnabled;
    }

    public string InputValueText
    {
        get => _inputValueText;
        set
        {
            if (_inputValueText != value)
            {
                _inputValueText = value;
                OnPropertyChanged();
                if (IsEnabled && Kind == TrainerControlKind.ToggleWithFloatStepper)
                    OnChanged?.Invoke(this);
            }
        }
    }

    public float FloatStep
    {
        get => _floatStep;
        init => _floatStep = value;
    }

    public float MinFloatValue { get; init; } = 0.5f;
    public float MaxFloatValue { get; init; } = 100.0f;

    public ICommand StepDownCommand => new RelayCommand(_ => AdjustFloat(-FloatStep));
    public ICommand StepUpCommand => new RelayCommand(_ => AdjustFloat(+FloatStep));
    public ICommand ClickActionCommand => new RelayCommand(_ => TriggerFromHotkey());

    private void AdjustFloat(float delta)
    {
        if (!float.TryParse(_inputValueText, NumberStyles.Float, CultureInfo.InvariantCulture, out float cur))
            cur = 1.0f;
        int decimals = FloatStep < 0.5f ? 2 : 1;
        float next = Math.Clamp((float)Math.Round(cur + delta, decimals), MinFloatValue, MaxFloatValue);
        InputValueText = decimals == 2
            ? next.ToString("0.0#", CultureInfo.InvariantCulture)
            : next.ToString("0.0", CultureInfo.InvariantCulture);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
