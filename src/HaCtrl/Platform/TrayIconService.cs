using HaCtrl.Core.Storage;
using Microsoft.Win32;
using WinUIEx.Messaging;

namespace HaCtrl.Platform;

public sealed class TrayIconService : IDisposable
{
    private const uint TrayId = 1;
    private const uint MenuOpenPanel = 1001;
    private const uint MenuReconnect = 1002;
    private const uint MenuAutoStart = 1003;
    private const uint MenuExit = 1004;
    private const long RightClickGuardMs = 800;

    private readonly IntPtr _hwnd;
    private readonly WindowMessageMonitor _monitor;
    private readonly uint _taskbarCreatedMsg;

    private IntPtr _iconHandle;
    private bool _added;
    private bool _disposed;
    private long _menuOpenedAt;
    private bool? _lastLightTaskbar;
    private uint _lastIconDpi;

    public event Action? OpenRequested;
    public event Action? LeftClickRequested;
    public event Action? ReconnectRequested;
    public event Action? ExitRequested;

    public TrayIconService(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _taskbarCreatedMsg = NativeMethods.RegisterWindowMessageW("TaskbarCreated");
        _monitor = new WindowMessageMonitor(hwnd);
        _monitor.WindowMessageReceived += OnWindowMessageReceived;

        ReloadIcon();
        AddTrayIcon();
    }

