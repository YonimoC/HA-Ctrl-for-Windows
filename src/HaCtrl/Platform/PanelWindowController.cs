using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using WinUIEx.Messaging;

namespace HaCtrl.Platform;

public enum PanelAnchorMode
{
    Tray,
    Cursor
}

/// <summary>
/// Manages panel window sizing, tray/MyDockFinder anchoring, blur-to-hide,
/// global hotkey (Ctrl+Alt+H), and power/unlock reconnect hooks.
/// </summary>
public sealed class PanelWindowController : IDisposable
{
    public const double PanelCardWidthDip = 380;
    public const double PanelMinHeightDip = 200;
    public const double PanelMaxHeightDip = 540;
    public const double ShadowMarginDip = 22;
    public const double AnchorGapDip = 6;
    private const double TrustBoundsDistanceDip = 140;
    private const int HotkeyId = 0x4841;
    private const long HideDebounceMs = 220;

    private readonly IntPtr _hwnd;
    private readonly AppWindow _appWindow;
    private readonly CursorTracker _cursorTracker;
    private readonly TrayIconService _tray;
    private readonly WindowMessageMonitor _monitor;
    private readonly uint _singleInstanceShowMsg;

    private sealed record AnchorState(ScreenPoint Point, int ItemHeightPx, bool ShowBelow);

    private AnchorState? _anchor;
    private double _cardHeightDip = 440;
    private long _lastHiddenAt;
    private bool _isVisible;
    private bool _wtsRegistered;
    private bool _hotkeyRegistered;
    private bool _disposed;

    public bool IsPinned { get; set; }
    public bool IsVisible => _isVisible;
    public double CurrentCardHeightDip => _cardHeightDip;

    public event Action? PanelShowing;
    public event Action? PanelShown;
    public event Action? PanelHidden;
    public event Action? ReconnectNeeded;
    public event Action<double, double, double>? GeometryChanged;

    public PanelWindowController(
        IntPtr hwnd,
        AppWindow appWindow,
        CursorTracker cursorTracker,
        TrayIconService tray,
        uint singleInstanceShowMsg)
    {
        _hwnd = hwnd;
        _appWindow = appWindow;
        _cursorTracker = cursorTracker;
        _tray = tray;
        _singleInstanceShowMsg = singleInstanceShowMsg;

        ConfigureToolWindowChrome();

        _monitor = new WindowMessageMonitor(hwnd);
        _monitor.WindowMessageReceived += OnWindowMessageReceived;

        NativeMethods.SetWindowPos(
            _hwnd,
            IntPtr.Zero,
            0, 0, 0, 0,
            NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

        FrostedGlassBackdrop.ApplyDwmTransparency(_hwnd);

        _hotkeyRegistered = NativeMethods.RegisterHotKey(
            _hwnd,
            HotkeyId,
            NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
            NativeMethods.VK_H);

        _wtsRegistered = NativeMethods.WTSRegisterSessionNotification(_hwnd, NativeMethods.NOTIFY_FOR_THIS_SESSION);
    }

    private void ConfigureToolWindowChrome()
    {
        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
        // AppWindow.IsShownInSwitchers throws NotImplementedException in unpackaged WinUI 3;
        // WS_EX_TOOLWINDOW + clearing WS_EX_APPWINDOW below hides it from Taskbar & Alt-Tab.

        nint style = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE);
        long cleanStyle = (style.ToInt64() & ~(NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME | NativeMethods.WS_BORDER | NativeMethods.WS_DLGFRAME | NativeMethods.WS_SYSMENU))
                          | NativeMethods.WS_POPUP;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE, unchecked((IntPtr)cleanStyle));

