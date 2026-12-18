using CommunityToolkit.Mvvm.ComponentModel;
using HaCtrl.Core.HomeAssistant;
using HaCtrl.Core.Models;
using HaCtrl.Core.Storage;

namespace HaCtrl.ViewModels;

public sealed record AreaFilterChip(string? AreaKey, string Name, bool IsSelected);

public partial class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private string? _currentWifiSsid;

    [ObservableProperty]
    public partial string InternalUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ExternalUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string InternalWifiSsid { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TokenInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    [ObservableProperty]
    public partial bool AutoStartEnabled { get; set; }

    [ObservableProperty]
    public partial string CurrentWifiHint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanFillCurrentWifi { get; set; }

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        SyncFromMain();
    }

    public bool HasSavedToken => _main.HasSavedToken;
    public bool IsMacOsStyle => _main.UiStyle == UiStyle.MacOs;
    public bool IsWindowsStyle => _main.UiStyle == UiStyle.Windows;
    public ConnectionStatus ConnectionStatus => _main.Status;
    public ConnectionRoute ActiveRoute => _main.ActiveRoute;
    public string? ConnectionError => _main.StatusError;
    public bool IsConnectionError => ConnectionStatus == ConnectionStatus.Error;

    public string? TokenHelpUrl => HaUrlHelper.TokenPageUrl(
        !string.IsNullOrWhiteSpace(_main.ActiveUrl)
            ? _main.ActiveUrl
            : !string.IsNullOrWhiteSpace(InternalUrl)
                ? InternalUrl
                : !string.IsNullOrWhiteSpace(ExternalUrl)
                    ? ExternalUrl
                    : !string.IsNullOrWhiteSpace(_main.InternalUrl)
                        ? _main.InternalUrl
                        : _main.ExternalUrl);

    public bool HasTokenHelpUrl => !string.IsNullOrEmpty(TokenHelpUrl);

    public string ConnectionStatusLabel => (ConnectionStatus, ActiveRoute) switch
    {
        (ConnectionStatus.Connected, ConnectionRoute.Internal) => "已连接 · 内网",
        (ConnectionStatus.Connected, ConnectionRoute.External) => "已连接 · 外网",
        (ConnectionStatus.Connected, _) => "已连接",
        (ConnectionStatus.Connecting, ConnectionRoute.Internal) => "连接中（内网）…",
        (ConnectionStatus.Connecting, ConnectionRoute.External) => "连接中（外网）…",
        (ConnectionStatus.Connecting, _) => "连接中…",
        (ConnectionStatus.Error, _) => "连接失败",
        _ => "未连接"
    };

    public string? ConnectionDetailText => !string.IsNullOrEmpty(ConnectionError)
        ? ConnectionError
        : ConnectionStatus == ConnectionStatus.Connected
            ? HaUrlHelper.FormatDisplayHost(_main.ActiveUrl)
            : null;

    public string RoutingRuleHint
    {
        get
        {
            bool hasInternal = !string.IsNullOrWhiteSpace(InternalUrl);
            bool hasExternal = !string.IsNullOrWhiteSpace(ExternalUrl);

            if (hasInternal && hasExternal)
            {
                return ConnectionRouteResolver.ParseWifiSsids(InternalWifiSsid).Count > 0
                    ? "连上指定 Wi-Fi 时走内网（连不上自动切外网），连其他 Wi-Fi 直接走外网；有线或无法读取 Wi-Fi 时先试内网再切外网。"
                    : "未填写 Wi-Fi 名称时，默认优先使用内网（3 秒内不可达自动切外网）。";
            }

            if (hasInternal)
                return "当前仅填写内网地址，将始终通过内网连接（可按需补充外网地址）。";

            if (hasExternal)
                return "当前仅填写外网地址，将始终通过外网连接（可按需补充内网地址）。";

            return "内网与外网地址可只填其一，也可同时填写以支持内外网自动切换。";
        }
    }

    public string TokenPlaceholder => HasSavedToken ? "已保存，留空则不修改" : "粘贴长期访问令牌";

    partial void OnInternalUrlChanged(string value)
    {
        OnPropertyChanged(nameof(RoutingRuleHint));
        OnPropertyChanged(nameof(TokenHelpUrl));
        OnPropertyChanged(nameof(HasTokenHelpUrl));
    }

    partial void OnExternalUrlChanged(string value)
    {
        OnPropertyChanged(nameof(RoutingRuleHint));
        OnPropertyChanged(nameof(TokenHelpUrl));
        OnPropertyChanged(nameof(HasTokenHelpUrl));
    }

    partial void OnInternalWifiSsidChanged(string value)
    {
        OnPropertyChanged(nameof(RoutingRuleHint));
    }

    public void SyncFromMain()
    {
        InternalUrl = _main.InternalUrl;
        ExternalUrl = _main.ExternalUrl;
        InternalWifiSsid = _main.InternalWifiSsid;
        AutoStartEnabled = StartupManager.IsEnabled();
        RefreshWifiStatus();
        NotifyMainStatusChanged();
    }

    public void RefreshWifiStatus()
    {
        var wifi = _main.ProbeCurrentWifi();
        switch (wifi.Kind)
        {
            case WifiProbeKind.Connected when wifi.PrimarySsid is not null:
                _currentWifiSsid = wifi.PrimarySsid;
                CanFillCurrentWifi = true;
                CurrentWifiHint = $"当前 Wi-Fi：{string.Join(" / ", wifi.ConnectedSsids)}";
                break;

            case WifiProbeKind.AccessDenied:
                _currentWifiSsid = null;
                CanFillCurrentWifi = false;
                CurrentWifiHint = "系统未开启位置权限，无法读取 Wi-Fi（将先试内网再切外网）";
                break;

            case WifiProbeKind.NotConnected:
                _currentWifiSsid = null;
                CanFillCurrentWifi = false;
                CurrentWifiHint = "当前未连接 Wi-Fi（有线或断开时将优先试内网再切外网）";
                break;

            default:
                _currentWifiSsid = null;
                CanFillCurrentWifi = false;
                CurrentWifiHint = "当前无法获取 Wi-Fi 名称（将优先试内网再切外网）";
                break;
        }
    }

    public void FillCurrentWifi()
    {
        if (string.IsNullOrWhiteSpace(_currentWifiSsid))
            return;

        var existing = ConnectionRouteResolver.ParseWifiSsids(InternalWifiSsid);
        if (existing.Any(s => string.Equals(s, _currentWifiSsid, StringComparison.OrdinalIgnoreCase)))
            return;

        InternalWifiSsid = existing.Count == 0
            ? _currentWifiSsid
            : $"{string.Join(", ", existing)}, {_currentWifiSsid}";
    }

    public void NotifyMainStatusChanged()
    {
        if (_main.IsSettingsView)
            RefreshWifiStatus();

        OnPropertyChanged(nameof(HasSavedToken));
        OnPropertyChanged(nameof(IsMacOsStyle));
        OnPropertyChanged(nameof(IsWindowsStyle));
        OnPropertyChanged(nameof(ConnectionStatus));
        OnPropertyChanged(nameof(ActiveRoute));
        OnPropertyChanged(nameof(ConnectionStatusLabel));
        OnPropertyChanged(nameof(ConnectionError));
        OnPropertyChanged(nameof(ConnectionDetailText));
        OnPropertyChanged(nameof(IsConnectionError));
        OnPropertyChanged(nameof(RoutingRuleHint));
        OnPropertyChanged(nameof(TokenHelpUrl));
        OnPropertyChanged(nameof(HasTokenHelpUrl));
        OnPropertyChanged(nameof(TokenPlaceholder));
    }

    public void SetUiStyle(UiStyle style)
    {
        _main.SetUiStyle(style);
        OnPropertyChanged(nameof(IsMacOsStyle));
        OnPropertyChanged(nameof(IsWindowsStyle));
    }

    public void SetAutoStart(bool enabled)
    {
        StartupManager.SetEnabled(enabled);
        AutoStartEnabled = StartupManager.IsEnabled();
    }

    public void SaveAndConnect()
    {
        IsBusy = true;
        StatusMessage = null;

        var result = _main.SaveServerConfig(InternalUrl, ExternalUrl, InternalWifiSsid, TokenInput);
        IsBusy = false;
        if (result.Ok)
        {
            TokenInput = string.Empty;
            StatusMessage = "已保存，正在连接…";
            NotifyMainStatusChanged();
        }
        else
        {
            StatusMessage = result.Error ?? "保存失败";
        }
    }
}