    internal bool TryGetBounds(out NativeMethods.RECT rect)
    {
        var id = new NativeMethods.NOTIFYICONIDENTIFIER
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.NOTIFYICONIDENTIFIER>(),
            hWnd = _hwnd,
            uID = TrayId
        };
        int hr = NativeMethods.Shell_NotifyIconGetRect(ref id, out rect);
        return hr == 0 && rect.Width > 0 && rect.Height > 0;
    }

    public void RefreshThemeIcon()
    {
        if (_disposed) return;

        bool isLight = IsSystemLightTaskbar();
        uint dpi = NativeMethods.GetDpiForWindow(_hwnd);
        if (dpi == 0) dpi = 96;

        if (_iconHandle != IntPtr.Zero && _lastLightTaskbar == isLight && _lastIconDpi == dpi)
            return;

        ReloadIcon(isLight, dpi);
        if (_added)
        {
            var data = CreateNotifyIconData(NativeMethods.NIF_ICON);
            NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
        }
    }

    private void AddTrayIcon()
    {
        var data = CreateNotifyIconData(
            NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP | NativeMethods.NIF_SHOWTIP);
        _added = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_ADD, ref data);
    }

    private void RemoveTrayIcon()
    {
        if (!_added) return;
        var data = new NativeMethods.NOTIFYICONDATA
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = TrayId
        };
        NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_DELETE, ref data);
        _added = false;
    }

    private NativeMethods.NOTIFYICONDATA CreateNotifyIconData(uint flags)
    {
        return new NativeMethods.NOTIFYICONDATA
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = TrayId,
            uFlags = flags,
            uCallbackMessage = NativeMethods.WM_TRAYICON,
            hIcon = _iconHandle,
            szTip = "HA Ctrl"
        };
    }

    private void ReloadIcon(bool? lightOverride = null, uint? dpiOverride = null)
    {
        if (_iconHandle != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(_iconHandle);
            _iconHandle = IntPtr.Zero;
        }

        bool isLight = lightOverride ?? IsSystemLightTaskbar();
        uint dpi = dpiOverride ?? NativeMethods.GetDpiForWindow(_hwnd);
        if (dpi == 0) dpi = 96;

        string iconFile = isLight ? "tray-dark.ico" : "tray-light.ico";
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", iconFile);
        if (!File.Exists(path))
            path = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");

        if (File.Exists(path))
        {
            int cx = NativeMethods.GetSystemMetricsForDpi(NativeMethods.SM_CXICON, dpi);
            int cy = NativeMethods.GetSystemMetricsForDpi(NativeMethods.SM_CYICON, dpi);

            if (cx > 0 && cy > 0)
            {
                _iconHandle = NativeMethods.LoadImageW(
                    IntPtr.Zero,
                    path,
                    NativeMethods.IMAGE_ICON,
                    cx,
                    cy,
                    NativeMethods.LR_LOADFROMFILE);
            }

            if (_iconHandle == IntPtr.Zero)
            {
                _iconHandle = NativeMethods.LoadImageW(
                    IntPtr.Zero,
                    path,
                    NativeMethods.IMAGE_ICON,
                    0,
                    0,
                    NativeMethods.LR_LOADFROMFILE | NativeMethods.LR_DEFAULTSIZE);
            }
        }

        _lastLightTaskbar = isLight;
        _lastIconDpi = dpi;
    }

    private static bool IsSystemLightTaskbar()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                writable: false);
            if (key?.GetValue("SystemUsesLightTheme") is int val)
                return val != 0;
        }
        catch
        {
            // Default to dark menu bar / MDF style icon.
        }
        return false;
    }

    private void OnWindowMessageReceived(object? sender, WindowMessageEventArgs e)
    {
        if (e.Message.MessageId == _taskbarCreatedMsg && _taskbarCreatedMsg != 0)
        {
            AddTrayIcon();
            return;
        }

        if (e.Message.MessageId == NativeMethods.WM_SETTINGCHANGE ||
            e.Message.MessageId == NativeMethods.WM_DPICHANGED)
        {
            RefreshThemeIcon();
            return;
        }

        if (e.Message.MessageId != NativeMethods.WM_TRAYICON)
            return;

        int subMsg = unchecked((int)((long)e.Message.LParam & 0xFFFF));
        switch (subMsg)
        {
            case NativeMethods.WM_RBUTTONUP:
                _menuOpenedAt = Environment.TickCount64;
                ShowContextMenu();
                break;

            case NativeMethods.WM_LBUTTONUP:
                // Some bars (including MyDockFinder) forward a right-click as a left-click too.
                if (Environment.TickCount64 - _menuOpenedAt < RightClickGuardMs)
                    return;
                LeftClickRequested?.Invoke();
                break;
        }
    }

    private void ShowContextMenu()
    {
        IntPtr menu = NativeMethods.CreatePopupMenu();
        if (menu == IntPtr.Zero) return;

        try
        {
            bool autoStart = StartupManager.IsEnabled();
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, MenuOpenPanel, "打开面板");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, MenuReconnect, "重新连接");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_SEPARATOR, 0, null);
            NativeMethods.AppendMenuW(
                menu,
                NativeMethods.MF_STRING | (autoStart ? NativeMethods.MF_CHECKED : 0u),
                MenuAutoStart,
                "开机自动启动");
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_SEPARATOR, 0, null);
            NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, MenuExit, "退出");

            NativeMethods.GetCursorPos(out var pt);
            NativeMethods.SetForegroundWindow(_hwnd);

            int selected = NativeMethods.TrackPopupMenuEx(
                menu,
                NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_RETURNCMD | NativeMethods.TPM_NONOTIFY,
                pt.X,
                pt.Y,
                _hwnd,
                IntPtr.Zero);

            // Standard Win32 pattern so the menu closes cleanly on outside clicks.
            NativeMethods.PostMessageW(_hwnd, 0, IntPtr.Zero, IntPtr.Zero);

            switch ((uint)selected)
            {
                case MenuOpenPanel:
                    OpenRequested?.Invoke();
                    break;
                case MenuReconnect:
                    ReconnectRequested?.Invoke();
                    break;
                case MenuAutoStart:
                    StartupManager.SetEnabled(!autoStart);
                    break;
                case MenuExit:
                    ExitRequested?.Invoke();
                    break;
            }
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _monitor.Dispose();
        RemoveTrayIcon();
        if (_iconHandle != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(_iconHandle);
            _iconHandle = IntPtr.Zero;
        }
    }
}
