using HaCtrl.Core.HomeAssistant;
using HaCtrl.Core.Models;
using HaCtrl.Core.Storage;
using HaCtrl.Platform;
using HaCtrl.UI.Controls;
using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace HaCtrl;

public sealed partial class MainWindow : Window
{
    private static readonly SolidColorBrush ConnectedBrush = new(Color.FromArgb(0xFF, 0x30, 0xD1, 0x58));
    private static readonly SolidColorBrush ConnectingBrush = new(Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
    private static readonly SolidColorBrush ErrorBrush = new(Color.FromArgb(0xFF, 0xFF, 0x45, 0x3A));
    private static readonly SolidColorBrush DisconnectedBrush = new(Color.FromArgb(0xFF, 0x8E, 0x8E, 0x93));

    private readonly SingleInstanceGuard _singleInstance;
    private readonly ConfigStore _configStore = new();
    private readonly WindowsNetworkEnvironmentProvider _networkProvider = new();
    private readonly HaWebSocketClient _haClient;
    private readonly CursorTracker _cursorTracker = new();
    private readonly FrostedGlassBackdrop _backdrop = new();

    private readonly TrayIconService _tray;
    private readonly PanelWindowController _windowController;
    private readonly IntPtr _hwnd;

    private HollowDropShadowHelper? _shadow;
    private Microsoft.UI.Composition.CompositionRoundedRectangleGeometry? _panelClipGeometry;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _heightTimer;
    private bool _activatedOnce;
    private bool _isExiting;

    public ThemePalette Palette => ThemePalette.Current;
    public MainViewModel ViewModel { get; }

    public MainWindow(SingleInstanceGuard singleInstance, bool forceShowOnLaunch)
    {
        _singleInstance = singleInstance;
        _haClient = new HaWebSocketClient(_networkProvider);
        InitializeComponent();

        _hwnd = WindowNative.GetWindowHandle(this);
        ViewModel = new MainViewModel(_configStore, _haClient, DispatcherQueue, _networkProvider);

        _tray = new TrayIconService(_hwnd);
        _windowController = new PanelWindowController(
            _hwnd,
            AppWindow,
            _cursorTracker,
            _tray,
            _singleInstance.ShowMessageId);

        SystemBackdrop = _backdrop;

        _heightTimer = DispatcherQueue.CreateTimer();
        _heightTimer.Interval = TimeSpan.FromMilliseconds(90);
        _heightTimer.IsRepeating = false;
        _heightTimer.Tick += (_, _) => MeasureAndResize();

        WireEvents();
        ApplyInitialThemeAndStyle();

        _cursorTracker.Start();
        ViewModel.StartBackend();

        bool needsSetup = !ViewModel.HasServerConfigured || !ViewModel.HasSavedToken;
        if (forceShowOnLaunch || needsSetup)
        {
            ShowPanel(PanelAnchorMode.Cursor);
        }
    }

    public bool ShowBackButton => !ViewModel.IsHomeView;
    public bool ShowEditButton => ViewModel.IsHomeView && ViewModel.IsConnected;
    public bool ShowTileEditor => ViewModel.EditingItem is not null;
    public bool ShowDeviceDetail => ViewModel.DetailItem is not null;
    public string EditButtonLabel => ViewModel.IsEditMode ? "完成" : "编辑";

    public Brush EditButtonBackground =>
        ViewModel.IsEditMode ? Palette.PillActiveBackground : Palette.PillBackground;

    public Brush EditButtonForeground =>
        ViewModel.IsEditMode ? Palette.PillActiveForeground : Palette.PrimaryText;

    public Brush HeaderStatusDotBrush => ViewModel.Status switch
    {
        ConnectionStatus.Connected => ConnectedBrush,
        ConnectionStatus.Connecting => ConnectingBrush,
        ConnectionStatus.Error => ErrorBrush,
        _ => DisconnectedBrush
    };

    public Brush ConnectingIconBrush =>
        ViewModel.IsStatusError ? ErrorBrush : Palette.SecondaryText;

    public string ConnectingTitle => ViewModel.IsStatusError
        ? "连接失败"
        : ViewModel.ActiveRoute switch
        {
            ConnectionRoute.Internal => "正在连接（内网）…",
            ConnectionRoute.External => "正在连接（外网）…",
            _ => "正在连接…"
        };
    public string ConnectingSubtitle => ViewModel.StatusError ?? "正在读取服务器上的实体。";

    private void WireEvents()
    {
        RootGrid.Loaded += OnRootLoaded;
        PanelInnerGrid.SizeChanged += (_, _) => UpdatePanelInnerClip();
        AppWindow.Closing += (_, args) =>
        {
            if (!_isExiting)
            {
                args.Cancel = true;
                _windowController.Hide();
            }
        };

        _tray.OpenRequested += () => DispatcherQueue.TryEnqueue(() => ShowPanel(PanelAnchorMode.Tray));
        _tray.LeftClickRequested += () => DispatcherQueue.TryEnqueue(() => TogglePanel(PanelAnchorMode.Tray));
        _tray.ReconnectRequested += () => _haClient.Restart();
        _tray.ExitRequested += () => DispatcherQueue.TryEnqueue(ExitApplication);

        _windowController.PanelShowing += () => ViewModel.OnPanelShown();
        _windowController.PanelHidden += () => ViewModel.OnPanelHidden();
        _windowController.ReconnectNeeded += () => ViewModel.EnsureConnectedOnOpen();
        _windowController.GeometryChanged += (w, h, scale) =>
        {
            double radius = Palette.PanelCornerRadius.TopLeft;
            _backdrop.UpdateGeometry(w, h, PanelWindowController.ShadowMarginDip, radius, scale);
            _shadow?.UpdateGeometry(w, h, PanelWindowController.ShadowMarginDip, radius);
        };

        ViewModel.PinStateRequested += pinned => _windowController.IsPinned = pinned;
        ViewModel.HideRequested += () => _windowController.Hide();
        ViewModel.UiStyleChanged += style => ApplyThemeAndStyle(style);
        ViewModel.PropertyChanged += (_, e) =>
        {
            Bindings.Update();
            if (e.PropertyName is nameof(MainViewModel.CurrentView) or nameof(MainViewModel.ShowRoomFilter)
                or nameof(MainViewModel.ShowEmptyUnconfigured) or nameof(MainViewModel.ShowConnectingOrError)
                or nameof(MainViewModel.ShowEmptyDashboard) or nameof(MainViewModel.ShowDashboardList)
                or nameof(MainViewModel.DetailItem) or nameof(MainViewModel.EditingItem))
            {
                ScheduleMeasure();
            }
            if (e.PropertyName == nameof(MainViewModel.EditingItem) && ViewModel.EditingItem is not null)
            {
                EditorOverlay.Areas = ViewModel.Areas;
                EditorOverlay.Dashboard = ViewModel.Dashboard;
                EditorOverlay.PopulateFields();
            }
        };

        ViewModel.AreaGroupsRebuilt += () =>
        {
            RebuildAreaGroups();
            ScheduleMeasure();
        };

        ViewModel.AreaFiltersRebuilt += RebuildRoomFilters;
        Palette.PropertyChanged += (_, _) => Bindings.Update();
    }

    private void ApplyInitialThemeAndStyle()
    {
        bool isDark = Application.Current.RequestedTheme == ApplicationTheme.Dark;
        ApplyThemeAndStyle(ViewModel.UiStyle, isDark);
    }

    private void ApplyThemeAndStyle(UiStyle style, bool? darkOverride = null)
    {
        bool isDark = darkOverride ?? (RootGrid.ActualTheme == ElementTheme.Dark);
        Palette.Update(isDark, style);

        bool isMac = style == UiStyle.MacOs;
        _backdrop.SetEnabled(isMac);
        _backdrop.UpdateTheme(isDark);
        _shadow?.UpdateTheme(isDark);

        double radius = Palette.PanelCornerRadius.TopLeft;
        double scale = _windowController.CurrentScale();
        double w = PanelWindowController.PanelCardWidthDip + PanelWindowController.ShadowMarginDip * 2;
        double h = _windowController.CurrentCardHeightDip + PanelWindowController.ShadowMarginDip * 2;
        _backdrop.UpdateGeometry(w, h, PanelWindowController.ShadowMarginDip, radius, scale);
        _shadow?.UpdateGeometry(w, h, PanelWindowController.ShadowMarginDip, radius);
        UpdatePanelInnerClip();

        Bindings.Update();
    }

    private void ShowPanel(PanelAnchorMode mode)
    {
        if (!_activatedOnce)
        {
            if (mode == PanelAnchorMode.Cursor) _windowController.PositionAtCursor();
            else _windowController.PositionForTray();
        }
        EnsureActivated();
        _windowController.Show(mode);
        ScheduleMeasure();
    }

    private void TogglePanel(PanelAnchorMode mode)
    {
        if (!_activatedOnce)
        {
            ShowPanel(mode);
            return;
        }
        _windowController.Toggle(mode);
        if (_windowController.IsVisible)
            ScheduleMeasure();
    }

    private void EnsureActivated()
    {
        if (_activatedOnce) return;
        _activatedOnce = true;
        Activate();
    }

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        _shadow ??= new HollowDropShadowHelper(ShadowHost);
        ApplyThemeAndStyle(ViewModel.UiStyle, RootGrid.ActualTheme == ElementTheme.Dark);
        UpdatePanelInnerClip();
        RebuildRoomFilters();
        RebuildAreaGroups();
        ScheduleMeasure();
    }

