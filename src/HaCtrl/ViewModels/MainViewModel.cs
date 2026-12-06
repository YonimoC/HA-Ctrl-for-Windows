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
    private readonly DebounceDispatcher _debouncer = new();
    private readonly DispatcherQueue _dispatcher;

    private readonly object _batchLock = new();
    private readonly List<EntityState> _pendingUpdates = [];
    private readonly List<string> _pendingRemovals = [];
    private DispatcherQueueTimer? _batchTimer;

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
    public partial string? StatusError { get; set; }

    [ObservableProperty]
    public partial EntityItemViewModel? EditingItem { get; set; }

    [ObservableProperty]
    public partial bool IsMacOsStyle { get; set; } = true;

    public ObservableCollection<AreaGroupViewModel> VisibleAreaGroups { get; } = [];
    public ObservableCollection<AreaFilterChip> AreaFilters { get; } = [];

    public SettingsViewModel Settings { get; }
    public AddEntityViewModel AddEntity { get; }

    public string ServerUrl { get; private set; }
    public bool HasSavedToken { get; private set; }
    public UiStyle UiStyle => _uiSettings.Style;
    public IReadOnlyList<AreaRecord> Areas => _areas;
    public DashboardConfig Dashboard => _dashboard;

    public bool IsHomeView => CurrentView == AppView.Home;
    public bool IsSettingsView => CurrentView == AppView.Settings;
    public bool IsAddView => CurrentView == AppView.AddEntity;
    public bool ShowRoomFilter => IsHomeView && IsConnected && AreaFilters.Count >= 4; // "全部" + >=3 rooms
    public bool HasServerConfigured => !string.IsNullOrWhiteSpace(ServerUrl);
    public bool IsConnected => Status == ConnectionStatus.Connected;
    public bool ShowEmptyUnconfigured => IsHomeView && !HasServerConfigured;
    public bool ShowConnectingOrError => IsHomeView && HasServerConfigured && !IsConnected;
    public bool ShowEmptyDashboard => IsHomeView && IsConnected && VisibleAreaGroups.Count == 0;
    public bool ShowDashboardList => IsHomeView && IsConnected && VisibleAreaGroups.Count > 0;
    public bool IsStatusError => Status == ConnectionStatus.Error;
    public bool ShowConnectedWarningBanner => IsHomeView && IsConnected && !string.IsNullOrEmpty(StatusError);

    public string HeaderTitle => CurrentView switch
    {
        AppView.Settings => "设置",
        AppView.AddEntity => "添加实体",
        _ => "家庭"
    };

    public event Action<bool>? PinStateRequested;
    public event Action? HideRequested;
    public event Action<UiStyle>? UiStyleChanged;

    public MainViewModel(ConfigStore configStore, HaWebSocketClient haClient, DispatcherQueue dispatcher)
    {
        _configStore = configStore;
        _haClient = haClient;
        _dispatcher = dispatcher;

        _dashboard = _configStore.LoadDashboard();
        _uiSettings = _configStore.LoadUiSettings();
        IsMacOsStyle = _uiSettings.Style == UiStyle.MacOs;

        ServerUrl = _configStore.GetServerUrl();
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

    public void StartBackend()
    {
        string url = _configStore.GetServerUrl();
        string token = _configStore.GetToken();
        _haClient.Configure(url, token);

        if (!string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(token))
        {
            _haClient.Start();
        }
        else
        {
            Status = ConnectionStatus.Disconnected;
            StatusError = "请在设置中填写服务器地址与访问令牌";
            RaiseViewVisibilityProperties();
        }
    }

    public void EnsureConnectedOnOpen()
    {
        if (!_haClient.IsConnected && HasServerConfigured && HasSavedToken)
        {
            _haClient.ForceReconnect();
        }
    }

    public void OnPanelShown()
    {
        EditingItem = null;
        IsEditMode = false;
        CurrentView = AppView.Home;
        PinStateRequested?.Invoke(false);
        RaiseViewVisibilityProperties();
    }

    public void OpenSettings()
    {
        EditingItem = null;
        IsEditMode = false;
        Settings.SyncFromMain();
        CurrentView = AppView.Settings;
        PinStateRequested?.Invoke(true);
        RaiseViewVisibilityProperties();
    }

    public void OpenAddEntity(string? areaKey)
    {
        EditingItem = null;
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
        CurrentView = AppView.Home;
        PinStateRequested?.Invoke(IsEditMode);
        RaiseViewVisibilityProperties();
    }

    public void ToggleEditMode()
    {
        IsEditMode = !IsEditMode;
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

    public ServiceResult SaveServerConfig(string url, string? tokenInput)
    {
        string trimmedUrl = (url ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmedUrl))
            return ServiceResult.Fail("请填写 Home Assistant 地址");

        string providedToken = (tokenInput ?? string.Empty).Trim();
        string effectiveToken = !string.IsNullOrEmpty(providedToken)
            ? providedToken
            : _configStore.GetToken();

        if (string.IsNullOrEmpty(effectiveToken))
            return ServiceResult.Fail("请填写长期访问令牌");

        try
        {
            _configStore.SaveServerConfig(trimmedUrl, !string.IsNullOrEmpty(providedToken) ? providedToken : null);
            ServerUrl = trimmedUrl;
            HasSavedToken = true;
            _haClient.Configure(trimmedUrl, effectiveToken);
            _haClient.Restart();
            Status = ConnectionStatus.Connecting;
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
                return new AddCandidateItem(
                    m.EntityId,
                    m.Name,
                    m.Domain,
                    st?.GetString("device_class"),
                    EntityGroupingService.AreaLabel(m.AreaId, _areas),
                    m.EntityId == lastAddedId);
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
        _dispatcher.TryEnqueue(() =>
        {
            _areas = payload.Areas;
            _meta = new Dictionary<string, EntityMeta>(payload.Meta, StringComparer.Ordinal);
            _overview = payload.Overview;
            _entities = payload.Entities.ToDictionary(e => e.EntityId, StringComparer.Ordinal);
            _itemVmCache.Clear();

            RebuildGroups();
            if (CurrentView == AppView.AddEntity)
                AddEntity.RefreshCandidates();
        });
    }

    private void OnHaStatesChanged(StateUpdatePayload payload)
    {
        if (payload.Updates.Count == 0 && payload.Removed.Count == 0) return;
        lock (_batchLock)
        {
            _pendingUpdates.AddRange(payload.Updates);
            _pendingRemovals.AddRange(payload.Removed);
        }

        _dispatcher.TryEnqueue(() =>
        {
            if (_batchTimer is not null && !_batchTimer.IsRunning)
                _batchTimer.Start();
        });
    }

    private void FlushPendingStateUpdates()
    {
        List<EntityState> updates;
        List<string> removals;
        lock (_batchLock)
        {
            updates = [.. _pendingUpdates];
            removals = [.. _pendingRemovals];
            _pendingUpdates.Clear();
            _pendingRemovals.Clear();
        }

        if (updates.Count == 0 && removals.Count == 0) return;

        bool structureChanged = false;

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
                vm.UpdateState(state);
            }
            else if (!existed)
            {
                structureChanged = true;
            }
        }

        foreach (var id in removals)
        {
            if (_entities.Remove(id))
                structureChanged = true;
            _itemVmCache.Remove(id);
        }

        if (structureChanged)
            RebuildGroups();
    }

    private void OnHaStatusChanged(StatusPayload payload)
    {
        _dispatcher.TryEnqueue(() =>
        {
            Status = payload.Status;
            StatusError = payload.Error;
            Settings.NotifyMainStatusChanged();
            RaiseViewVisibilityProperties();
        });
    }

    private void RebuildGroups()
    {
        var allGroups = EntityGroupingService.BuildGroups(_meta, _entities, _areas, _dashboard, _overview);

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
