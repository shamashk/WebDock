using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WinScreen = System.Windows.Forms.Screen;

namespace WebDock;

/// <summary>
/// Registers a WPF window as a Windows AppBar on any monitor edge.
///
/// DPI note: SHAppBarMessage and Screen.Bounds use virtual-screen PHYSICAL pixels.
/// WPF Window.Left/Top/Width/Height use logical units (physical ÷ system-DPI-scale).
/// We convert by dividing physical values by SystemDpiScale before assigning to WPF properties.
/// </summary>
internal sealed class AppBarHelper
{
    // ── SHAppBarMessage codes ──────────────────────────────────────────────────
    private const uint ABM_NEW               = 0;
    private const uint ABM_REMOVE            = 1;
    private const uint ABM_QUERYPOS          = 2;
    private const uint ABM_SETPOS            = 3;
    private const uint ABM_ACTIVATE          = 6;
    private const uint ABM_WINDOWPOSCHANGED  = 9;

    // ── AppBar shell callback notifications (wParam of CallbackMsg) ───────────
    private const int ABN_POSCHANGED    = 1;   // taskbar/appbar moved — re-stake our claim
    private const int ABN_FULLSCREENAPP = 2;   // full-screen app toggled

    // ── Win32 window messages ─────────────────────────────────────────────────
    private const int WM_ACTIVATE         = 0x0006;
    private const int WM_WINDOWPOSCHANGED = 0x0047;

    // ── SetWindowPos flags (Z-order maintenance only) ─────────────────────────
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE     = 0x0001;
    private const uint SWP_NOMOVE     = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;

    // ── P/Invoke ──────────────────────────────────────────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public uint   cbSize;
        public IntPtr hWnd;
        public uint   uCallbackMessage;
        public uint   uEdge;
        public RECT   rc;
        public int    lParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONPOINT { public int X, Y; }

    [DllImport("shell32.dll")]
    private static extern uint SHAppBarMessage(uint dwMessage, ref APPBARDATA d);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern uint RegisterWindowMessage(string msg);

    // Used only for HWND_TOPMOST maintenance (SWP_NOMOVE | SWP_NOSIZE — no repositioning).
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(MONPOINT pt, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType,
        out uint dpiX, out uint dpiY);

    // ── DPI helper (public so MainWindow can use it) ──────────────────────────

    /// <summary>Returns the effective DPI for the monitor that contains the given Screen.</summary>
    internal static int GetScreenDpi(WinScreen screen)
    {
        var b  = screen.Bounds;
        var pt = new MONPOINT { X = b.Left + b.Width / 2, Y = b.Top + b.Height / 2 };
        var hMon = MonitorFromPoint(pt, 2 /* MONITOR_DEFAULTTONEAREST */);
        if (GetDpiForMonitor(hMon, 0 /* MDT_EFFECTIVE_DPI */, out var dpiX, out _) == 0
            && dpiX > 0)
            return (int)dpiX;
        return 96; // safe fallback
    }

    // ── State ─────────────────────────────────────────────────────────────────

    // Unique per-app message ID — prevents AppBar callbacks clashing with other registered apps.
    private static readonly uint CallbackMsg =
        RegisterWindowMessage("WebDock_AppBar_Callback_v1");

    private readonly Window _window;
    private WinScreen       _screen;
    private AppEdge         _edge;
    private double          _thicknessDip;
    private bool            _registered;

    // Re-entrancy guard: prevents ABN_POSCHANGED (fired by the shell in response to our own
    // ABM_SETPOS / WM_WINDOWPOSCHANGED) from calling SetPosition while we are already inside it.
    private bool _inSetPosition;

    private HwndSource? _hwndSource;

    // ── Constructor ───────────────────────────────────────────────────────────

    public AppBarHelper(Window window, WinScreen screen, AppEdge edge, double thicknessDip)
    {
        _window       = window;
        _screen       = screen;
        _edge         = edge;
        _thicknessDip = thicknessDip;
    }

    // ── Public surface ────────────────────────────────────────────────────────