    private void UpdatePanelInnerClip()
    {
        double w = PanelInnerGrid.ActualWidth;
        double h = PanelInnerGrid.ActualHeight;
        if (w <= 0 || h <= 0) return;

        float radius = (float)Math.Max(0, Palette.PanelCornerRadius.TopLeft - 1);
        if (_panelClipGeometry is null)
        {
            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(PanelInnerGrid);
            var compositor = visual.Compositor;
            _panelClipGeometry = compositor.CreateRoundedRectangleGeometry();
            visual.Clip = compositor.CreateGeometricClip(_panelClipGeometry);
        }

        _panelClipGeometry.Size = new System.Numerics.Vector2((float)w, (float)h);
        _panelClipGeometry.CornerRadius = new System.Numerics.Vector2(radius, radius);
    }

    private void OnRootActualThemeChanged(FrameworkElement sender, object args)
    {
        ApplyThemeAndStyle(ViewModel.UiStyle, RootGrid.ActualTheme == ElementTheme.Dark);
        RebuildRoomFilters();
    }

    private void RebuildRoomFilters()
    {
        RoomFilterPanel.Children.Clear();
        foreach (var chip in ViewModel.AreaFilters)
        {
            var btn = new Button
            {
                Content = chip.Name,
                Padding = new Thickness(10, 4, 10, 4),
                MinWidth = 0,
                MinHeight = 26,
                CornerRadius = new CornerRadius(13),
                BorderThickness = chip.IsSelected ? new Thickness(0) : new Thickness(1),
                BorderBrush = Palette.PillBorderBrush,
                FontSize = 11.5,
                FontWeight = chip.IsSelected
                    ? Microsoft.UI.Text.FontWeights.SemiBold
                    : Microsoft.UI.Text.FontWeights.Normal,
                Background = chip.IsSelected ? Palette.PillActiveBackground : Palette.PillBackground,
                Foreground = chip.IsSelected ? Palette.PillActiveForeground : Palette.PrimaryText
            };
            string? key = chip.AreaKey;
            btn.Click += (_, _) => ViewModel.SelectAreaFilter(key);
            RoomFilterPanel.Children.Add(btn);
        }
    }