        nint exStyle = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        long next = (exStyle.ToInt64() | NativeMethods.WS_EX_TOOLWINDOW)
                    & ~(NativeMethods.WS_EX_APPWINDOW | NativeMethods.WS_EX_WINDOWEDGE | NativeMethods.WS_EX_CLIENTEDGE | NativeMethods.WS_EX_DLGMODALFRAME);
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, unchecked((IntPtr)next));
    }

    public double CurrentScale()
    {
        uint dpi = NativeMethods.GetDpiForWindow(_hwnd);
        return dpi > 0 ? dpi / 96.0 : 1.0;
    }

    public void Toggle(PanelAnchorMode mode = PanelAnchorMode.Tray)
    {
        bool actuallyVisible = _isVisible && NativeMethods.IsWindowVisible(_hwnd);
        if (actuallyVisible)
        {
            Hide();
        }
        else if (Environment.TickCount64 - _lastHiddenAt > HideDebounceMs)
        {
            Show(mode);
        }
    }

    public void Show(PanelAnchorMode mode = PanelAnchorMode.Tray)
    {
        if (_disposed) return;

        ReconnectNeeded?.Invoke();
        PanelShowing?.Invoke();

        if (mode == PanelAnchorMode.Cursor)
            PositionAtCursor();
        else
            PositionForTray();

        _isVisible = true;
        ApplyWindowBounds();
        FrostedGlassBackdrop.ApplyDwmTransparency(_hwnd);

        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOW);
        NativeMethods.SetForegroundWindow(_hwnd);
        PanelShown?.Invoke();
    }

    public void Hide()
    {
        if (!_isVisible && !_appWindow.IsVisible) return;
        _lastHiddenAt = Environment.TickCount64;
        IsPinned = false;
        _isVisible = false;
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_HIDE);
        PanelHidden?.Invoke();
    }

    public void ResizeToContentHeight(double desiredCardHeightDip)
    {
        double clamped = Math.Clamp(Math.Ceiling(desiredCardHeightDip), PanelMinHeightDip, PanelMaxHeightDip);
        if (Math.Abs(_cardHeightDip - clamped) < 4)
            return;

        _cardHeightDip = clamped;
        ApplyWindowBounds();
    }

    public void PositionForTray()
    {
        ScreenPoint cursor = _cursorTracker.LastClickPoint();
        double scale = CurrentScale();
        int trustDistancePx = (int)Math.Round(TrustBoundsDistanceDip * scale);

        bool hasBounds = _tray.TryGetBounds(out var bounds);
        bool usable = hasBounds && IsOnScreen(bounds);
        int boundsCenterX = bounds.Left + bounds.Width / 2;

        bool trustBounds = usable &&
                           Math.Abs(boundsCenterX - cursor.X) <= trustDistancePx &&
                           Math.Abs(bounds.Top - cursor.Y) <= trustDistancePx;

        ScreenPoint point = trustBounds
            ? new ScreenPoint(boundsCenterX, bounds.Top)
            : cursor;

        var workArea = GetWorkAreaForPoint(point);
        bool showBelow = point.Y < workArea.Top + workArea.Height / 2;

        // If a top bar like MyDockFinder reserves desktop workArea and the click landed
        // inside that bar, anchor at workArea.Top so the panel sits neatly right below the bar.
        if (!trustBounds && showBelow && point.Y < workArea.Top)
        {
            point = point with { Y = workArea.Top };
        }

        _anchor = new AnchorState(point, trustBounds ? bounds.Height : 0, showBelow);
    }

    public void PositionAtCursor()
    {
        ScreenPoint cursor = CursorTracker.ReadSystemCursor();
        var workArea = GetWorkAreaForPoint(cursor);
        bool showBelow = cursor.Y < workArea.Top + workArea.Height / 2;
        _anchor = new AnchorState(cursor, 0, showBelow);
    }

    private void ApplyWindowBounds()
    {
        if (_anchor is null)
            PositionAtCursor();

        var anchor = _anchor!;
        double scale = CurrentScale();
        int marginPx = (int)Math.Round(ShadowMarginDip * scale);
        int gapPx = (int)Math.Round(AnchorGapDip * scale);
        int edgePadPx = (int)Math.Round(8 * scale);

        double totalWidthDip = PanelCardWidthDip + ShadowMarginDip * 2;
        double totalHeightDip = _cardHeightDip + ShadowMarginDip * 2;
        int winW = (int)Math.Round(totalWidthDip * scale);
        int winH = (int)Math.Round(totalHeightDip * scale);
        int cardW = winW - marginPx * 2;
        int cardH = winH - marginPx * 2;

        var workArea = GetWorkAreaForPoint(anchor.Point);

        int cardX = anchor.Point.X - cardW / 2;
        int cardY = anchor.ShowBelow
            ? anchor.Point.Y + anchor.ItemHeightPx + gapPx
            : anchor.Point.Y - cardH - gapPx;

        if (cardY + cardH > workArea.Bottom - edgePadPx && anchor.ShowBelow)
            cardY = workArea.Bottom - cardH - edgePadPx;

        int maxCardX = Math.Max(workArea.Left + edgePadPx, workArea.Right - cardW - edgePadPx);
        int maxCardY = Math.Max(workArea.Top + edgePadPx, workArea.Bottom - cardH - edgePadPx);

        cardX = Math.Clamp(cardX, workArea.Left + edgePadPx, maxCardX);
        cardY = Math.Clamp(cardY, workArea.Top + edgePadPx, maxCardY);

        int winX = cardX - marginPx;
        int winY = cardY - marginPx;

        NativeMethods.SetWindowPos(
            _hwnd,
            NativeMethods.HWND_TOPMOST,
            winX,
            winY,
            winW,
            winH,
            NativeMethods.SWP_NOACTIVATE);

        GeometryChanged?.Invoke(totalWidthDip, totalHeightDip, scale);
    }

    private static NativeMethods.RECT GetWorkAreaForPoint(ScreenPoint pt)
    {
        var nativePt = new NativeMethods.POINT { X = pt.X, Y = pt.Y };
        IntPtr monitor = NativeMethods.MonitorFromPoint(nativePt, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (monitor != IntPtr.Zero && NativeMethods.GetMonitorInfoW(monitor, ref info))
            return info.rcWork;

        return new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1040 };
    }

    private static bool IsOnScreen(NativeMethods.RECT rect)
    {
        bool found = false;
        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr _, ref NativeMethods.RECT _, IntPtr _) =>
        {
            var info = new NativeMethods.MONITORINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.MONITORINFO>() };
            if (NativeMethods.GetMonitorInfoW(hMon, ref info))
            {
                var b = info.rcMonitor;
                if (rect.Left >= b.Left - 4 &&
                    rect.Top >= b.Top - 4 &&
                    rect.Right <= b.Right + 4 &&
                    rect.Bottom <= b.Bottom + 4)
                {
                    found = true;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private void OnWindowMessageReceived(object? sender, WindowMessageEventArgs e)
    {
        if (_singleInstanceShowMsg != 0 && e.Message.MessageId == _singleInstanceShowMsg)
        {
            Show(PanelAnchorMode.Tray);
            return;
        }

        switch (e.Message.MessageId)
        {
            case NativeMethods.WM_NCCALCSIZE:
                if (e.Message.WParam != 0)
                {
                    e.Result = 0;
                    e.Handled = true;
                }
                break;

            case NativeMethods.WM_ACTIVATE:
                int activeState = unchecked((int)((long)e.Message.WParam & 0xFFFF));
                if (activeState == NativeMethods.WA_INACTIVE && _isVisible && !IsPinned)
                    Hide();
                break;

            case NativeMethods.WM_HOTKEY:
                if (unchecked((int)e.Message.WParam) == HotkeyId)
                    Toggle(PanelAnchorMode.Cursor);
                break;

            case NativeMethods.WM_POWERBROADCAST:
                int pbt = unchecked((int)e.Message.WParam);
                if (pbt is NativeMethods.PBT_APMRESUMEAUTOMATIC or NativeMethods.PBT_APMRESUMESUSPEND)
                    ReconnectNeeded?.Invoke();
                break;

            case NativeMethods.WM_WTSSESSION_CHANGE:
                if (unchecked((int)e.Message.WParam) == NativeMethods.WTS_SESSION_UNLOCK)
                    ReconnectNeeded?.Invoke();
                break;

            case NativeMethods.WM_DISPLAYCHANGE:
            case NativeMethods.WM_DPICHANGED:
                if (_isVisible)
                    ApplyWindowBounds();
                break;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _monitor.Dispose();
        if (_hotkeyRegistered)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
            _hotkeyRegistered = false;
        }
        if (_wtsRegistered)
        {
            NativeMethods.WTSUnRegisterSessionNotification(_hwnd);
            _wtsRegistered = false;
        }
    }
}
