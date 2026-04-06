using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;
using WinInput = System.Windows.Input;

namespace WebDock;

public partial class MainWindow : Window
{
    private const string AutoStartRegKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AutoStartName   = "WebDock";
    private const double MinThicknessDip = 150;

    private Settings   _settings = Settings.Load();
    private AppBarHelper? _appBar;
    private WinForms.NotifyIcon? _trayIcon;

    // Drag-to-resize state
    private bool  _isDragging;
    private POINT _dragStartPos;
    private int   _dragStartThickPx;

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT pt);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    // ── Constructor / startup ─────────────────────────────────────────────────

    public MainWindow()
    {
        InitializeComponent();
        Loaded  += OnLoaded;
        Closing += OnClosing;
        SetupTrayIcon();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var screen = ScreenFromIndex(_settings.MonitorIndex);

        _appBar = new AppBarHelper(this, screen, _settings.Edge, _settings.ThicknessDip);
        _appBar.Register();

        WebView.Source = new Uri(_settings.Url);

        // Populate and sync settings panel
        PopulateMonitors();
        TxtUrl.Text          = _settings.Url;
        TxtWidth.Text        = ((int)_settings.ThicknessDip).ToString();
        ChkAutoStart.IsChecked = IsAutoStartEnabled();
        SetEdgeRadioButton(_settings.Edge);
        UpdateTitleFromUrl(_settings.Url);
        ApplyEdgeLayout(_settings.Edge);
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _appBar?.Unregister();
        _trayIcon?.Dispose();
    }

    // ── Monitor helpers ───────────────────────────────────────────────────────

    /// <summary>
    /// Returns monitors sorted stably: primary first, then left-to-right.
    /// This order is used for MonitorIndex storage.
    /// </summary>
    private static WinForms.Screen[] GetSortedScreens() =>
        [.. WinForms.Screen.AllScreens.OrderBy(s => s.Primary ? 0 : 1).ThenBy(s => s.Bounds.Left)];

    private static WinForms.Screen ScreenFromIndex(int idx)
    {
        var screens = GetSortedScreens();
        return (idx >= 0 && idx < screens.Length) ? screens[idx] : WinForms.Screen.PrimaryScreen!;
    }

    private void PopulateMonitors()
    {
        CmbMonitor.Items.Clear();
        var screens = GetSortedScreens();
        for (int i = 0; i < screens.Length; i++)
        {
            var s      = screens[i];
            var b      = s.Bounds;
            var pct    = AppBarHelper.GetScreenDpi(s) * 100 / 96;
            var label  = s.Primary
                ? $"Primary ({b.Width}×{b.Height} @ {pct}%)"
                : $"Monitor {i + 1} ({b.Width}×{b.Height} @ {pct}%)";
            CmbMonitor.Items.Add(label);
        }
        CmbMonitor.SelectedIndex = Math.Clamp(_settings.MonitorIndex, 0, screens.Length - 1);
    }

    // ── Edge layout (drag handle dock + cursor) ───────────────────────────────

    private void ApplyEdgeLayout(AppEdge edge)
    {
        var isVertical = edge is AppEdge.Left or AppEdge.Right;

        // Drag handle sits on the *inner* edge of the dock
        var dock = edge switch
        {
            AppEdge.Right  => Dock.Left,
            AppEdge.Left   => Dock.Right,
            AppEdge.Top    => Dock.Bottom,
            AppEdge.Bottom => Dock.Top,
            _              => Dock.Left
        };
        DockPanel.SetDock(DragHandle, dock);

        // Reset both dimensions; set only the relevant one to 5px
        DragHandle.Width  = isVertical ? 5 : double.NaN;
        DragHandle.Height = isVertical ? double.NaN : 5;

        DragHandle.Cursor = isVertical
            ? WinInput.Cursors.SizeWE
            : WinInput.Cursors.SizeNS;

        // Update thickness label to match current orientation
        LblThickness.Text = isVertical ? "Width (px)" : "Height (px)";
    }

    // ── Title bar buttons ─────────────────────────────────────────────────────

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        var isOpen = SettingsPanel.Visibility == Visibility.Visible;
        if (!isOpen)
        {
            // Refresh fields before showing
            PopulateMonitors();
            TxtUrl.Text             = _settings.Url;
            TxtWidth.Text           = ((int)_settings.ThicknessDip).ToString();
            ChkAutoStart.IsChecked  = IsAutoStartEnabled();
            SetEdgeRadioButton(_settings.Edge);
            TxtError.Visibility     = Visibility.Collapsed;
        }
        SettingsPanel.Visibility = isOpen ? Visibility.Collapsed : Visibility.Visible;
    }

    // ── Settings panel ────────────────────────────────────────────────────────

    private void BtnApply_Click(object sender, RoutedEventArgs e) => ApplySettings();

    private void BtnCancelSettings_Click(object sender, RoutedEventArgs e)
        => SettingsPanel.Visibility = Visibility.Collapsed;

    private void TxtUrl_KeyDown(object sender, WinInput.KeyEventArgs e)
    {
        if (e.Key == WinInput.Key.Return) ApplySettings();
    }

    private void ApplySettings()
    {
        TxtError.Visibility = Visibility.Collapsed;

        // Validate URL
        var rawUrl = TxtUrl.Text.Trim();
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            ShowError("Enter a valid URL starting with http:// or https://");
            return;
        }

        // Validate thickness
        if (!double.TryParse(TxtWidth.Text.Trim(), out var newThick) || newThick < MinThicknessDip)
        {
            ShowError($"Thickness must be ≥ {(int)MinThicknessDip} px.");
            return;
        }

        // Validate monitor selection
        var screens = GetSortedScreens();
        var monIdx  = CmbMonitor.SelectedIndex;
        if (monIdx < 0 || monIdx >= screens.Length)
        {
            ShowError("Select a valid monitor.");
            return;
        }

        // Max thickness = half of the relevant screen dimension
        var screen    = screens[monIdx];
        var newEdge   = GetSelectedEdge();
        var isVertical = newEdge is AppEdge.Left or AppEdge.Right;
        var maxThickPx = isVertical ? screen.Bounds.Width / 2 : screen.Bounds.Height / 2;
        var maxThickDip = maxThickPx / (AppBarHelper.GetScreenDpi(screen) / 96.0);
        if (newThick > maxThickDip)
        {
            ShowError($"Thickness must be ≤ {(int)maxThickDip} px for the selected monitor/edge.");
            return;
        }

        // Apply URL
        if (rawUrl != _settings.Url)
        {
            _settings.Url = rawUrl;
            WebView.Source = uri;
            UpdateTitleFromUrl(rawUrl);
        }

        // Apply monitor / edge / thickness (re-registers AppBar if anything changed)
        var changed = monIdx != _settings.MonitorIndex
                   || newEdge != _settings.Edge
                   || Math.Abs(newThick - _settings.ThicknessDip) > 0.5;

        if (changed)
        {
            _settings.MonitorIndex = monIdx;
            _settings.Edge         = newEdge;
            _settings.ThicknessDip = newThick;
            _appBar?.Update(screen, newEdge, newThick);
            ApplyEdgeLayout(newEdge);
        }

        _settings.Save();
        SettingsPanel.Visibility = Visibility.Collapsed;
    }

    private void ShowError(string msg)
    {
        TxtError.Text       = msg;
        TxtError.Visibility = Visibility.Visible;
    }

    private void UpdateTitleFromUrl(string url)
    {
        try
        {
            var host = new Uri(url).Host.Replace("www.", "");
            TitleText.Text    = host;
            TitleText.ToolTip = url;
        }
        catch { TitleText.Text = "Web Dock"; }
    }

    // ── Edge compass helpers ──────────────────────────────────────────────────

    private AppEdge GetSelectedEdge()
    {
        if (RbLeft.IsChecked   == true) return AppEdge.Left;
        if (RbTop.IsChecked    == true) return AppEdge.Top;
        if (RbBottom.IsChecked == true) return AppEdge.Bottom;
        return AppEdge.Right;
    }

    private void SetEdgeRadioButton(AppEdge edge)
    {
        RbLeft.IsChecked   = edge == AppEdge.Left;
        RbTop.IsChecked    = edge == AppEdge.Top;
        RbRight.IsChecked  = edge == AppEdge.Right;
        RbBottom.IsChecked = edge == AppEdge.Bottom;
    }

    // ── Auto-start ────────────────────────────────────────────────────────────

    private void AutoStart_Changed(object sender, RoutedEventArgs e)
    {
        if (ChkAutoStart.IsChecked == true) EnableAutoStart();
        else                                DisableAutoStart();
    }

    private static bool IsAutoStartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(AutoStartRegKey);
        return key?.GetValue(AutoStartName) != null;
    }

    private static void EnableAutoStart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(AutoStartRegKey, writable: true);
        var exe = Environment.ProcessPath
                  ?? System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName;
        key?.SetValue(AutoStartName, $"\"{exe}\"");
    }

    private static void DisableAutoStart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(AutoStartRegKey, writable: true);
        key?.DeleteValue(AutoStartName, throwOnMissingValue: false);
    }

    // ── System tray ───────────────────────────────────────────────────────────

    private void SetupTrayIcon()
    {
        _trayIcon = new WinForms.NotifyIcon
        {
            Text    = "Web Dock",
            Icon    = System.Drawing.SystemIcons.Application,
            Visible = true
        };

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Settings", null, (_, _) =>
            Dispatcher.Invoke(() => BtnSettings_Click(this, new RoutedEventArgs())));
        menu.Items.Add("-");
        menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(Close));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() =>
        {
            Activate();
            WebView.Focus();
        });
    }

    // ── Drag-to-resize ────────────────────────────────────────────────────────

    private void DragHandle_MouseDown(object sender, WinInput.MouseButtonEventArgs e)
    {
        if (e.LeftButton != WinInput.MouseButtonState.Pressed || _appBar is null) return;

        _isDragging        = true;
        _dragStartThickPx  = _appBar.ThicknessPx;
        GetCursorPos(out _dragStartPos);

        ((UIElement)sender).CaptureMouse();
        e.Handled = true;
    }

    private void DragHandle_MouseMove(object sender, WinInput.MouseEventArgs e)
    {
        if (!_isDragging || _appBar is null) return;

        GetCursorPos(out var pt);
        var newThickPx = ClampThicknessPx(_dragStartThickPx + DragDelta(pt));
        _appBar.Preview(newThickPx);
    }

    private void DragHandle_MouseUp(object sender, WinInput.MouseButtonEventArgs e)
    {
        if (!_isDragging || _appBar is null) return;
        _isDragging = false;
        ((UIElement)sender).ReleaseMouseCapture();

        GetCursorPos(out var pt);
        var newThickPx  = ClampThicknessPx(_dragStartThickPx + DragDelta(pt));
        var screen      = _appBar.TargetScreen;
        var newThickDip = newThickPx / (AppBarHelper.GetScreenDpi(screen) / 96.0);

        _settings.ThicknessDip = newThickDip;
        _appBar.Update(screen, _settings.Edge, newThickDip);
        _settings.Save();

        TxtWidth.Text = ((int)newThickDip).ToString();
    }

    /// <summary>
    /// Returns the signed delta in physical pixels that should be ADDED to the thickness,
    /// accounting for which edge the handle is on.
    /// </summary>
    private int DragDelta(POINT current) => _settings.Edge switch
    {
        AppEdge.Right  => _dragStartPos.X - current.X,  // drag left  → wider
        AppEdge.Left   => current.X - _dragStartPos.X,  // drag right → wider
        AppEdge.Top    => current.Y - _dragStartPos.Y,  // drag down  → taller
        AppEdge.Bottom => _dragStartPos.Y - current.Y,  // drag up    → taller
        _              => 0
    };

    private int ClampThicknessPx(int thickPx)
    {
        if (_appBar is null) return thickPx;
        var screen = _appBar.TargetScreen;
        var minPx  = (int)(MinThicknessDip * AppBarHelper.GetScreenDpi(screen) / 96.0);
        var maxPx  = _appBar.IsVerticalEdge
            ? screen.Bounds.Width  / 2
            : screen.Bounds.Height / 2;
        return Math.Clamp(thickPx, minPx, maxPx);
    }
}