    private void DetachAreaGroups()
    {
        foreach (var child in AreaGroupsPanel.Children)
        {
            if (child is IDetachableControl detachable)
                detachable.Detach();
        }
        AreaGroupsPanel.Children.Clear();
    }

    private void RebuildAreaGroups()
    {
        DetachAreaGroups();
        foreach (var group in ViewModel.VisibleAreaGroups)
        {
            var ctrl = new AreaSectionControl { ViewModel = group };
            ctrl.AddEntityRequested += areaKey => ViewModel.OpenAddEntity(areaKey);
            ctrl.DetailEntityRequested += entityId => ViewModel.OpenDeviceDetail(entityId);
            ctrl.EditEntityRequested += entityId => ViewModel.OpenTileEditor(entityId);
            ctrl.RemoveEntityRequested += entityId => ViewModel.RemoveEntityFromDashboard(entityId);
            ctrl.ReorderEntityRequested += (areaKey, fromId, toId) => ViewModel.ReorderEntity(areaKey, fromId, toId);
            AreaGroupsPanel.Children.Add(ctrl);
        }
    }

    private void OnScrollContentSizeChanged(object sender, SizeChangedEventArgs e) => ScheduleMeasure();

    private void ScheduleMeasure()
    {
        if (!_activatedOnce || _heightTimer is null) return;
        _heightTimer.Stop();
        _heightTimer.Start();
    }

