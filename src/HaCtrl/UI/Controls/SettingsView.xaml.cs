using System.ComponentModel;
using System.Diagnostics;
using HaCtrl.Core.Models;
using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class SettingsView : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(SettingsViewModel), typeof(SettingsView), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush TransparentBrush = new(Color.FromArgb(0, 0, 0, 0));
    private static readonly SolidColorBrush ConnectedBrush = new(Color.FromArgb(0xFF, 0x30, 0xD1, 0x58));
    private static readonly SolidColorBrush ConnectingBrush = new(Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
    private static readonly SolidColorBrush ErrorBrush = new(Color.FromArgb(0xFF, 0xFF, 0x45, 0x3A));
    private static readonly SolidColorBrush DisconnectedBrush = new(Color.FromArgb(0xFF, 0x8E, 0x8E, 0x93));

    private bool _syncingToggle;
    private bool _paletteSubscribed;

    public ThemePalette Palette => ThemePalette.Current;

    public event Action? ReconnectRequested;

    public SettingsView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_paletteSubscribed)
        {
            Palette.PropertyChanged += OnPalettePropertyChanged;
            _paletteSubscribed = true;
        }
        Bindings.Update();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_paletteSubscribed)
        {
            Palette.PropertyChanged -= OnPalettePropertyChanged;
            _paletteSubscribed = false;
        }
    }

    private void OnPalettePropertyChanged(object? sender, PropertyChangedEventArgs e) => Bindings.Update();

    public SettingsViewModel? ViewModel
    {
        get => (SettingsViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public Brush StatusDotBrush => ViewModel?.ConnectionStatus switch
    {
        ConnectionStatus.Connected => ConnectedBrush,
        ConnectionStatus.Connecting => ConnectingBrush,
        ConnectionStatus.Error => ErrorBrush,
        _ => DisconnectedBrush
    };

    public Brush StatusDetailForeground => ViewModel?.IsConnectionError == true ? ErrorBrush : Palette.MutedText;

    public Brush MacOsTabBackground => ViewModel?.IsMacOsStyle == true ? Palette.PillActiveBackground : TransparentBrush;
    public Brush MacOsTabForeground => ViewModel?.IsMacOsStyle == true ? Palette.PillActiveForeground : Palette.SecondaryText;
    public Brush WindowsTabBackground => ViewModel?.IsWindowsStyle == true ? Palette.PillActiveBackground : TransparentBrush;
    public Brush WindowsTabForeground => ViewModel?.IsWindowsStyle == true ? Palette.PillActiveForeground : Palette.SecondaryText;

    public bool IsNotBusy => ViewModel is null || !ViewModel.IsBusy;
    public string SaveButtonLabel => ViewModel?.IsBusy == true ? "保存中…" : "保存并连接";

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SettingsView view)
            view.BindViewModel(e.OldValue as SettingsViewModel, e.NewValue as SettingsViewModel);
    }

    private void BindViewModel(SettingsViewModel? oldVm, SettingsViewModel? newVm)
    {
        if (oldVm is not null) oldVm.PropertyChanged -= OnVmPropertyChanged;
        if (newVm is not null) newVm.PropertyChanged += OnVmPropertyChanged;

        _syncingToggle = true;
        TokenBox.Password = string.Empty;
        Bindings.Update();
        _syncingToggle = false;
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        _syncingToggle = true;
        if (e.PropertyName == nameof(SettingsViewModel.TokenInput) && string.IsNullOrEmpty(ViewModel?.TokenInput))
            TokenBox.Password = string.Empty;

        // Avoid calling Bindings.Update() during typing/IME edits; only refresh bindings when
        // code-behind computed properties in SettingsView depend on these ViewModel properties.
        if (e.PropertyName is
            nameof(SettingsViewModel.ConnectionStatus) or
            nameof(SettingsViewModel.IsConnectionError) or
            nameof(SettingsViewModel.IsMacOsStyle) or
            nameof(SettingsViewModel.IsWindowsStyle) or
            nameof(SettingsViewModel.IsBusy) or
            null or "")
        {
            Bindings.Update();
        }
        _syncingToggle = false;
    }

    private void OnTokenChanged(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
            ViewModel.TokenInput = TokenBox.Password;
    }

    private void OnFillCurrentWifiClick(object sender, RoutedEventArgs e) => ViewModel?.FillCurrentWifi();

    private void OnSaveClick(object sender, RoutedEventArgs e) => ViewModel?.SaveAndConnect();

    private void OnSelectMacOsClick(object sender, RoutedEventArgs e) => ViewModel?.SetUiStyle(UiStyle.MacOs);
    private void OnSelectWindowsClick(object sender, RoutedEventArgs e) => ViewModel?.SetUiStyle(UiStyle.Windows);

    private void OnAutoStartToggled(object sender, RoutedEventArgs e)
    {
        if (_syncingToggle || ViewModel is null) return;
        if (sender is ToggleSwitch ts)
            ViewModel.SetAutoStart(ts.IsOn);
    }

    private void OnOpenTokenPageClick(object sender, RoutedEventArgs e)
    {
        string? url = ViewModel?.TokenHelpUrl;
        if (string.IsNullOrEmpty(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    private void OnReconnectClick(object sender, RoutedEventArgs e) => ReconnectRequested?.Invoke();
}
