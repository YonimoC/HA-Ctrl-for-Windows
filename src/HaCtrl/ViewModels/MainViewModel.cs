using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using HaCtrl.Core.HomeAssistant;
using HaCtrl.Core.Models;
using HaCtrl.Core.Services;
using HaCtrl.Core.Storage;
using Microsoft.UI.Dispatching;

namespace HaCtrl.ViewModels;

public enum AppView
{
    Home,
    Settings,
    AddEntity
}

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ConfigStore _configStore;
    private readonly HaWebSocketClient _haClient;
    private readonly INetworkEnvironmentProvider? _networkProvider;
    private readonly DebounceDispatcher _debouncer = new();
    private readonly DispatcherQueue _dispatcher;

    private readonly object _batchLock = new();
    private readonly Dictionary<string, EntityState> _pendingUpdates = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pendingRemovals = new(StringComparer.Ordinal);
    private HaReadyPayload? _pendingReadyPayload;
    private DispatcherQueueTimer? _batchTimer;
    private int _flushScheduled;
    private volatile bool _isPanelVisible;
    private volatile bool _hasPendingHiddenFlush;

    private IReadOnlyList<AreaRecord> _areas = Array.Empty<AreaRecord>();
    private Dictionary<string, EntityState> _entities = new(StringComparer.Ordinal);
    private Dictionary<string, EntityMeta> _meta = new(StringComparer.Ordinal);
    private IReadOnlyList<string>? _overview;
    private DashboardConfig _dashboard;
    private UiSettings _uiSettings;

    private readonly Dictionary<string, EntityItemViewModel> _itemVmCache = new(StringComparer.Ordinal);

    [ObservableProperty]
    public partial AppView CurrentView { get; set; } = AppView.Home;

    [ObservableProperty]
    public partial bool IsEditMode { get; set; }

    [ObservableProperty]
    public partial string? SelectedAreaKey { get; set; }

    [ObservableProperty]
    public partial ConnectionStatus Status { get; set; } = ConnectionStatus.Disconnected;

    [ObservableProperty]
    public partial ConnectionRoute ActiveRoute { get; set; } = ConnectionRoute.None;

    [ObservableProperty]
    public partial string? ActiveUrl { get; set; }

    [ObservableProperty]
    public partial string? StatusError { get; set; }

    [ObservableProperty]
    public partial EntityItemViewModel? EditingItem { get; set; }

    [ObservableProperty]
    public partial EntityItemViewModel? DetailItem { get; set; }

    [ObservableProperty]
    public partial bool IsMacOsStyle { get; set; } = true;

    public ObservableCollection<AreaGroupViewModel> VisibleAreaGroups { get; } = [];
    public ObservableCollection<AreaFilterChip> AreaFilters { get; } = [];

    public SettingsViewModel Settings { get; }
    public AddEntityViewModel AddEntity { get; }

    public ServerConnectionConfig ServerConfig { get; private set; }
    public string InternalUrl => ServerConfig.InternalUrl;
    public string ExternalUrl => ServerConfig.ExternalUrl;
    public string InternalWifiSsid => ServerConfig.InternalWifiSsid;
    public bool HasSavedToken { get; private set; }
    public UiStyle UiStyle => _uiSettings.Style;
    public IReadOnlyList<AreaRecord> Areas => _areas;
    public DashboardConfig Dashboard => _dashboard;

    public bool IsHomeView => CurrentView == AppView.Home;
    public bool IsSettingsView => CurrentView == AppView.Settings;
    public bool IsAddView => CurrentView == AppView.AddEntity;
    public bool ShowRoomFilter => IsHomeView && IsConnected && AreaFilters.Count >= 4; // "全部" + >=3 rooms
    public bool HasServerConfigured => ServerConfig.HasAnyUrl;
    public bool IsConnected => Status == ConnectionStatus.Connected;
    public bool ShowEmptyUnconfigured => IsHomeView && !HasServerConfigured;
    public bool ShowConnectingOrError => IsHomeView && HasServerConfigured && !IsConnected;
    public bool ShowEmptyDashboard => IsHomeView && IsConnected && VisibleAreaGroups.Count == 0;
    public bool ShowDashboardList => IsHomeView && IsConnected && VisibleAreaGroups.Count > 0;
    public bool IsStatusError => Status == ConnectionStatus.Error;
    public bool ShowConnectedWarningBanner => IsHomeView && IsConnected && !string.IsNullOrEmpty(StatusError);

    public string HeaderStatusTooltip
    {
        get
        {
            if (!string.IsNullOrEmpty(StatusError))
                return StatusError;

            string? host = HaUrlHelper.FormatDisplayHost(ActiveUrl);
            return (Status, ActiveRoute) switch
            {
                (ConnectionStatus.Connected, ConnectionRoute.Internal) => host is not null ? $"已连接（内网 · {host}）" : "已连接（内网）",
                (ConnectionStatus.Connected, ConnectionRoute.External) => host is not null ? $"已连接（外网 · {host}）" : "已连接（外网）",
                (ConnectionStatus.Connected, _) => "已连接",
                (ConnectionStatus.Connecting, ConnectionRoute.Internal) => "正在连接内网…",
                (ConnectionStatus.Connecting, ConnectionRoute.External) => "正在连接外网…",
                (ConnectionStatus.Connecting, _) => "正在连接…",
                _ => "未连接"
            };
        }
    }

    public string HeaderTitle => CurrentView switch
    {
        AppView.Settings => "设置",
        AppView.AddEntity => "添加实体",
        _ => "家庭"
    };

    public event Action<bool>? PinStateRequested;
    public event Action? HideRequested;
    public event Action<UiStyle>? UiStyleChanged;
    public event Action? AreaGroupsRebuilt;
    public event Action? AreaFiltersRebuilt;

    public MainViewModel(
        ConfigStore configStore,
        HaWebSocketClient haClient,
        DispatcherQueue dispatcher,
        INetworkEnvironmentProvider? networkProvider = null)
    {
        _configStore = configStore;
        _haClient = haClient;
        _dispatcher = dispatcher;
        _networkProvider = networkProvider;

        _dashboard = _configStore.LoadDashboard();
        _uiSettings = _configStore.LoadUiSettings();
        IsMacOsStyle = _uiSettings.Style == UiStyle.MacOs;

        ServerConfig = _configStore.GetServerConfig();
        HasSavedToken = _configStore.HasToken();

        Settings = new SettingsViewModel(this);
        AddEntity = new AddEntityViewModel(this);

        _batchTimer = _dispatcher.CreateTimer();
        _batchTimer.Interval = TimeSpan.FromMilliseconds(250);
        _batchTimer.IsRepeating = false;
        _batchTimer.Tick += (_, _) => FlushPendingStateUpdates();

        _haClient.Ready += OnHaReady;
        _haClient.StatesChanged += OnHaStatesChanged;
        _haClient.StatusChanged += OnHaStatusChanged;
    }

    public WifiProbeResult ProbeCurrentWifi() =>
        _networkProvider?.ProbeWifi() ?? WifiProbeResult.Unavailable;

    public void StartBackend()
    {
        var cfg = _configStore.GetServerConfig();
        ServerConfig = cfg;
        string token = _configStore.GetToken();
        HasSavedToken = !string.IsNullOrEmpty(token);
        _haClient.Configure(cfg, token);

        if (cfg.HasAnyUrl && !string.IsNullOrWhiteSpace(token))
        {
            _haClient.Start();
        }
        else
        {
            Status = ConnectionStatus.Disconnected;
            ActiveRoute = ConnectionRoute.None;
            ActiveUrl = null;
            StatusError = "请在设置中填写服务器地址与访问令牌";
            RaiseViewVisibilityProperties();
        }
    }

    public void EnsureConnectedOnOpen()
    {
        if (HasServerConfigured && HasSavedToken)
        {
            _ = Task.Run(() => _haClient.ReevaluateRoute(forceReconnectIfDisconnected: true));
        }
    }

    public void OnPanelShown()
    {
        _isPanelVisible = true;
        EditingItem = null;
        DetailItem = null;
        IsEditMode = false;
        CurrentView = AppView.Home;
        PinStateRequested?.Invoke(false);

        HaReadyPayload? pendingReady;
        bool shouldFlush;
        lock (_batchLock)
        {
            pendingReady = _pendingReadyPayload;
            _pendingReadyPayload = null;
            shouldFlush = _hasPendingHiddenFlush || _pendingUpdates.Count > 0 || _pendingRemovals.Count > 0;
            _hasPendingHiddenFlush = false;
        }

        if (pendingReady is not null)
        {
            ApplyReadyData(pendingReady);
            if (shouldFlush)
                FlushPendingStateUpdates(forceNoRebuild: true);
            RebuildGroups();
        }
        else if (shouldFlush)
        {
            FlushPendingStateUpdates();
        }

        RaiseViewVisibilityProperties();
    }

    public void OnPanelHidden()
    {
        _isPanelVisible = false;
        _batchTimer?.Stop();
        Interlocked.Exchange(ref _flushScheduled, 0);
    }

    public void OpenSettings()
    {
        EditingItem = null;
        DetailItem = null;
        IsEditMode = false;
        Settings.SyncFromMain();
        CurrentView = AppView.Settings;
        PinStateRequested?.Invoke(true);
        RaiseViewVisibilityProperties();
    }

    public void OpenAddEntity(string? areaKey)
    {
        EditingItem = null;
        DetailItem = null;
        AddEntity.TargetAreaKey = areaKey;
        AddEntity.Query = string.Empty;
        AddEntity.RefreshCandidates();
        CurrentView = AppView.AddEntity;
        PinStateRequested?.Invoke(true);
        RaiseViewVisibilityProperties();
    }

    public void NavigateHome()
    {
        EditingItem = null;
        DetailItem = null;
        CurrentView = AppView.Home;
        PinStateRequested?.Invoke(IsEditMode);
        RaiseViewVisibilityProperties();
    }

    public void ToggleEditMode()
    {
        IsEditMode = !IsEditMode;
        DetailItem = null;
        if (!IsEditMode) EditingItem = null;
        foreach (var vm in _itemVmCache.Values) vm.IsEditMode = IsEditMode;
        foreach (var g in VisibleAreaGroups)
        {
            g.IsEditMode = IsEditMode;
            g.NotifyLayoutChanged();
        }
        PinStateRequested?.Invoke(IsEditMode || CurrentView != AppView.Home);
        RaiseViewVisibilityProperties();
    }

    public void SelectAreaFilter(string? areaKey)
    {
        SelectedAreaKey = areaKey;
        RebuildGroups();
    }

    public void HandleEscapeKey()
    {
        if (DetailItem is not null)
        {
            DetailItem = null;
            return;
        }
        if (EditingItem is not null)
        {
            EditingItem = null;
            return;
        }
        if (CurrentView != AppView.Home)
        {
            NavigateHome();
            return;
        }
        if (IsEditMode)
        {
            ToggleEditMode();
            return;
        }
        HideRequested?.Invoke();
    }

    public void SetUiStyle(UiStyle style)
    {
        if (_uiSettings.Style == style) return;
        _uiSettings = new UiSettings(style);
        IsMacOsStyle = style == UiStyle.MacOs;
        _configStore.SaveUiSettings(_uiSettings);
        UiStyleChanged?.Invoke(style);
    }

    public ServiceResult SaveServerConfig(
        string internalUrl,
        string externalUrl,
        string internalWifiSsid,
        string? tokenInput)
    {
        string trimmedInternal = (internalUrl ?? string.Empty).Trim();
        string trimmedExternal = (externalUrl ?? string.Empty).Trim();
        string trimmedWifi = (internalWifiSsid ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(trimmedInternal) && string.IsNullOrEmpty(trimmedExternal))
            return ServiceResult.Fail("请至少填写一个内网或外网地址");

        if (!string.IsNullOrEmpty(trimmedInternal) &&
            !HaUrlHelper.TryValidateUrl(trimmedInternal, out _, out var intErr))
            return ServiceResult.Fail($"内网地址无效：{intErr}");

        if (!string.IsNullOrEmpty(trimmedExternal) &&
            !HaUrlHelper.TryValidateUrl(trimmedExternal, out _, out var extErr))
            return ServiceResult.Fail($"外网地址无效：{extErr}");

        string providedToken = (tokenInput ?? string.Empty).Trim();
        string effectiveToken = !string.IsNullOrEmpty(providedToken)
            ? providedToken
            : _configStore.GetToken();

        if (string.IsNullOrEmpty(effectiveToken))
            return ServiceResult.Fail("请填写长期访问令牌");

        try
        {
            var nextCfg = new ServerConnectionConfig(trimmedInternal, trimmedExternal, trimmedWifi);
            _configStore.SaveServerConfig(nextCfg, !string.IsNullOrEmpty(providedToken) ? providedToken : null);
            ServerConfig = nextCfg;
            HasSavedToken = true;
            _haClient.Configure(nextCfg, effectiveToken);
            _haClient.Restart();
            Status = ConnectionStatus.Connecting;
            ActiveRoute = ConnectionRoute.None;
            ActiveUrl = null;
            StatusError = null;
            RaiseViewVisibilityProperties();
            return ServiceResult.Success;
        }
        catch (Exception ex)
        {
            return ServiceResult.Fail(ex.Message);
        }
    }

    public void RefreshConnection()
    {
        _haClient.Restart();
    }

    public void OpenDeviceDetail(string entityId)
    {
        if (IsEditMode || CurrentView != AppView.Home) return;
        if (_itemVmCache.TryGetValue(entityId, out var vm))
        {
            DetailItem = vm;
        }
    }

    public void CloseDeviceDetail() => DetailItem = null;

    public void OpenTileEditor(string entityId)
    {
        if (!IsEditMode) return;
        if (_itemVmCache.TryGetValue(entityId, out var vm))
        {
            EditingItem = vm;
        }
    }

    public void CloseTileEditor() => EditingItem = null;

    public void RemoveEntityFromDashboard(string entityId)
    {
        var next = _dashboard.Clone();
        foreach (var key in next.Order.Keys.ToList())
        {
            next.Order[key] = next.Order[key].Where(id => id != entityId).ToList();
        }
        if (!next.Hidden.Contains(entityId))
            next.Hidden.Add(entityId);

        UpdateDashboard(next);
        if (EditingItem?.EntityId == entityId)
            EditingItem = null;
        if (DetailItem?.EntityId == entityId)
            DetailItem = null;
    }

    public void SaveTileEdit(string entityId, string customName, string targetAreaKey)
    {
        var next = _dashboard.Clone();
        string trimmed = (customName ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(trimmed))
            next.Names[entityId] = trimmed;
        else
            next.Names.Remove(entityId);

        if (_meta.TryGetValue(entityId, out var rawMeta))
        {
            string rawAreaKey = rawMeta.AreaId ?? EntityGroupingService.UnassignedKey;
            if (!string.Equals(targetAreaKey, rawAreaKey, StringComparison.Ordinal))
                next.Areas[entityId] = targetAreaKey;
            else
                next.Areas.Remove(entityId);
        }

        UpdateDashboard(next);
        EditingItem = null;
    }

    public void ReorderEntity(string areaKey, string draggedEntityId, string targetEntityId)
    {
        if (draggedEntityId == targetEntityId) return;
        var group = VisibleAreaGroups.FirstOrDefault(g => g.Key == areaKey);
        if (group is null) return;

        var ids = group.Controls.Select(c => c.EntityId)
            .Concat(group.Sensors.Select(s => s.EntityId))
            .ToList();

        int fromIdx = ids.IndexOf(draggedEntityId);
        int toIdx = ids.IndexOf(targetEntityId);
        if (fromIdx < 0 || toIdx < 0) return;

        ids.RemoveAt(fromIdx);
        ids.Insert(toIdx, draggedEntityId);

        var next = _dashboard.Clone();
        next.Order[areaKey] = ids;
        UpdateDashboard(next);
    }

    public void AddEntityToDashboard(string entityId, string? targetAreaKey)
    {
        if (!_meta.TryGetValue(entityId, out var meta)) return;

        var next = _dashboard.Clone();
        string ownArea = meta.AreaId ?? EntityGroupingService.UnassignedKey;
        string bucketKey = targetAreaKey ?? ownArea;

        if (!next.Order.TryGetValue(bucketKey, out var list))
        {
            list = [];
            next.Order[bucketKey] = list;
        }
        if (!list.Contains(entityId))
            list.Add(entityId);

        next.Hidden.RemoveAll(id => id == entityId);

        if (!string.IsNullOrEmpty(targetAreaKey) && targetAreaKey != ownArea)
            next.Areas[entityId] = targetAreaKey;
        else
            next.Areas.Remove(entityId);

        UpdateDashboard(next);
    }

    public IReadOnlyList<AddCandidateItem> GetAddableEntities(string query, string? targetAreaKey, string? lastAddedId)
    {
        var visible = EntityGroupingService.ComputeVisible(_meta, _entities, _dashboard, _overview);
        string needle = (query ?? string.Empty).Trim().ToLowerInvariant();
        string desiredArea = targetAreaKey ?? EntityGroupingService.UnassignedKey;

        var candidates = _meta.Values
            .Where(m => m.Supported && !visible.Contains(m.EntityId) && _entities.ContainsKey(m.EntityId))
            .Where(m => string.IsNullOrEmpty(needle) ||
                        m.Name.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                        m.EntityId.Contains(needle, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => (m.AreaId ?? EntityGroupingService.UnassignedKey) == desiredArea ? 0 : 1)
            .ThenBy(m => m.Name, EntityGroupingService.ZhCnComparer)
            .Select(m =>
            {
                _entities.TryGetValue(m.EntityId, out var st);
                bool isUnavailable = st is not null && (m.Domain == "scene"
                    ? st.State == "unavailable"
                    : st.State is "unavailable" or "unknown");
                return new AddCandidateItem(
                    m.EntityId,
                    m.Name,
                    m.Domain,
                    st?.GetString("device_class"),
                    EntityGroupingService.AreaLabel(m.AreaId, _areas),
                    m.EntityId == lastAddedId,
                    isUnavailable);
            })
            .ToList();

        return candidates;
    }

    public void UpdateDashboard(DashboardConfig next)
    {
        _dashboard = next;
        _configStore.SaveDashboard(next);
        RebuildGroups();
        if (CurrentView == AppView.AddEntity)
            AddEntity.RefreshCandidates();
    }

    private void OnHaReady(HaReadyPayload payload)
    {
        if (!_isPanelVisible)
        {
            lock (_batchLock)
            {
                _pendingReadyPayload = payload;
                _pendingUpdates.Clear();
                _pendingRemovals.Clear();
                _hasPendingHiddenFlush = false;
            }
            return;
        }

        _dispatcher.TryEnqueue(() => ApplyHaReady(payload));
    }

    private void ApplyReadyData(HaReadyPayload payload)
    {
        _areas = payload.Areas;
        _meta = new Dictionary<string, EntityMeta>(payload.Meta, StringComparer.Ordinal);
        _overview = payload.Overview;
        _entities = payload.Entities.ToDictionary(e => e.EntityId, StringComparer.Ordinal);
        _itemVmCache.Clear();
    }

    private void ApplyHaReady(HaReadyPayload payload)
    {
        ApplyReadyData(payload);
        RebuildGroups();
        if (CurrentView == AppView.AddEntity)
            AddEntity.RefreshCandidates();
    }

    private void OnHaStatesChanged(StateUpdatePayload payload)
    {
        if (payload.Updates.Count == 0 && payload.Removed.Count == 0) return;
        lock (_batchLock)
        {
            foreach (var update in payload.Updates)
            {
                _pendingRemovals.Remove(update.EntityId);
                _pendingUpdates[update.EntityId] = update;
            }
            foreach (var id in payload.Removed)
            {
                _pendingUpdates.Remove(id);
                _pendingRemovals.Add(id);
            }
        }

        if (!_isPanelVisible)
        {
            _hasPendingHiddenFlush = true;
            return;
        }

        if (Interlocked.CompareExchange(ref _flushScheduled, 1, 0) == 0)
        {
            bool queued = _dispatcher.TryEnqueue(() =>
            {
                if (!_isPanelVisible)
                {
                    Interlocked.Exchange(ref _flushScheduled, 0);
                    return;
                }
                if (_batchTimer is not null)
                {
                    if (!_batchTimer.IsRunning)
                        _batchTimer.Start();
                }
                else
                {
                    Interlocked.Exchange(ref _flushScheduled, 0);
                }
            });
            if (!queued)
                Interlocked.Exchange(ref _flushScheduled, 0);
        }
    }

    private void FlushPendingStateUpdates(bool forceNoRebuild = false)
    {
        Interlocked.Exchange(ref _flushScheduled, 0);

        List<EntityState> updates;
        List<string> removals;
        lock (_batchLock)
        {
            updates = [.. _pendingUpdates.Values];
            removals = [.. _pendingRemovals];
            _pendingUpdates.Clear();
            _pendingRemovals.Clear();
        }

        if (updates.Count == 0 && removals.Count == 0) return;

        bool maybeStructureChanged = false;

        foreach (var state in updates)
        {
            bool existed = _entities.ContainsKey(state.EntityId);
            _entities[state.EntityId] = state;

            string? friendly = state.GetString("friendly_name");
            if (!string.IsNullOrEmpty(friendly) &&
                _meta.TryGetValue(state.EntityId, out var existingMeta) &&
                !string.Equals(friendly, existingMeta.Name, StringComparison.Ordinal))
            {
                _meta[state.EntityId] = existingMeta with { Name = friendly };
            }

            if (_itemVmCache.TryGetValue(state.EntityId, out var vm))
            {
                if (_meta.TryGetValue(state.EntityId, out var m))
                {
                    string displayName = _dashboard.Names.TryGetValue(state.EntityId, out var custom) && !string.IsNullOrEmpty(custom)
                        ? custom
                        : m.Name;
                    vm.UpdateMeta(m with { Name = displayName });
                }
                var prevKind = vm.ControlKind;
                vm.UpdateState(state);
                if (vm.ControlKind != prevKind)
                    maybeStructureChanged = true;
            }
            else if (!existed && _meta.ContainsKey(state.EntityId))
            {
                maybeStructureChanged = true;
            }
        }

        foreach (var id in removals)
        {
            _entities.Remove(id);
            if (_itemVmCache.Remove(id))
                maybeStructureChanged = true;
            if (DetailItem?.EntityId == id)
                DetailItem = null;
            if (EditingItem?.EntityId == id)
                EditingItem = null;
        }

        if (!forceNoRebuild && maybeStructureChanged)
        {
            var nextGroups = EntityGroupingService.BuildGroups(_meta, _entities, _areas, _dashboard, _overview);
            if (HasVisibleStructureChanged(nextGroups))
                RebuildGroups(nextGroups);
        }
    }

    private void OnHaStatusChanged(StatusPayload payload)
    {
        _dispatcher.TryEnqueue(() =>
        {
            if (Status == payload.Status &&
                ActiveRoute == payload.ActiveRoute &&
                string.Equals(ActiveUrl, payload.ActiveUrl, StringComparison.Ordinal) &&
                string.Equals(StatusError, payload.Error, StringComparison.Ordinal))
            {
                return;
            }

            Status = payload.Status;
            ActiveRoute = payload.ActiveRoute;
            ActiveUrl = payload.ActiveUrl;
            StatusError = payload.Error;
            Settings.NotifyMainStatusChanged();
            RaiseViewVisibilityProperties();
        });
    }

    private bool HasVisibleStructureChanged(IReadOnlyList<GroupedArea> allGroups)
    {
        if (allGroups.Count >= 3)
        {
            if (AreaFilters.Count != allGroups.Count + 1) return true;
            for (int i = 0; i < allGroups.Count; i++)
            {
                var chip = AreaFilters[i + 1];
                if (!string.Equals(chip.AreaKey, allGroups[i].Key, StringComparison.Ordinal) ||
                    !string.Equals(chip.Name, allGroups[i].Name, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }
        else if (AreaFilters.Count != 0)
        {
            return true;
        }

        string? effectiveSelected = allGroups.Count >= 3 && SelectedAreaKey is not null && allGroups.Any(g => g.Key == SelectedAreaKey)
            ? SelectedAreaKey
            : null;

        int visibleIdx = 0;
        foreach (var g in allGroups)
        {
            if (effectiveSelected is not null && g.Key != effectiveSelected)
                continue;

            if (visibleIdx >= VisibleAreaGroups.Count)
                return true;

            var current = VisibleAreaGroups[visibleIdx++];
            if (!string.Equals(current.Key, g.Key, StringComparison.Ordinal) ||
                !string.Equals(current.Name, g.Name, StringComparison.Ordinal))
            {
                return true;
            }

            int sensorIdx = 0;
            int controlIdx = 0;
            foreach (var item in g.Items)
            {
                if (Domains.IsReadOnly(item.Meta.Domain))
                {
                    if (sensorIdx >= current.Sensors.Count ||
                        !string.Equals(current.Sensors[sensorIdx].EntityId, item.Meta.EntityId, StringComparison.Ordinal))
                    {
                        return true;
                    }
                    sensorIdx++;
                }
                else
                {
                    var expectedKind = EntityItemViewModel.ResolveControlKind(item.Meta.Domain, item.State);
                    if (controlIdx >= current.Controls.Count ||
                        !string.Equals(current.Controls[controlIdx].EntityId, item.Meta.EntityId, StringComparison.Ordinal) ||
                        current.Controls[controlIdx].ControlKind != expectedKind)
                    {
                        return true;
                    }
                    controlIdx++;
                }
            }

            if (sensorIdx != current.Sensors.Count || controlIdx != current.Controls.Count)
                return true;
        }

        return visibleIdx != VisibleAreaGroups.Count;
    }

    private void RebuildGroups(IReadOnlyList<GroupedArea>? precomputedGroups = null)
    {
        var allGroups = precomputedGroups ?? EntityGroupingService.BuildGroups(_meta, _entities, _areas, _dashboard, _overview);

        // Rebuild room filter chips
        AreaFilters.Clear();
        if (allGroups.Count >= 3)
        {
            if (SelectedAreaKey is not null && allGroups.All(g => g.Key != SelectedAreaKey))
                SelectedAreaKey = null;

            AreaFilters.Add(new AreaFilterChip(null, "全部", SelectedAreaKey is null));
            foreach (var g in allGroups)
            {
                AreaFilters.Add(new AreaFilterChip(g.Key, g.Name, SelectedAreaKey == g.Key));
            }
        }
        else
        {
            SelectedAreaKey = null;
        }

        var retainedIds = new HashSet<string>(StringComparer.Ordinal);
        if (EditingItem is not null) retainedIds.Add(EditingItem.EntityId);
        if (DetailItem is not null) retainedIds.Add(DetailItem.EntityId);
        foreach (var g in allGroups)
        {
            foreach (var item in g.Items)
                retainedIds.Add(item.Meta.EntityId);
        }

        VisibleAreaGroups.Clear();
        foreach (var g in allGroups)
        {
            if (SelectedAreaKey is not null && g.Key != SelectedAreaKey)
                continue;

            var groupVm = new AreaGroupViewModel(g.Key, g.Name) { IsEditMode = IsEditMode };
            foreach (var item in g.Items)
            {
                if (!_itemVmCache.TryGetValue(item.Meta.EntityId, out var itemVm))
                {
                    itemVm = new EntityItemViewModel(
                        item.Meta,
                        item.State,
                        _haClient.CallServiceAsync,
                        _debouncer);
                    _itemVmCache[item.Meta.EntityId] = itemVm;
                }
                else
                {
                    itemVm.UpdateMeta(item.Meta);
                    itemVm.UpdateState(item.State);
                }
                itemVm.IsEditMode = IsEditMode;

                if (Domains.IsReadOnly(item.Meta.Domain))
                    groupVm.Sensors.Add(itemVm);
                else
                    groupVm.Controls.Add(itemVm);
            }

            groupVm.NotifyLayoutChanged();
            VisibleAreaGroups.Add(groupVm);
        }

        foreach (var cachedId in _itemVmCache.Keys.ToList())
        {
            if (!retainedIds.Contains(cachedId))
                _itemVmCache.Remove(cachedId);
        }

        AreaFiltersRebuilt?.Invoke();
        AreaGroupsRebuilt?.Invoke();
        RaiseViewVisibilityProperties();
    }

    private void RaiseViewVisibilityProperties()
    {
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(IsHomeView));
        OnPropertyChanged(nameof(IsSettingsView));
        OnPropertyChanged(nameof(IsAddView));
        OnPropertyChanged(nameof(ShowRoomFilter));
        OnPropertyChanged(nameof(HasServerConfigured));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(ShowEmptyUnconfigured));
        OnPropertyChanged(nameof(ShowConnectingOrError));
        OnPropertyChanged(nameof(ShowEmptyDashboard));
        OnPropertyChanged(nameof(ShowDashboardList));
        OnPropertyChanged(nameof(IsStatusError));
        OnPropertyChanged(nameof(ShowConnectedWarningBanner));
        OnPropertyChanged(nameof(HeaderStatusTooltip));
    }

    public void Dispose()
    {
        _batchTimer?.Stop();
        _haClient.Ready -= OnHaReady;
        _haClient.StatesChanged -= OnHaStatesChanged;
        _haClient.StatusChanged -= OnHaStatusChanged;
        _debouncer.Dispose();
    }
}