    private void MeasureAndResize()
    {
        if (!_activatedOnce || !_windowController.IsVisible) return;
        double headerH = 46;
        double filterH = ViewModel.ShowRoomFilter && RoomFilterScroll.ActualHeight > 0
            ? RoomFilterScroll.ActualHeight
            : (ViewModel.ShowRoomFilter ? 36 : 0);
        double bodyH = ScrollContentPanel.ActualHeight;
        if (bodyH <= 0) return;

        double totalCardH = headerH + filterH + bodyH + 2;
        if (ViewModel.DetailItem is not null)
            totalCardH = Math.Max(totalCardH, DetailOverlay.DesiredCardHeight);
        else if (ViewModel.EditingItem is not null)
            totalCardH = Math.Max(totalCardH, 320);

        _windowController.ResizeToContentHeight(totalCardH);
    }

    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            ViewModel.HandleEscapeKey();
            e.Handled = true;
        }
    }

    private void OnToggleEditClick(object sender, RoutedEventArgs e) => ViewModel.ToggleEditMode();
    private void OnOpenSettingsClick(object sender, RoutedEventArgs e) => ViewModel.OpenSettings();
    private void OnBackClick(object sender, RoutedEventArgs e) => ViewModel.NavigateHome();
    private void OnReconnectClickFromChild() => ViewModel.RefreshConnection();
    private void OnAddFromEmptyClick(object sender, RoutedEventArgs e) => ViewModel.OpenAddEntity(null);

    private void OnTileEditorSave(string entityId, string customName, string areaKey) =>
        ViewModel.SaveTileEdit(entityId, customName, areaKey);

    private void OnTileEditorRemove(string entityId) => ViewModel.RemoveEntityFromDashboard(entityId);
    private void OnTileEditorClose() => ViewModel.CloseTileEditor();
    private void OnDeviceDetailClose() => ViewModel.CloseDeviceDetail();

    private void ExitApplication()
    {
        _isExiting = true;
        _heightTimer?.Stop();
        DetachAreaGroups();
        _cursorTracker.Dispose();
        _windowController.Dispose();
        _tray.Dispose();
        _haClient.Dispose();
        _networkProvider.Dispose();
        ViewModel.Dispose();
        _shadow?.Dispose();
        _panelClipGeometry?.Dispose();
        _singleInstance.Dispose();
        Close();
        Application.Current.Exit();
    }
}
