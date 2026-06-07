using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows;

namespace GhostBoard
{
    public class KeyboardViewModel : INotifyPropertyChanged
    {
        private bool _isShiftActive;
        private bool _isCtrlActive;
        private bool _isAltActive;
        private bool _isWinActive;
        private bool _isFnActive;
        private string _currentLayout = "TKL"; // Default to TKL layout
        private bool _isSettingsVisible = true; // Default to visible
        private double _opacityValue = 0.85; // Default opacity
        private double _splitGapWidth = 60.0; // Default gap width

        public event PropertyChangedEventHandler? PropertyChanged;

        public KeyboardViewModel()
        {
            KeyCommand = new RelayCommand(ExecuteKey);
            ToggleLayoutCommand = new RelayCommand(ExecuteToggleLayout);
            ToggleSettingsCommand = new RelayCommand(_ => IsSettingsVisible = !IsSettingsVisible);
            CloseCommand = new RelayCommand(_ => Application.Current.Shutdown());
        }

        public ICommand KeyCommand { get; }
        public ICommand ToggleLayoutCommand { get; }
        public ICommand ToggleSettingsCommand { get; }
        public ICommand CloseCommand { get; }

        public bool IsShiftActive
        {
            get => _isShiftActive;
            set
            {
                if (_isShiftActive != value)
                {
                    _isShiftActive = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsCtrlActive
        {
            get => _isCtrlActive;
            set
            {
                if (_isCtrlActive != value)
                {
                    _isCtrlActive = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsAltActive
        {
            get => _isAltActive;
            set
            {
                if (_isAltActive != value)
                {
                    _isAltActive = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsWinActive
        {
            get => _isWinActive;
            set
            {
                if (_isWinActive != value)
                {
                    _isWinActive = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsFnActive
        {
            get => _isFnActive;
            set
            {
                if (_isFnActive != value)
                {
                    _isFnActive = value;
                    OnPropertyChanged();
                    // Let the UI know numbers could have swapped
                    OnPropertyChanged(nameof(IsCapsLockActive));
                }
            }
        }

        public bool IsCapsLockActive => System.Windows.Input.Keyboard.IsKeyToggled(System.Windows.Input.Key.CapsLock);

        public bool IsSettingsVisible
        {
            get => _isSettingsVisible;
            set
            {
                if (_isSettingsVisible != value)
                {
                    _isSettingsVisible = value;
                    OnPropertyChanged();
                }
            }
        }

        public string CurrentLayout
        {
            get => _currentLayout;
            set
            {
                if (_currentLayout != value)
                {
                    _currentLayout = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(Is60PercentLayout));
                    OnPropertyChanged(nameof(IsSplit60Layout));
                    OnPropertyChanged(nameof(IsTklLayout));
                    OnPropertyChanged(nameof(IsStandardOrTklLayout));
                }
            }
        }

        public bool IsTklLayout => CurrentLayout == "TKL";
        public bool Is60PercentLayout => CurrentLayout == "60";
        public bool IsSplit60Layout => CurrentLayout == "Split60";
        public bool IsStandardOrTklLayout => CurrentLayout == "60" || CurrentLayout == "TKL";

        public double OpacityValue
        {
            get => _opacityValue;
            set
            {
                // Constrain between 20% and 100%
                double val = Math.Clamp(value, 0.2, 1.0);
                if (_opacityValue != val)
                {
                    _opacityValue = val;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(EffectiveOpacity));
                }
            }
        }

        private bool _isAdvSettingsOpen;

        public bool IsAdvSettingsOpen
        {
            get => _isAdvSettingsOpen;
            set
            {
                if (_isAdvSettingsOpen != value)
                {
                    _isAdvSettingsOpen = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(EffectiveOpacity));
                }
            }
        }

        private bool _isClipboardOpen;

        public bool IsClipboardOpen
        {
            get => _isClipboardOpen;
            set
            {
                if (_isClipboardOpen != value)
                {
                    _isClipboardOpen = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(EffectiveOpacity));
                }
            }
        }

        public double EffectiveOpacity
        {
            get
            {
                if (IsAdvSettingsOpen || IsClipboardOpen) return 1.0;
                return OpacityValue;
            }
        }

        public double SplitGapWidth
        {
            get => _splitGapWidth;
            set
            {
                double val = Math.Clamp(value, 20.0, 1200.0);
                if (_splitGapWidth != val)
                {
                    _splitGapWidth = val;
                    OnPropertyChanged();
                }
            }
        }

        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private void ExecuteToggleLayout(object? parameter)
        {
            if (parameter is string layoutStr)
            {
                if (layoutStr == "60" || layoutStr == "Split60" || layoutStr == "TKL")
                {
                    CurrentLayout = layoutStr;
                }
            }
        }

        private void ExecuteKey(object? parameter)
        {
            if (parameter is not string paramStr) return;

            if (paramStr.Equals("Fn", StringComparison.OrdinalIgnoreCase))
            {
                IsFnActive = !IsFnActive;
                return;
            }

            if (paramStr.Equals("Settings", StringComparison.OrdinalIgnoreCase) || paramStr.Equals("⚙", StringComparison.OrdinalIgnoreCase))
            {
                IsSettingsVisible = !IsSettingsVisible;
                return;
            }

            string[] parts = paramStr.Split('|');
            if (parts.Length == 0) return;

            // If Fn is active and there's a second keycode part, use it
            string targetCodeStr = (IsFnActive && parts.Length >= 2 && !string.IsNullOrEmpty(parts[1]))
                ? parts[1]
                : parts[0];

            byte vk = ParseByte(targetCodeStr);
            if (vk == 0) return;

            if (IsModifierKey(vk))
            {
                ToggleModifier(vk);
            }
            else
            {
                // Inject the non-modifier key click
                KeyboardSimulator.SendKeyPress(vk);

                // Auto-release modifier keys that were active
                ReleaseModifiers();
            }

            // Always update CapsLock in case it was toggled
            OnPropertyChanged(nameof(IsCapsLockActive));
        }

        private bool IsModifierKey(byte vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0x5B || vk == 0x14;
        }

        private void ToggleModifier(byte vk)
        {
            switch (vk)
            {
                case 0x10: // Shift
                    IsShiftActive = !IsShiftActive;
                    if (IsShiftActive) KeyboardSimulator.SendKeyDown(0x10);
                    else KeyboardSimulator.SendKeyUp(0x10);
                    break;
                case 0x11: // Ctrl
                    IsCtrlActive = !IsCtrlActive;
                    if (IsCtrlActive) KeyboardSimulator.SendKeyDown(0x11);
                    else KeyboardSimulator.SendKeyUp(0x11);
                    break;
                case 0x12: // Alt
                    IsAltActive = !IsAltActive;
                    if (IsAltActive) KeyboardSimulator.SendKeyDown(0x12);
                    else KeyboardSimulator.SendKeyUp(0x12);
                    break;
                case 0x5B: // Win
                    IsWinActive = !IsWinActive;
                    if (IsWinActive) KeyboardSimulator.SendKeyDown(0x5B);
                    else KeyboardSimulator.SendKeyUp(0x5B);
                    break;
                case 0x14: // CapsLock
                    KeyboardSimulator.SendKeyPress(0x14);
                    // System will toggle, wait a frame or query to update UI
                    break;
            }
        }

        private void ReleaseModifiers()
        {
            if (IsShiftActive)
            {
                IsShiftActive = false;
                KeyboardSimulator.SendKeyUp(0x10);
            }
            if (IsCtrlActive)
            {
                IsCtrlActive = false;
                KeyboardSimulator.SendKeyUp(0x11);
            }
            if (IsAltActive)
            {
                IsAltActive = false;
                KeyboardSimulator.SendKeyUp(0x12);
            }
            if (IsWinActive)
            {
                IsWinActive = false;
                KeyboardSimulator.SendKeyUp(0x5B);
            }
        }

        private byte ParseByte(string value)
        {
            try
            {
                if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    return Convert.ToByte(value.Substring(2), 16);
                }
                return Convert.ToByte(value);
            }
            catch
            {
                return 0;
            }
        }

        // --- Custom Styling & Theme Colors ---
        private string _bgColor = "#F9101015";
        private string _borderColor = "#FF00E5FF";
        private string _keyBgColor = "#22FFFFFF";
        private string _keyTextColor = "#FFFFFF";
        private string _accentColor = "#FF00E5FF";

        public string BgColor
        {
            get => _bgColor;
            set
            {
                if (_bgColor != value)
                {
                    _bgColor = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(BgColorBrush));
                }
            }
        }

        public string BorderColor
        {
            get => _borderColor;
            set
            {
                if (_borderColor != value)
                {
                    _borderColor = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(BorderColorBrush));
                    OnPropertyChanged(nameof(BorderColorValue));
                }
            }
        }

        public string KeyBgColor
        {
            get => _keyBgColor;
            set
            {
                if (_keyBgColor != value)
                {
                    _keyBgColor = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(KeyBgColorBrush));
                }
            }
        }

        public string KeyTextColor
        {
            get => _keyTextColor;
            set
            {
                if (_keyTextColor != value)
                {
                    _keyTextColor = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(KeyTextColorBrush));
                }
            }
        }

        public string AccentColor
        {
            get => _accentColor;
            set
            {
                if (_accentColor != value)
                {
                    _accentColor = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(AccentColorBrush));
                    OnPropertyChanged(nameof(AccentColorValue));
                }
            }
        }

        // Brush & Color helper properties for XAML bindings
        public System.Windows.Media.Brush BgColorBrush
        {
            get
            {
                try { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(BgColor)); }
                catch { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F9101015")); }
            }
        }

        public System.Windows.Media.Brush BorderColorBrush
        {
            get
            {
                try { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(BorderColor)); }
                catch { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF00E5FF")); }
            }
        }

        public System.Windows.Media.Brush KeyBgColorBrush
        {
            get
            {
                try { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(KeyBgColor)); }
                catch { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#22FFFFFF")); }
            }
        }

        public System.Windows.Media.Brush KeyTextColorBrush
        {
            get
            {
                try { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(KeyTextColor)); }
                catch { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FFFFFF")); }
            }
        }

        public System.Windows.Media.Brush AccentColorBrush
        {
            get
            {
                try { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(AccentColor)); }
                catch { return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF00E5FF")); }
            }
        }

        public System.Windows.Media.Color BorderColorValue
        {
            get
            {
                try { return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(BorderColor); }
                catch { return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF00E5FF"); }
            }
        }

        public System.Windows.Media.Color AccentColorValue
        {
            get
            {
                try { return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(AccentColor); }
                catch { return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF00E5FF"); }
            }
        }
    }

    // A simple implementation of ICommand
    public class RelayCommand : ICommand
    {
        private readonly Action<object?> _execute;
        private readonly Predicate<object?>? _canExecute;

        public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        public bool CanExecute(object? parameter) => _canExecute == null || _canExecute(parameter);

        public void Execute(object? parameter) => _execute(parameter);

        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }
    }
}
