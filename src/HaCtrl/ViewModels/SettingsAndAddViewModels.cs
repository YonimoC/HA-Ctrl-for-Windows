using CommunityToolkit.Mvvm.ComponentModel;
using HaCtrl.Core.HomeAssistant;
using HaCtrl.Core.Models;
using HaCtrl.Core.Storage;

namespace HaCtrl.ViewModels;

public sealed record AreaFilterChip(string? AreaKey, string Name, bool IsSelected);

public partial class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    [ObservableProperty]
    public partial string ServerUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TokenInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    [ObservableProperty]
    public partial bool AutoStartEnabled { get; set; }

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        SyncFromMain();
    }

    public bool HasSavedToken => _main.HasSavedToken;
    public bool IsMacOsStyle => _main.UiStyle == UiStyle.MacOs;
    public bool IsWindowsStyle => _main.UiStyle == UiStyle.Windows;
    public ConnectionStatus ConnectionStatus => _main.Status;
    public string? ConnectionError => _main.StatusError;
    public string? TokenHelpUrl => HaUrlHelper.TokenPageUrl(_main.ServerUrl);
    public bool HasTokenHelpUrl => !string.IsNullOrEmpty(TokenHelpUrl);

    public string ConnectionStatusLabel => ConnectionStatus switch
    {
        ConnectionStatus.Connected => "已连接",
        ConnectionStatus.Connecting => "连接中…",
        ConnectionStatus.Error => "连接失败",
        _ => "未连接"
    };

    public string TokenPlaceholder => HasSavedToken ? "已保存，留空则不修改" : "粘贴长期访问令牌";

    public void SyncFromMain()
    {
        ServerUrl = _main.ServerUrl;
        AutoStartEnabled = StartupManager.IsEnabled();
        NotifyMainStatusChanged();
    }

    public void NotifyMainStatusChanged()
    {
        OnPropertyChanged(nameof(HasSavedToken));
        OnPropertyChanged(nameof(IsMacOsStyle));
        OnPropertyChanged(nameof(IsWindowsStyle));
        OnPropertyChanged(nameof(ConnectionStatus));
        OnPropertyChanged(nameof(ConnectionStatusLabel));
        OnPropertyChanged(nameof(ConnectionError));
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

        var result = _main.SaveServerConfig(ServerUrl, TokenInput);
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
    bool JustAdded);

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