    public WinScreen TargetScreen   => _screen;
    public bool      IsVerticalEdge => _edge is AppEdge.Left or AppEdge.Right;

    /// <summary>Current thickness in physical pixels on the target screen.</summary>
    public int ThicknessPx => ToPhysicalPx(_thicknessDip);

    public void Register()
    {
        var hwnd = new WindowInteropHelper(_window).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);
        SetPosition(hwnd, isNew: true);
        _registered = true;
    }

    /// <summary>
    /// Changes monitor, edge, and/or thickness. Removes the old AppBar registration,
    /// moves to the new position, and re-registers — all in one safe sequence.
    /// </summary>
    public void Update(WinScreen screen, AppEdge edge, double thicknessDip)
    {
        var hwnd = new WindowInteropHelper(_window).Handle;

        if (_registered)
        {
            // Set _registered = false BEFORE ABM_REMOVE.
            // The shell may deliver ABN_POSCHANGED synchronously during ABM_REMOVE;
            // the _registered guard in WndProc prevents a re-entrant SetPosition call
            // on a half-removed AppBar, which would produce a zeroed RECT and crash.
            _registered = false;
            var d = MakeData(hwnd);
            SHAppBarMessage(ABM_REMOVE, ref d);
        }

        _screen       = screen;
        _edge         = edge;
        _thicknessDip = thicknessDip;

        SetPosition(hwnd, isNew: true);
        _registered = true;
    }

    /// <summary>
    /// Visually resizes the window during drag WITHOUT touching the AppBar work area.
    /// Call Update() on mouse-up to commit the work-area change system-wide.
    /// </summary>
    public void Preview(int thicknessPx)
    {
        var (l, t, w, h) = CalcWindowRect(_screen.Bounds, thicknessPx);
        ApplyWindowRect(l, t, w, h);
    }

    public void Unregister()
    {
        if (!_registered) return;
        _registered = false;                    // guard before ABM_REMOVE (same reason as Update)
        var hwnd = new WindowInteropHelper(_window).Handle;
        var d = MakeData(hwnd);
        SHAppBarMessage(ABM_REMOVE, ref d);
        _hwndSource?.RemoveHook(WndProc);
    }

    // ── Core positioning ──────────────────────────────────────────────────────

    private void SetPosition(IntPtr hwnd, bool isNew)
    {
        // Re-entrancy guard: ABN_POSCHANGED can arrive while we are in here
        // (shell delivers it in response to our own ABM_SETPOS or WM_WINDOWPOSCHANGED).
        if (_inSetPosition) return;

        // Don't call ABM_QUERYPOS/SETPOS on an unregistered AppBar — it returns a
        // zeroed RECT, which would set Window.Height = 0 and crash WPF.
        if (!isNew && !_registered) return;

        _inSetPosition = true;
        try
        {
            var bounds  = _screen.Bounds;
            var thickPx = ThicknessPx;
            var (l, t, w, h) = CalcWindowRect(bounds, thickPx);

            // ── Step 1: move the HWND to the target monitor FIRST ─────────────
            // ABM_NEW uses the HWND's current monitor to decide which monitor's work
            // area to carve. If we register while still on the old monitor, the shell
            // may update the wrong monitor's work area.
            if (w > 0 && h > 0)
                ApplyWindowRect(l, t, w, h);

            // ── Step 2: register / reposition with the shell ──────────────────
            var d = MakeData(hwnd);
            d.uCallbackMessage = CallbackMsg;
            d.uEdge            = (uint)_edge;
            d.rc               = new RECT { left = l, top = t, right = l + w, bottom = t + h };

            if (isNew) SHAppBarMessage(ABM_NEW,      ref d);
                       SHAppBarMessage(ABM_QUERYPOS,  ref d);  // shell adjusts for taskbar etc.
                       SHAppBarMessage(ABM_SETPOS,    ref d);  // commit; updates work area

            // ── Step 3: apply shell-adjusted rect ─────────────────────────────
            // e.g. for Bottom edge the shell trims d.rc.bottom to sit above the Taskbar.
            var adjW = d.rc.right  - d.rc.left;
            var adjH = d.rc.bottom - d.rc.top;
            if (adjW > 0 && adjH > 0)
                ApplyWindowRect(d.rc.left, d.rc.top, adjW, adjH);
        }
        finally
        {
            _inSetPosition = false;
        }
    }

    // ── DPI conversion ────────────────────────────────────────────────────────

    private int ToPhysicalPx(double dip) => (int)(dip * GetScreenDpi(_screen) / 96.0);

    /// <summary>
    /// Converts a physical-pixel rect to WPF logical units and applies it to the window.
    /// Also re-asserts HWND_TOPMOST after every move, because WPF's internal SetWindowPos
    /// (called when Window.Left/Top/Width/Height are set) uses SWP_NOZORDER and can let
    /// other topmost windows render above us during a monitor transition.
    /// </summary>
    private void ApplyWindowRect(int left, int top, int width, int height)
    {
        // Guard: WPF throws if Width or Height is ≤ 0.
        if (width <= 0 || height <= 0) return;

        // Use the TARGET screen's DPI for the logical-unit conversion.
        // CompositionTarget.TransformToDevice.M11 (the old approach) reflects the monitor
        // the window is currently on, not where it is going — it is stale during cross-monitor
        // transitions. With the Per-Monitor V2 manifest, WPF interprets Window.Left/Width etc.
        // in the target monitor's DIP space, so dividing by the target monitor's DPI scale
        // is correct and avoids gaps / overlaps on mixed-DPI setups.
        var s = GetScreenDpi(_screen) / 96.0;
        _window.Left   = left   / s;
        _window.Top    = top    / s;
        _window.Width  = width  / s;
        _window.Height = height / s;

        // Re-assert HWND_TOPMOST. WPF sets it once via Window.Topmost = true, but
        // cross-monitor moves can lose it. SWP_NOMOVE | SWP_NOSIZE means this call
        // only touches Z-order, not position or size.
        var hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    // ── Geometry ──────────────────────────────────────────────────────────────

    private (int left, int top, int width, int height) CalcWindowRect(
        System.Drawing.Rectangle bounds, int thickPx) => _edge switch
    {
        AppEdge.Left   => (bounds.Left,               bounds.Top,              thickPx,       bounds.Height),
        AppEdge.Top    => (bounds.Left,               bounds.Top,              bounds.Width,  thickPx),
        AppEdge.Bottom => (bounds.Left,               bounds.Bottom - thickPx, bounds.Width,  thickPx),
        _              => (bounds.Right - thickPx,    bounds.Top,              thickPx,       bounds.Height), // Right
    };

    // ── WndProc ───────────────────────────────────────────────────────────────

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if ((uint)msg == CallbackMsg)
        {
            switch (wParam.ToInt32())
            {
                case ABN_POSCHANGED:
                    // Work area changed (taskbar moved, another appbar changed, etc.)
                    // Guard: only re-position if we are currently a registered AppBar.
                    // Without this guard, a callback arriving during ABM_REMOVE would call
                    // ABM_QUERYPOS on an unregistered bar → zeroed RECT → crash.
                    if (_registered)
                        SetPosition(hwnd, isNew: false);
                    break;

                case ABN_FULLSCREENAPP:
                    // Shell hides AppBars when a full-screen app opens.
                    // Re-activate when it closes (lParam = 0).
                    if (lParam == IntPtr.Zero)
                    {
                        var d = MakeData(hwnd);
                        SHAppBarMessage(ABM_ACTIVATE, ref d);
                    }
                    break;
            }
        }
        else if (msg == WM_ACTIVATE)
        {
            var d = MakeData(hwnd);
            SHAppBarMessage(ABM_ACTIVATE, ref d);
        }
        else if (msg == WM_WINDOWPOSCHANGED)
        {
            var d = MakeData(hwnd);
            SHAppBarMessage(ABM_WINDOWPOSCHANGED, ref d);
        }

        return IntPtr.Zero;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static APPBARDATA MakeData(IntPtr hwnd) => new()
    {
        cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
        hWnd   = hwnd
    };
}