public sealed record AddCandidateItem(
    string EntityId,
    string Name,
    string Domain,
    string? DeviceClass,
    string AreaLabel,
    bool JustAdded,
    bool IsUnavailable = false);

public partial class AddEntityViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    [ObservableProperty]
    public partial string Query { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? TargetAreaKey { get; set; }

    private string? _lastAddedId;
    private CancellationTokenSource? _addedCts;

    public AddEntityViewModel(MainViewModel main)
    {
        _main = main;
    }

    public IReadOnlyList<AddCandidateItem> Candidates => BuildCandidates();
    public bool IsEmpty => Candidates.Count == 0;

    partial void OnQueryChanged(string value) => RefreshCandidates();
    partial void OnTargetAreaKeyChanged(string? value) => RefreshCandidates();

    public void RefreshCandidates()
    {
        OnPropertyChanged(nameof(Candidates));
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void AddEntity(string entityId)
    {
        _main.AddEntityToDashboard(entityId, TargetAreaKey);
        _lastAddedId = entityId;
        RefreshCandidates();

        _addedCts?.Cancel();
        _addedCts?.Dispose();
        var cts = new CancellationTokenSource();
        _addedCts = cts;
        _ = ClearBadgeAfterAsync(entityId, cts.Token);
    }

    private async Task ClearBadgeAfterAsync(string entityId, CancellationToken ct)
    {
        try
        {
            await Task.Delay(1400, ct);
            if (!ct.IsCancellationRequested && _lastAddedId == entityId)
            {
                _lastAddedId = null;
                RefreshCandidates();
            }
        }
        catch (OperationCanceledException) { }
    }

    private IReadOnlyList<AddCandidateItem> BuildCandidates()
    {
        return _main.GetAddableEntities(Query, TargetAreaKey, _lastAddedId);
    }
}
