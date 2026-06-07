using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.ApplicationModel.DataTransfer;
using Clipboard = Windows.ApplicationModel.DataTransfer.Clipboard;

namespace GhostBoard
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private const string SettingsFilename = "settings.json";
        private const int HotkeyId = 9000;

        // Manual dragging variables (using physical pixels)
        private bool _isDragging = false;
        private NativeMethods.POINT _startMousePosition;
        private double _startWindowLeft;
        private double _startWindowTop;

        // Manual resizing variables (using physical pixels)
        private bool _isResizing = false;
        private NativeMethods.POINT _startResizeMousePosition;
        private double _startWindowWidth;
        private double _startWindowHeight;

        // Guard to prevent layout snap from overwriting loaded settings dimensions
        private bool _isLoadingSettings = false;
        private bool _isWindowVisible = true;
        private double _dpiX = 1.0;
        private double _dpiY = 1.0;
        private System.Diagnostics.Stopwatch _slotStopwatch = new System.Diagnostics.Stopwatch();
        private int _activePressSlot = 0;

        // Visual letter popup elements
        private System.Windows.Controls.Primitives.Popup? _keyPopup;
        private System.Windows.Controls.Border? _keyPopupBorder;
        private System.Windows.Controls.TextBlock? _keyPopupText;
        private System.Windows.Threading.DispatcherTimer? _keyPopupTimer;

        // Clipboard hover preview window elements
        private Window? _previewWindow;
        private System.Windows.Threading.DispatcherTimer? _previewCloseTimer;

        public MainWindow()
        {
            InitializeComponent();

            this.DpiChanged += MainWindow_DpiChanged;

            // Center window on first run (before LoadSettings runs — if no saved pos, this default applies)
            this.Left = (SystemParameters.PrimaryScreenWidth - 970) / 2;
            this.Top = (SystemParameters.PrimaryScreenHeight - 310) / 2;
            this.Width = 970;
            this.Height = 310;

            var viewModel = new KeyboardViewModel();
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            DataContext = viewModel;

            // Register class handler for any Button preview mouse down to show Android Gboard style popup
            EventManager.RegisterClassHandler(typeof(Button), Button.PreviewMouseDownEvent, new RoutedEventHandler(OnAnyButtonPreviewMouseDown));

            // Initialize custom color comboboxes
            InitializeColorComboBoxes();

            // Load saved settings if they exist to override defaults
            LoadSettings();
        }

        private void MainWindow_DpiChanged(object sender, DpiChangedEventArgs e)
        {
            _dpiX = e.NewDpi.DpiScaleX;
            _dpiY = e.NewDpi.DpiScaleY;
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            // When layout changes, snap window dimensions to defaults
            // BUT skip this snap while loading settings — the saved size will be applied instead
            if (e.PropertyName == nameof(KeyboardViewModel.CurrentLayout) && !_isLoadingSettings)
            {
                var vm = sender as KeyboardViewModel;
                if (vm == null) return;

                if (vm.IsTklLayout)
                {
                    this.Width = 970;
                    this.Height = 310;
                }
                else if (vm.IsSplit60Layout)
                {
                    this.Width = 830;
                    this.Height = 310;
                }
                else // 60%
                {
                    this.Width = 790;
                    this.Height = 310;
                }
            }

            if (!_isLoadingSettings && 
                (e.PropertyName == nameof(KeyboardViewModel.CurrentLayout) ||
                 e.PropertyName == nameof(KeyboardViewModel.OpacityValue) ||
                 e.PropertyName == nameof(KeyboardViewModel.SplitGapWidth) ||
                 e.PropertyName == nameof(KeyboardViewModel.IsSettingsVisible)))
            {
                AutoSaveCurrentState();
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            // Get window handle
            var helper = new WindowInteropHelper(this);
            IntPtr hWnd = helper.Handle;

            // Retrieve current extended styles
            IntPtr currentStyle = NativeMethods.GetWindowLongPtr(hWnd, NativeMethods.GWL_EXSTYLE);

            // Combine styles with WS_EX_NOACTIVATE (no focus) and WS_EX_TOOLWINDOW (no taskbar/Alt-Tab)
            IntPtr newStyle = new IntPtr(currentStyle.ToInt64() | 
                                         NativeMethods.WS_EX_NOACTIVATE | 
                                         NativeMethods.WS_EX_TOOLWINDOW);

            // Apply the new style to prevent window activation
            NativeMethods.SetWindowLongPtr(hWnd, NativeMethods.GWL_EXSTYLE, newStyle);

            // Register global hotkey (Ctrl + Alt + K) to toggle keyboard visibility
            // MOD_CONTROL (0x0002) | MOD_ALT (0x0001) = 3. Virtual Key for 'K' is 0x4B.
            NativeMethods.RegisterHotKey(hWnd, HotkeyId, 3, 0x4B);

            // Determine active DPI scaling factors and cache them
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
            {
                _dpiX = source.CompositionTarget.TransformToDevice.M11;
                _dpiY = source.CompositionTarget.TransformToDevice.M22;
            }

            // Load settings now that handle is created and DPI is initialized!
            LoadSettings();

            // Add hook for Hwnd messages
            HwndSource msgSource = HwndSource.FromHwnd(hWnd);
            msgSource?.AddHook(HwndMessageHook);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // Unregister hotkey
            var helper = new WindowInteropHelper(this);
            NativeMethods.UnregisterHotKey(helper.Handle, HotkeyId);

            base.OnClosing(e);
        }

        // --- Settings Management (Multi-Slot Persistence with DPI Correction) ---

        private MultiSlotSettings LoadMultiSlotSettings()
        {
            MultiSlotSettings multiSettings = new MultiSlotSettings();
            try
            {
                string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, SettingsFilename);
                if (File.Exists(settingsPath))
                {
                    string json = File.ReadAllText(settingsPath);
                    var deserialized = JsonSerializer.Deserialize<MultiSlotSettings>(json);
                    if (deserialized != null && deserialized.Slot1 != null)
                    {
                        multiSettings = deserialized;
                    }
                    else
                    {
                        // Fallback to old format
                        var oldSettings = JsonSerializer.Deserialize<AppSettings>(json);
                        if (oldSettings != null)
                        {
                            multiSettings.Slot1 = oldSettings;
                            multiSettings.LastUsedSlot = 1;
                        }
                    }
                }
            }
            catch
            {
                // Fallback silently
            }
            return multiSettings;
        }

        private void LoadSettings()
        {
            try
            {
                MultiSlotSettings multiSettings = LoadMultiSlotSettings();
                AppSettings? settings = multiSettings.AutoSave;

                // Sync global colors first
                var vm = DataContext as KeyboardViewModel;
                if (vm != null)
                {
                    vm.BgColor = string.IsNullOrEmpty(multiSettings.BgColor) ? "#F9101015" : multiSettings.BgColor;
                    vm.BorderColor = string.IsNullOrEmpty(multiSettings.BorderColor) ? "#FF00E5FF" : multiSettings.BorderColor;
                    vm.KeyBgColor = string.IsNullOrEmpty(multiSettings.KeyBgColor) ? "#22FFFFFF" : multiSettings.KeyBgColor;
                    vm.KeyTextColor = string.IsNullOrEmpty(multiSettings.KeyTextColor) ? "#FFFFFF" : multiSettings.KeyTextColor;
                    vm.AccentColor = string.IsNullOrEmpty(multiSettings.AccentColor) ? "#FF00E5FF" : multiSettings.AccentColor;
                }

                if (settings != null && settings.Left != -1)
                {
                    ApplyAppSettings(settings);
                    HighlightLastUsedSlot(multiSettings.LastUsedSlot);
                }
                else
                {
                    // Fallback to active slot if AutoSave is empty
                    int lastSlot = multiSettings.LastUsedSlot;
                    if (lastSlot < 1 || lastSlot > 3) lastSlot = 1;

                    if (lastSlot == 1) settings = multiSettings.Slot1;
                    else if (lastSlot == 2) settings = multiSettings.Slot2;
                    else if (lastSlot == 3) settings = multiSettings.Slot3;

                    if (settings != null && settings.Left != -1)
                    {
                        ApplyAppSettings(settings);
                        HighlightLastUsedSlot(lastSlot);
                    }
                    else
                    {
                        HighlightLastUsedSlot(1);
                    }
                }
                SyncColorComboBoxSelections();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading settings:\n{ex.Message}\n\nStack Trace:\n{ex.StackTrace}", "GhostBoard Load Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ApplyAppSettings(AppSettings settings)
        {
            _isLoadingSettings = true;
            try
            {
                var vm = DataContext as KeyboardViewModel;
                if (vm != null)
                {
                    vm.CurrentLayout = settings.CurrentLayout;
                    vm.OpacityValue = settings.OpacityValue;
                    vm.SplitGapWidth = settings.SplitGapWidth;
                    vm.IsSettingsVisible = settings.IsSettingsVisible;
                }

                if (settings.Width > 100 && settings.Height > 50)
                {
                    double virtualLeft = SystemParameters.VirtualScreenLeft;
                    double virtualTop = SystemParameters.VirtualScreenTop;
                    double virtualWidth = SystemParameters.VirtualScreenWidth;
                    double virtualHeight = SystemParameters.VirtualScreenHeight;

                    double left = settings.Left;
                    double top = settings.Top;
                    double width = settings.Width;
                    double height = settings.Height;

                    if (width > virtualWidth) width = virtualWidth;
                    if (height > virtualHeight) height = virtualHeight;

                    if (left < virtualLeft) left = virtualLeft;
                    if (left + width > virtualLeft + virtualWidth) left = virtualLeft + virtualWidth - width;
                    if (top < virtualTop) top = virtualTop;
                    if (top + height > virtualTop + virtualHeight) top = virtualTop + virtualHeight - height;

                    this.Left = left;
                    this.Top = top;
                    this.Width = width;
                    this.Height = height;

                    var helper = new WindowInteropHelper(this);
                    if (helper.Handle != IntPtr.Zero)
                    {
                        int physicalX = (int)(left * _dpiX);
                        int physicalY = (int)(top * _dpiY);
                        int physicalWidth = (int)(width * _dpiX);
                        int physicalHeight = (int)(height * _dpiY);

                        NativeMethods.SetWindowPos(helper.Handle, IntPtr.Zero, physicalX, physicalY, physicalWidth, physicalHeight,
                                                   NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                    }
                }
            }
            finally
            {
                _isLoadingSettings = false;
            }
        }

        private async void SaveSlotState(int slot)
        {
            try
            {
                var vm = DataContext as KeyboardViewModel;
                if (vm == null)
                {
                    MessageBox.Show("Save failed: DataContext is not KeyboardViewModel.", "GhostBoard Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var helper = new WindowInteropHelper(this);
                IntPtr hWnd = helper.Handle;
                if (hWnd == IntPtr.Zero)
                {
                    MessageBox.Show("Save failed: Window handle is invalid.", "GhostBoard Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (NativeMethods.GetWindowRect(hWnd, out var rect))
                {
                    double left = rect.Left / _dpiX;
                    double top = rect.Top / _dpiY;
                    double width = (rect.Right - rect.Left) / _dpiX;
                    double height = (rect.Bottom - rect.Top) / _dpiY;

                    if (width > 100 && height > 50)
                    {
                        MultiSlotSettings multiSettings = LoadMultiSlotSettings();

                        var newSettings = new AppSettings
                        {
                            Left = left,
                            Top = top,
                            Width = width,
                            Height = height,
                            CurrentLayout = vm.CurrentLayout,
                            OpacityValue = vm.OpacityValue,
                            SplitGapWidth = vm.SplitGapWidth,
                            IsSettingsVisible = vm.IsSettingsVisible
                        };

                        if (slot == 1) multiSettings.Slot1 = newSettings;
                        else if (slot == 2) multiSettings.Slot2 = newSettings;
                        else if (slot == 3) multiSettings.Slot3 = newSettings;

                        multiSettings.LastUsedSlot = slot;

                        // Save global colors
                        multiSettings.BgColor = vm.BgColor;
                        multiSettings.BorderColor = vm.BorderColor;
                        multiSettings.KeyBgColor = vm.KeyBgColor;
                        multiSettings.KeyTextColor = vm.KeyTextColor;
                        multiSettings.AccentColor = vm.AccentColor;

                        string json = JsonSerializer.Serialize(multiSettings, new JsonSerializerOptions { WriteIndented = true });
                        string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, SettingsFilename);
                        File.WriteAllText(settingsPath, json);

                        HighlightLastUsedSlot(slot);
                        await TriggerSaveVisualFeedback(slot);
                    }
                    else
                    {
                        MessageBox.Show($"Save aborted: Invalid window dimensions ({width:F1}x{height:F1}).", "GhostBoard Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
                else
                {
                    MessageBox.Show("Save failed: Unable to get window rectangle via Win32 API.", "GhostBoard Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving settings to Slot {slot}:\n{ex.Message}\n\nStack Trace:\n{ex.StackTrace}", "GhostBoard Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadSlotState(int slot)
        {
            try
            {
                MultiSlotSettings multiSettings = LoadMultiSlotSettings();
                AppSettings? settings = null;
                if (slot == 1) settings = multiSettings.Slot1;
                else if (slot == 2) settings = multiSettings.Slot2;
                else if (slot == 3) settings = multiSettings.Slot3;

                if (settings == null || settings.Left == -1)
                {
                    MessageBox.Show($"Slot {slot} is currently empty.\n\nPlease position the keyboard and press-and-hold Slot {slot} to save a state!", $"GhostBoard Slot {slot} Empty", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                ApplyAppSettings(settings);

                multiSettings.LastUsedSlot = slot;
                multiSettings.AutoSave = new AppSettings
                {
                    Left = settings.Left,
                    Top = settings.Top,
                    Width = settings.Width,
                    Height = settings.Height,
                    CurrentLayout = settings.CurrentLayout,
                    OpacityValue = settings.OpacityValue,
                    SplitGapWidth = settings.SplitGapWidth,
                    IsSettingsVisible = settings.IsSettingsVisible
                };

                var vm = DataContext as KeyboardViewModel;
                if (vm != null)
                {
                    multiSettings.BgColor = vm.BgColor;
                    multiSettings.BorderColor = vm.BorderColor;
                    multiSettings.KeyBgColor = vm.KeyBgColor;
                    multiSettings.KeyTextColor = vm.KeyTextColor;
                    multiSettings.AccentColor = vm.AccentColor;
                }

                string json = JsonSerializer.Serialize(multiSettings, new JsonSerializerOptions { WriteIndented = true });
                string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, SettingsFilename);
                File.WriteAllText(settingsPath, json);

                HighlightLastUsedSlot(slot);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading Slot {slot}:\n{ex.Message}\n\nStack Trace:\n{ex.StackTrace}", "GhostBoard Load Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void HighlightLastUsedSlot(int slot)
        {
            if (Slot1Button == null || Slot2Button == null || Slot3Button == null) return;

            var vm = DataContext as KeyboardViewModel;
            SolidColorBrush activeBorder;
            SolidColorBrush activeBackground;

            if (vm != null)
            {
                var accentColor = vm.AccentColorValue;
                activeBorder = new SolidColorBrush(accentColor);
                activeBackground = new SolidColorBrush(Color.FromArgb(0x33, accentColor.R, accentColor.G, accentColor.B));
            }
            else
            {
                activeBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF00E5FF"));
                activeBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3300E5FF"));
            }

            var normalBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#44ffffff"));
            var normalBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22FFFFFF"));

            Slot1Button.BorderBrush = (slot == 1) ? activeBorder : normalBorder;
            Slot1Button.Background = (slot == 1) ? activeBackground : normalBackground;

            Slot2Button.BorderBrush = (slot == 2) ? activeBorder : normalBorder;
            Slot2Button.Background = (slot == 2) ? activeBackground : normalBackground;

            Slot3Button.BorderBrush = (slot == 3) ? activeBorder : normalBorder;
            Slot3Button.Background = (slot == 3) ? activeBackground : normalBackground;
        }

        private async System.Threading.Tasks.Task TriggerSaveVisualFeedback(int slot)
        {
            if (Slot1Button == null || Slot2Button == null || Slot3Button == null) return;

            Button? slotButton = null;
            if (slot == 1) slotButton = Slot1Button;
            else if (slot == 2) slotButton = Slot2Button;
            else if (slot == 3) slotButton = Slot3Button;

            var vm = DataContext as KeyboardViewModel;
            if (vm == null) return;

            string originalKeyBg = vm.KeyBgColor;
            string originalBorder = vm.BorderColor;

            var greenBorderColor = (Color)ColorConverter.ConvertFromString("#FF00E676");
            var greenBackgroundColor = (Color)ColorConverter.ConvertFromString("#4400E676");

            // 1. Instantly set to green
            vm.KeyBgColor = "#4400E676";
            vm.BorderColor = "#FF00E676";

            if (slotButton != null)
            {
                var greenBorderBrush = new SolidColorBrush(greenBorderColor);
                var greenBackgroundBrush = new SolidColorBrush(greenBackgroundColor);
                slotButton.BorderBrush = greenBorderBrush;
                slotButton.Background = greenBackgroundBrush;
            }

            // 2. Keep fully green for 1 second (1000ms)
            await System.Threading.Tasks.Task.Delay(1000);

            // 3. Fade back to default/active colors over 500ms
            int steps = 10;
            int delayPerStep = 50;

            Color targetKeyBgColor = (Color)ColorConverter.ConvertFromString(originalKeyBg);
            Color targetBorderColor = (Color)ColorConverter.ConvertFromString(originalBorder);

            var accentColor = vm.AccentColorValue;
            Color activeBorderColor = accentColor;
            Color activeBgColor = Color.FromArgb(0x33, accentColor.R, accentColor.G, accentColor.B);

            for (int i = 1; i <= steps; i++)
            {
                double t = (double)i / steps; // 0.1 to 1.0

                // Interpolate key colors
                Color currentKeyBg = InterpolateColor(greenBackgroundColor, targetKeyBgColor, t);
                Color currentKeyBorder = InterpolateColor(greenBorderColor, targetBorderColor, t);

                vm.KeyBgColor = $"#{currentKeyBg.A:X2}{currentKeyBg.R:X2}{currentKeyBg.G:X2}{currentKeyBg.B:X2}";
                vm.BorderColor = $"#{currentKeyBorder.A:X2}{currentKeyBorder.R:X2}{currentKeyBorder.G:X2}{currentKeyBorder.B:X2}";

                // Interpolate slot button brush (fades to active accent color since it's the saved slot)
                if (slotButton != null)
                {
                    Color currentSlotBg = InterpolateColor(greenBackgroundColor, activeBgColor, t);
                    Color currentSlotBorder = InterpolateColor(greenBorderColor, activeBorderColor, t);
                    slotButton.Background = new SolidColorBrush(currentSlotBg);
                    slotButton.BorderBrush = new SolidColorBrush(currentSlotBorder);
                }

                await System.Threading.Tasks.Task.Delay(delayPerStep);
            }

            // 4. Ensure final exact states are restored
            vm.KeyBgColor = originalKeyBg;
            vm.BorderColor = originalBorder;
            HighlightLastUsedSlot(slot);
        }

        private Color InterpolateColor(Color from, Color to, double t)
        {
            byte a = (byte)(from.A + (to.A - from.A) * t);
            byte r = (byte)(from.R + (to.R - from.R) * t);
            byte g = (byte)(from.G + (to.G - from.G) * t);
            byte b = (byte)(from.B + (to.B - from.B) * t);
            return Color.FromArgb(a, r, g, b);
        }

        private void SlotButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && sender is Button button)
            {
                _activePressSlot = GetSlotFromButton(button);
                _slotStopwatch.Restart();
            }
        }

        private void SlotButton_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && _activePressSlot > 0 && sender is Button button)
            {
                int releasedSlot = GetSlotFromButton(button);
                if (releasedSlot == _activePressSlot)
                {
                    _slotStopwatch.Stop();
                    long elapsedMs = _slotStopwatch.ElapsedMilliseconds;

                    // Tap (< 300ms) loads the slot.
                    // Hold (>= 300ms) saves the slot.
                    if (elapsedMs >= 300)
                    {
                        SaveSlotState(releasedSlot);
                    }
                    else
                    {
                        LoadSlotState(releasedSlot);
                    }
                }
                _activePressSlot = 0;
            }
        }

        private int GetSlotFromButton(Button button)
        {
            if (button == Slot1Button) return 1;
            if (button == Slot2Button) return 2;
            if (button == Slot3Button) return 3;
            return 0;
        }

        private IntPtr HwndMessageHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HotkeyId)
                {
                    ToggleWindowVisibility();
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void ToggleWindowVisibility()
        {
            var helper = new WindowInteropHelper(this);
            IntPtr hWnd = helper.Handle;
            if (hWnd == IntPtr.Zero) return;

            if (_isWindowVisible)
            {
                // Hide window (OS-level, does not destroy handle)
                NativeMethods.ShowWindow(hWnd, 0); // 0 = SW_HIDE
                _isWindowVisible = false;
            }
            else
            {
                // Show window without stealing focus
                NativeMethods.ShowWindow(hWnd, 4); // 4 = SW_SHOWNOACTIVATE
                
                // Load last saved state to restore position/size immediately after showing
                LoadSettings();

                // Keep it topmost and prevent activation
                NativeMethods.SetWindowPos(hWnd, new IntPtr(-1), 0, 0, 0, 0, 
                                           NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                _isWindowVisible = true;
            }
        }

        // --- Manual Window Dragging (using physical coordinates for 100% stability) ---

        private void DragHandle_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                _isDragging = true;
                NativeMethods.GetCursorPos(out _startMousePosition);
                
                var helper = new WindowInteropHelper(this);
                NativeMethods.GetWindowRect(helper.Handle, out var rect);
                _startWindowLeft = rect.Left;
                _startWindowTop = rect.Top;
                
                if (sender is UIElement dragElement)
                {
                    dragElement.CaptureMouse();
                }
            }
        }

        private void DragHandle_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isDragging)
            {
                NativeMethods.POINT currentMousePosition;
                NativeMethods.GetCursorPos(out currentMousePosition);
                double deltaX = currentMousePosition.X - _startMousePosition.X;
                double deltaY = currentMousePosition.Y - _startMousePosition.Y;

                var helper = new WindowInteropHelper(this);
                int newX = (int)(_startWindowLeft + deltaX);
                int newY = (int)(_startWindowTop + deltaY);

                NativeMethods.SetWindowPos(helper.Handle, IntPtr.Zero, newX, newY, 0, 0, 
                                           NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
            }
        }

        private void DragHandle_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDragging)
            {
                _isDragging = false;
                if (sender is UIElement dragElement)
                {
                    dragElement.ReleaseMouseCapture();
                }
                AutoSaveCurrentState();
            }
        }

        // --- Manual Window Resizing (using physical coordinates for 100% stability) ---

        private void ResizeGrip_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                _isResizing = true;
                NativeMethods.GetCursorPos(out _startResizeMousePosition);

                var helper = new WindowInteropHelper(this);
                NativeMethods.GetWindowRect(helper.Handle, out var rect);
                _startWindowWidth = rect.Right - rect.Left;
                _startWindowHeight = rect.Bottom - rect.Top;

                // Turn off Auto-Sizing so manual resizing works
                this.SizeToContent = SizeToContent.Manual;

                if (sender is UIElement gripElement)
                {
                    gripElement.CaptureMouse();
                }
            }
        }

        private void ResizeGrip_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isResizing)
            {
                NativeMethods.POINT currentMousePosition;
                NativeMethods.GetCursorPos(out currentMousePosition);
                double deltaX = currentMousePosition.X - _startResizeMousePosition.X;
                double deltaY = currentMousePosition.Y - _startResizeMousePosition.Y;

                int newWidth = (int)(_startWindowWidth + deltaX);
                int newHeight = (int)(_startWindowHeight + deltaY);

                // Enforce minimum window sizes in physical coordinates
                newWidth = Math.Max(300, newWidth);
                newHeight = Math.Max(120, newHeight);

                var helper = new WindowInteropHelper(this);
                NativeMethods.SetWindowPos(helper.Handle, IntPtr.Zero, 0, 0, newWidth, newHeight,
                                           NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
            }
        }

        private void ResizeGrip_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isResizing)
            {
                _isResizing = false;
                if (sender is UIElement gripElement)
                {
                    gripElement.ReleaseMouseCapture();
                }
                AutoSaveCurrentState();
            }
        }

        // --- Background Auto-Save ---
        private void AutoSaveCurrentState()
        {
            try
            {
                var vm = DataContext as KeyboardViewModel;
                if (vm == null) return;

                var helper = new WindowInteropHelper(this);
                IntPtr hWnd = helper.Handle;
                if (hWnd == IntPtr.Zero) return;

                if (NativeMethods.GetWindowRect(hWnd, out var rect))
                {
                    double left = rect.Left / _dpiX;
                    double top = rect.Top / _dpiY;
                    double width = (rect.Right - rect.Left) / _dpiX;
                    double height = (rect.Bottom - rect.Top) / _dpiY;

                    if (width > 100 && height > 50)
                    {
                        MultiSlotSettings multiSettings = LoadMultiSlotSettings();

                        multiSettings.AutoSave = new AppSettings
                        {
                            Left = left,
                            Top = top,
                            Width = width,
                            Height = height,
                            CurrentLayout = vm.CurrentLayout,
                            OpacityValue = vm.OpacityValue,
                            SplitGapWidth = vm.SplitGapWidth,
                            IsSettingsVisible = vm.IsSettingsVisible
                        };

                        // Save global colors
                        multiSettings.BgColor = vm.BgColor;
                        multiSettings.BorderColor = vm.BorderColor;
                        multiSettings.KeyBgColor = vm.KeyBgColor;
                        multiSettings.KeyTextColor = vm.KeyTextColor;
                        multiSettings.AccentColor = vm.AccentColor;

                        string json = JsonSerializer.Serialize(multiSettings, new JsonSerializerOptions { WriteIndented = true });
                        string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, SettingsFilename);
                        File.WriteAllText(settingsPath, json);
                    }
                }
            }
            catch
            {
                // Fail silently for background auto-saves
            }
        }

        // --- Android Gboard Style Character Preview Popup ---
        private void OnAnyButtonPreviewMouseDown(object sender, RoutedEventArgs e)
        {
            if (sender is Button button)
            {
                if (button.Content is string contentStr)
                {
                    string trimmed = contentStr.Trim();
                    // Show preview popups for letters, numbers, and symbols only (Length == 1)
                    if (trimmed.Length == 1 &&
                        trimmed != "⚙" &&
                        trimmed != "✕" &&
                        trimmed != "▲" &&
                        trimmed != "▼" &&
                        trimmed != "◀" &&
                        trimmed != "▶" &&
                        trimmed != "👁")
                    {
                        ShowKeyPopup(button, trimmed);
                    }
                }
            }
        }

        private void ShowKeyPopup(Button button, string text)
        {
            if (_keyPopup == null)
            {
                InitializeKeyPopup();
            }

            if (_keyPopup == null || _keyPopupText == null || _keyPopupBorder == null || _keyPopupTimer == null)
                return;

            _keyPopupTimer.Stop();
            _keyPopup.IsOpen = false;

            _keyPopupText.Text = text;

            // Apply dynamic colors matching current theme
            var vm = DataContext as KeyboardViewModel;
            if (vm != null)
            {
                _keyPopupBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(vm.BgColor));
                _keyPopupBorder.BorderBrush = vm.BorderColorBrush;
                _keyPopupText.Foreground = vm.KeyTextColorBrush;
                if (_keyPopupBorder.Effect is System.Windows.Media.Effects.DropShadowEffect shadow)
                {
                    shadow.Color = vm.BorderColorValue;
                }
            }

            _keyPopup.PlacementTarget = button;
            _keyPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;

            // Center horizontally above the button
            double btnWidth = button.ActualWidth;
            if (btnWidth == 0) btnWidth = 50; // Fallback
            _keyPopup.HorizontalOffset = (btnWidth - _keyPopupBorder.Width) / 2;
            _keyPopup.VerticalOffset = -10; // Hover above the key

            _keyPopup.IsOpen = true;
            _keyPopupTimer.Start();
        }

        private void InitializeKeyPopup()
        {
            _keyPopup = new System.Windows.Controls.Primitives.Popup
            {
                AllowsTransparency = true,
                PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.None,
                Placement = System.Windows.Controls.Primitives.PlacementMode.RelativePoint
            };

            _keyPopupText = new TextBlock
            {
                Foreground = new SolidColorBrush(Colors.White),
                FontFamily = new FontFamily("Segoe UI Semibold, Segoe UI"),
                FontSize = 32,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _keyPopupBorder = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF15151A")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF00E5FF")),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(10),
                Width = 60,
                Height = 75,
                Child = _keyPopupText,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = (Color)ColorConverter.ConvertFromString("#FF00E5FF"),
                    BlurRadius = 15,
                    ShadowDepth = 0,
                    Opacity = 0.8
                }
            };

            _keyPopup.Child = _keyPopupBorder;

            _keyPopupTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(180)
            };
            _keyPopupTimer.Tick += (s, ev) =>
            {
                _keyPopup.IsOpen = false;
                _keyPopupTimer.Stop();
            };
        }

        // --- Clipboard History UI Event Handlers & Methods ---

        private async void ClipboardButton_Click(object sender, RoutedEventArgs e)
        {
            if (ClipboardDrawer == null) return;

            var vm = DataContext as KeyboardViewModel;

            if (ClipboardDrawer.Visibility == Visibility.Visible)
            {
                ClipboardDrawer.Visibility = Visibility.Collapsed;
                if (vm != null) vm.IsClipboardOpen = false;
            }
            else
            {
                if (AdvSettingsDrawer != null)
                {
                    AdvSettingsDrawer.Visibility = Visibility.Collapsed;
                    if (vm != null) vm.IsAdvSettingsOpen = false;
                }

                ClipboardDrawer.Visibility = Visibility.Visible;
                if (vm != null) vm.IsClipboardOpen = true;
                await RefreshClipboardHistory();
            }
        }

        // --- Advanced Styling & Theme Customizer Event Handlers & Methods ---

        private void AdvSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            if (AdvSettingsDrawer == null) return;

            var vm = DataContext as KeyboardViewModel;

            if (AdvSettingsDrawer.Visibility == Visibility.Visible)
            {
                AdvSettingsDrawer.Visibility = Visibility.Collapsed;
                if (vm != null) vm.IsAdvSettingsOpen = false;
            }
            else
            {
                if (ClipboardDrawer != null)
                {
                    ClipboardDrawer.Visibility = Visibility.Collapsed;
                    if (vm != null) vm.IsClipboardOpen = false;
                }

                AdvSettingsDrawer.Visibility = Visibility.Visible;
                if (vm != null) vm.IsAdvSettingsOpen = true;
                SyncColorComboBoxSelections();
            }
        }

        private void AdvSettingsClose_Click(object sender, RoutedEventArgs e)
        {
            if (AdvSettingsDrawer != null)
            {
                AdvSettingsDrawer.Visibility = Visibility.Collapsed;
            }
            var vm = DataContext as KeyboardViewModel;
            if (vm != null) vm.IsAdvSettingsOpen = false;
        }

        private void ThemeButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is string themeTag)
            {
                var vm = DataContext as KeyboardViewModel;
                if (vm == null) return;

                if (themeTag == "CyberCyan")
                {
                    vm.BgColor = "#F9101015";
                    vm.BorderColor = "#FF00E5FF";
                    vm.KeyBgColor = "#22FFFFFF";
                    vm.KeyTextColor = "#FFFFFF";
                    vm.AccentColor = "#FF00E5FF";
                }
                else if (themeTag == "NeonPink")
                {
                    vm.BgColor = "#F9150510";
                    vm.BorderColor = "#FFFF007F";
                    vm.KeyBgColor = "#22FFFFFF";
                    vm.KeyTextColor = "#FFFFFF";
                    vm.AccentColor = "#FFFF007F";
                }
                else if (themeTag == "DarkObsidian")
                {
                    vm.BgColor = "#F90A0A0A";
                    vm.BorderColor = "#FF333333";
                    vm.KeyBgColor = "#15FFFFFF";
                    vm.KeyTextColor = "#DCDCDC";
                    vm.AccentColor = "#FFA0A0A0";
                }
                else if (themeTag == "EmeraldForest")
                {
                    vm.BgColor = "#F9051508";
                    vm.BorderColor = "#FF00FF66";
                    vm.KeyBgColor = "#22FFFFFF";
                    vm.KeyTextColor = "#FFFFFF";
                    vm.AccentColor = "#FF00FF66";
                }
                else if (themeTag == "SolarFlare")
                {
                    vm.BgColor = "#F91C0C00";
                    vm.BorderColor = "#FFFF6600";
                    vm.KeyBgColor = "#22FFFFFF";
                    vm.KeyTextColor = "#FFFFFF";
                    vm.AccentColor = "#FFFF6600";
                }

                SyncColorComboBoxSelections();
                AutoSaveCurrentState();
            }
        }

        private void ColorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox combo && combo.SelectedItem is ColorComboBoxItem selected && combo.Tag is string propName)
            {
                var vm = DataContext as KeyboardViewModel;
                if (vm == null) return;

                if (propName == "BgColor") vm.BgColor = selected.Hex;
                else if (propName == "BorderColor") vm.BorderColor = selected.Hex;
                else if (propName == "KeyBgColor") vm.KeyBgColor = selected.Hex;
                else if (propName == "KeyTextColor") vm.KeyTextColor = selected.Hex;
                else if (propName == "AccentColor") vm.AccentColor = selected.Hex;

                AutoSaveCurrentState();
            }
        }

        private void InitializeColorComboBoxes()
        {
            var colors = GetCustomColors();
            
            BgColorCombo.ItemsSource = colors;
            BorderColorCombo.ItemsSource = colors;
            KeyBgColorCombo.ItemsSource = colors;
            KeyTextColorCombo.ItemsSource = colors;
            AccentColorCombo.ItemsSource = colors;
        }

        private void SyncColorComboBoxSelections()
        {
            var vm = DataContext as KeyboardViewModel;
            if (vm == null) return;

            BgColorCombo.SelectionChanged -= ColorCombo_SelectionChanged;
            BorderColorCombo.SelectionChanged -= ColorCombo_SelectionChanged;
            KeyBgColorCombo.SelectionChanged -= ColorCombo_SelectionChanged;
            KeyTextColorCombo.SelectionChanged -= ColorCombo_SelectionChanged;
            AccentColorCombo.SelectionChanged -= ColorCombo_SelectionChanged;

            try
            {
                SelectColorInCombo(BgColorCombo, vm.BgColor);
                SelectColorInCombo(BorderColorCombo, vm.BorderColor);
                SelectColorInCombo(KeyBgColorCombo, vm.KeyBgColor);
                SelectColorInCombo(KeyTextColorCombo, vm.KeyTextColor);
                SelectColorInCombo(AccentColorCombo, vm.AccentColor);
            }
            finally
            {
                BgColorCombo.SelectionChanged += ColorCombo_SelectionChanged;
                BorderColorCombo.SelectionChanged += ColorCombo_SelectionChanged;
                KeyBgColorCombo.SelectionChanged += ColorCombo_SelectionChanged;
                KeyTextColorCombo.SelectionChanged += ColorCombo_SelectionChanged;
                AccentColorCombo.SelectionChanged += ColorCombo_SelectionChanged;
            }
        }

        private void SelectColorInCombo(ComboBox combo, string hex)
        {
            if (combo.ItemsSource is List<ColorComboBoxItem> items)
            {
                var match = items.Find(x => x.Hex.Equals(hex, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    combo.SelectedItem = match;
                }
                else
                {
                    var custom = new ColorComboBoxItem { Name = hex, Hex = hex };
                    items.Add(custom);
                    combo.ItemsSource = null;
                    combo.ItemsSource = items;
                    combo.SelectedItem = custom;
                }
            }
        }

        private List<ColorComboBoxItem> GetCustomColors()
        {
            return new List<ColorComboBoxItem>
            {
                new ColorComboBoxItem { Name = "Cyber Cyan", Hex = "#FF00E5FF" },
                new ColorComboBoxItem { Name = "Neon Pink", Hex = "#FFFF007F" },
                new ColorComboBoxItem { Name = "Deep Violet", Hex = "#FF7A00FF" },
                new ColorComboBoxItem { Name = "Solar Orange", Hex = "#FFFF6600" },
                new ColorComboBoxItem { Name = "Emerald Green", Hex = "#FF00FF66" },
                new ColorComboBoxItem { Name = "Solar Flare Gold", Hex = "#FFFFD700" },
                new ColorComboBoxItem { Name = "Velvet Purple", Hex = "#FFB026FF" },
                new ColorComboBoxItem { Name = "Ruby Red", Hex = "#FFFF1744" },
                new ColorComboBoxItem { Name = "Pure White", Hex = "#FFFFFF" },
                new ColorComboBoxItem { Name = "Soft Gray", Hex = "#FF888888" },
                new ColorComboBoxItem { Name = "Charcoal Dark", Hex = "#FF333333" },
                new ColorComboBoxItem { Name = "Translucent Obsidian", Hex = "#E6101015" },
                new ColorComboBoxItem { Name = "Translucent Slate", Hex = "#F9101015" },
                new ColorComboBoxItem { Name = "Glass White", Hex = "#22FFFFFF" },
                new ColorComboBoxItem { Name = "Invisible / None", Hex = "#00000000" }
            };
        }

        private void ClipboardClose_Click(object sender, RoutedEventArgs e)
        {
            if (ClipboardDrawer != null)
            {
                ClipboardDrawer.Visibility = Visibility.Collapsed;
            }
            var vm = DataContext as KeyboardViewModel;
            if (vm != null) vm.IsClipboardOpen = false;
        }

        private async void ClipboardRefresh_Click(object sender, RoutedEventArgs e)
        {
            await RefreshClipboardHistory();
        }

        private void ClipboardSettings_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:clipboard") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unable to open Windows Settings:\n{ex.Message}", "Settings Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private const string PinnedClipboardFilename = "pinned_clipboard.json";

        private List<PinnedClipboardItem> LoadPinnedClipboardItems()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, PinnedClipboardFilename);
            if (!File.Exists(path))
            {
                return new List<PinnedClipboardItem>();
            }

            try
            {
                string json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<List<PinnedClipboardItem>>(json) ?? new List<PinnedClipboardItem>();
            }
            catch
            {
                return new List<PinnedClipboardItem>();
            }
        }

        private void SavePinnedClipboardItems(List<PinnedClipboardItem> items)
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, PinnedClipboardFilename);
                string json = JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save pinned items: {ex.Message}", "Clipboard Save Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private string BitmapSourceToBase64(System.Windows.Media.Imaging.BitmapSource bitmapSource)
        {
            if (bitmapSource == null) return string.Empty;

            using (var memoryStream = new MemoryStream())
            {
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmapSource));
                encoder.Save(memoryStream);
                byte[] bytes = memoryStream.ToArray();
                return Convert.ToBase64String(bytes);
            }
        }

        private System.Windows.Media.Imaging.BitmapImage? Base64ToBitmapImage(string base64String)
        {
            if (string.IsNullOrEmpty(base64String)) return null;

            try
            {
                byte[] bytes = Convert.FromBase64String(base64String);
                using (var memoryStream = new MemoryStream(bytes))
                {
                    var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                    bitmap.BeginInit();
                    bitmap.StreamSource = memoryStream;
                    bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return bitmap;
                }
            }
            catch
            {
                return null;
            }
        }

        private async void PastePinnedImage(System.Windows.Media.Imaging.BitmapSource bitmapSource)
        {
            try
            {
                System.Windows.Clipboard.SetImage(bitmapSource);
                await Task.Delay(100);
                KeyboardSimulator.SendCtrlV();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to paste image: {ex.Message}", "Clipboard Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ClipboardPinItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is ClipboardHistoryItemViewModel vm)
            {
                var pinnedList = LoadPinnedClipboardItems();

                if (vm.IsPinned)
                {
                    PinnedClipboardItem? toRemove = null;
                    if (vm.IsImage)
                    {
                        string base64 = string.Empty;
                        if (vm.ImageContent is System.Windows.Media.Imaging.BitmapSource bs)
                        {
                            base64 = BitmapSourceToBase64(bs);
                        }
                        toRemove = pinnedList.Find(x => x.Type == "Image" && x.ImageBase64 == base64);
                    }
                    else
                    {
                        toRemove = pinnedList.Find(x => x.Type == "Text" && x.TextContent == vm.FullText);
                    }

                    if (toRemove != null)
                    {
                        pinnedList.Remove(toRemove);
                        SavePinnedClipboardItems(pinnedList);
                    }

                    vm.IsPinned = false;
                }
                else
                {
                    if (pinnedList.Count >= 5)
                    {
                        MessageBox.Show("Maximum of 5 pinned items reached. Please unpin an item first.", "Pin Limit Reached", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    var newItem = new PinnedClipboardItem
                    {
                        Timestamp = DateTimeOffset.Now
                    };

                    if (vm.IsImage)
                    {
                        newItem.Type = "Image";
                        if (vm.ImageContent is System.Windows.Media.Imaging.BitmapSource bs)
                        {
                            newItem.ImageBase64 = BitmapSourceToBase64(bs);
                        }
                    }
                    else
                    {
                        newItem.Type = "Text";
                        newItem.TextContent = vm.FullText;
                    }

                    pinnedList.Add(newItem);
                    SavePinnedClipboardItems(pinnedList);
                    vm.IsPinned = true;
                }

                await RefreshClipboardHistory();
            }
        }

        private async void ClipboardPasteItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is ClipboardHistoryItemViewModel vm)
            {
                if (vm.IsText)
                {
                    KeyboardSimulator.SendUnicodeString(vm.FullText);
                }
                else if (vm.IsImage)
                {
                    if (vm.IsPinned)
                    {
                        if (vm.ImageContent is System.Windows.Media.Imaging.BitmapSource bs)
                        {
                            PastePinnedImage(bs);
                        }
                    }
                    else if (vm.RawItem != null)
                    {
                        try
                        {
                            var status = Clipboard.SetHistoryItemAsContent(vm.RawItem);
                            if (status == SetHistoryItemAsContentStatus.Success)
                            {
                                await Task.Delay(100);
                                KeyboardSimulator.SendCtrlV();
                            }
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show($"Failed to paste image: {ex.Message}", "Paste Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    }
                }
            }
        }

        private void ClipboardEye_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is Button button && button.Tag is ClipboardHistoryItemViewModel vm)
            {
                ClosePreviewWindow();

                _previewWindow = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    ShowInTaskbar = false,
                    Topmost = true,
                    SizeToContent = SizeToContent.Manual,
                    Width = 600,
                    Height = 450,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Focusable = false
                };

                _previewWindow.SourceInitialized += (s, ev) =>
                {
                    var helper = new WindowInteropHelper(_previewWindow);
                    var exStyle = NativeMethods.GetWindowLongPtr(helper.Handle, NativeMethods.GWL_EXSTYLE);
                    long style = exStyle.ToInt64();
                    NativeMethods.SetWindowLongPtr(helper.Handle, NativeMethods.GWL_EXSTYLE, new IntPtr(style | NativeMethods.WS_EX_NOACTIVATE));
                };

                var border = new Border
                {
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E6101015")),
                    BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF00E5FF")),
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(20),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = (Color)ColorConverter.ConvertFromString("#FF00E5FF"),
                        BlurRadius = 30,
                        ShadowDepth = 0,
                        Opacity = 0.95
                    }
                };

                var grid = new Grid();

                if (vm.IsText)
                {
                    var scrollViewer = new ScrollViewer
                    {
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                    };

                    var textBlock = new TextBlock
                    {
                        Text = vm.FullText,
                        Foreground = Brushes.White,
                        FontSize = 14,
                        TextWrapping = TextWrapping.Wrap,
                        FontFamily = new FontFamily("Segoe UI, Segoe UI Semibold")
                    };

                    scrollViewer.Content = textBlock;
                    grid.Children.Add(scrollViewer);
                }
                else if (vm.IsImage && vm.ImageContent != null)
                {
                    var image = new Image
                    {
                        Source = vm.ImageContent,
                        Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    grid.Children.Add(image);
                }

                border.Child = grid;
                _previewWindow.Content = border;

                _previewWindow.MouseLeave += (s, ev) => ClosePreviewWindow();
                _previewWindow.Show();
            }
        }

        private void ClipboardEye_MouseLeave(object sender, MouseEventArgs e)
        {
            _previewCloseTimer?.Stop();
            _previewCloseTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(200)
            };
            _previewCloseTimer.Tick += (s, ev) =>
            {
                _previewCloseTimer.Stop();
                if (_previewWindow != null && !_previewWindow.IsMouseOver)
                {
                    ClosePreviewWindow();
                }
            };
            _previewCloseTimer.Start();
        }

        private void ClosePreviewWindow()
        {
            _previewCloseTimer?.Stop();
            if (_previewWindow != null)
            {
                try
                {
                    _previewWindow.Close();
                }
                catch { }
                _previewWindow = null;
            }
        }

        private string FormatTimestamp(DateTimeOffset timestamp)
        {
            DateTimeOffset now = DateTimeOffset.Now;
            string timeStr = timestamp.LocalDateTime.ToString("h:mm tt");
            if (timestamp.Date == now.Date)
            {
                return timeStr;
            }
            else if (timestamp.Date == now.Date.AddDays(-1))
            {
                return timeStr;
            }
            else
            {
                string dateStr = timestamp.LocalDateTime.ToString("MMMM d, yyyy");
                return $"{dateStr} at {timeStr}";
            }
        }

        private async Task RefreshClipboardHistory()
        {
            if (ClipboardStatusText == null || ClipboardSettingsBtn == null || ClipboardItemsControl == null)
                return;

            try
            {
                ClipboardStatusText.Text = "Loading...";
                ClipboardSettingsBtn.Visibility = Visibility.Collapsed;

                if (!Clipboard.IsHistoryEnabled())
                {
                    ClipboardStatusText.Text = "Disabled in Windows Settings.";
                    ClipboardSettingsBtn.Visibility = Visibility.Visible;
                    ClipboardItemsControl.ItemsSource = null;
                    return;
                }

                var pinnedList = LoadPinnedClipboardItems();
                var items = new List<ClipboardHistoryItemViewModel>();

                foreach (var p in pinnedList)
                {
                    var vm = new ClipboardHistoryItemViewModel
                    {
                        IsPinned = true,
                        TimestampText = FormatTimestamp(p.Timestamp),
                        ItemTimestamp = p.Timestamp
                    };

                    if (p.Type == "Image")
                    {
                        var bmp = Base64ToBitmapImage(p.ImageBase64);
                        if (bmp != null)
                        {
                            vm.ImageContent = bmp;
                            vm.PreviewText = "[Image]";
                        }
                        else
                        {
                            continue;
                        }
                    }
                    else
                    {
                        vm.FullText = p.TextContent;
                        vm.PreviewText = p.TextContent.Trim();
                    }

                    items.Add(vm);
                }

                var historyResult = await Clipboard.GetHistoryItemsAsync();
                if (historyResult.Status == ClipboardHistoryItemsResultStatus.Success)
                {
                    var nativeItems = new List<ClipboardHistoryItemViewModel>();

                    foreach (var item in historyResult.Items)
                    {
                        if (item.Content.Contains(StandardDataFormats.Text))
                        {
                            try
                            {
                                string text = await item.Content.GetTextAsync();
                                if (!string.IsNullOrWhiteSpace(text))
                                {
                                    bool isAlreadyPinned = pinnedList.Exists(x => x.Type == "Text" && x.TextContent == text);
                                    if (isAlreadyPinned)
                                        continue;

                                    nativeItems.Add(new ClipboardHistoryItemViewModel
                                    {
                                        PreviewText = text.Trim(),
                                        FullText = text,
                                        IsPinned = false,
                                        TimestampText = FormatTimestamp(item.Timestamp),
                                        ItemTimestamp = item.Timestamp,
                                        RawItem = item
                                    });
                                }
                            }
                            catch { }
                        }
                        else if (item.Content.Contains(StandardDataFormats.Bitmap))
                        {
                            try
                            {
                                var imageStreamRef = await item.Content.GetBitmapAsync();
                                using (var winrtStream = await imageStreamRef.OpenReadAsync())
                                {
                                    var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                                    bitmap.BeginInit();
                                    bitmap.StreamSource = winrtStream.AsStreamForRead();
                                    bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                                    bitmap.EndInit();
                                    bitmap.Freeze();

                                    string base64 = BitmapSourceToBase64(bitmap);
                                    bool isAlreadyPinned = pinnedList.Exists(x => x.Type == "Image" && x.ImageBase64 == base64);
                                    if (isAlreadyPinned)
                                        continue;

                                    nativeItems.Add(new ClipboardHistoryItemViewModel
                                    {
                                        PreviewText = "[Image]",
                                        ImageContent = bitmap,
                                        IsPinned = false,
                                        TimestampText = FormatTimestamp(item.Timestamp),
                                        ItemTimestamp = item.Timestamp,
                                        RawItem = item
                                    });
                                }
                            }
                            catch { }
                        }
                    }

                    items.AddRange(nativeItems);
                }
                else
                {
                    if (historyResult.Status == ClipboardHistoryItemsResultStatus.AccessDenied)
                    {
                        ClipboardSettingsBtn.Visibility = Visibility.Visible;
                    }
                }

                // Apply categories and day separators
                string? lastCategory = null;
                for (int i = 0; i < items.Count; i++)
                {
                    var vm = items[i];
                    string currentCategory = "Older";
                    if (vm.IsPinned)
                    {
                        currentCategory = "Pinned";
                    }
                    else
                    {
                        DateTimeOffset now = DateTimeOffset.Now;
                        if (vm.ItemTimestamp.Date == now.Date)
                        {
                            currentCategory = "Today";
                        }
                        else if (vm.ItemTimestamp.Date == now.Date.AddDays(-1))
                        {
                            currentCategory = "Yesterday";
                        }
                    }

                    if (currentCategory != lastCategory)
                    {
                        vm.ShowDaySeparator = true;
                        vm.DaySeparatorText = currentCategory;
                        vm.ShowLinebreakBeforeSeparator = (i > 0);
                        lastCategory = currentCategory;
                    }
                    else
                    {
                        vm.ShowDaySeparator = false;
                        vm.ShowLinebreakBeforeSeparator = false;
                    }
                }

                if (items.Count == 0)
                {
                    ClipboardStatusText.Text = "History is empty.";
                }
                else
                {
                    ClipboardStatusText.Text = "";
                }

                ClipboardItemsControl.ItemsSource = items;
            }
            catch (Exception ex)
            {
                ClipboardStatusText.Text = "Failed to load history.";
                MessageBox.Show($"Error fetching clipboard history:\n{ex.Message}", "Clipboard Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    public class PinnedClipboardItem
    {
        public string Type { get; set; } = "Text"; // "Text" or "Image"
        public string TextContent { get; set; } = string.Empty;
        public string ImageBase64 { get; set; } = string.Empty;
        public DateTimeOffset Timestamp { get; set; }
    }

    public class ClipboardHistoryItemViewModel
    {
        public bool IsPinned { get; set; }
        public bool ShowDaySeparator { get; set; }
        public bool ShowLinebreakBeforeSeparator { get; set; }
        public string DaySeparatorText { get; set; } = string.Empty;
        public string PreviewText { get; set; } = string.Empty;
        public string FullText { get; set; } = string.Empty;
        public System.Windows.Media.ImageSource? ImageContent { get; set; }
        public bool IsImage => ImageContent != null;
        public bool IsText => ImageContent == null;
        public string TimestampText { get; set; } = string.Empty;
        public DateTimeOffset ItemTimestamp { get; set; }
        public Windows.ApplicationModel.DataTransfer.ClipboardHistoryItem? RawItem { get; set; }
    }

    public class ColorComboBoxItem
    {
        public string Name { get; set; } = string.Empty;
        public string Hex { get; set; } = string.Empty;
        public System.Windows.Media.Brush ColorBrush => new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(Hex));
    }
}