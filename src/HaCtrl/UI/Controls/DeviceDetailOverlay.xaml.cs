using System.ComponentModel;
using HaCtrl.Core.Models;
using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class DeviceDetailOverlay : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item),
        typeof(EntityItemViewModel),
        typeof(DeviceDetailOverlay),
        new PropertyMetadata(null, OnItemChanged));

    private static readonly SolidColorBrush WhiteBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BlueBrush = new(Color.FromArgb(0xFF, 0x0A, 0x84, 0xFF));
    private static readonly SolidColorBrush AmberBrush = new(Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
    private static readonly SolidColorBrush TealBrush = new(Color.FromArgb(0xFF, 0x32, 0xAD, 0xE6));
    private static readonly SolidColorBrush GreenBrush = new(Color.FromArgb(0xFF, 0x30, 0xD1, 0x58));
    private static readonly SolidColorBrush PurpleBrush = new(Color.FromArgb(0xFF, 0xAF, 0x52, 0xDE));
    private static readonly SolidColorBrush IndigoBrush = new(Color.FromArgb(0xFF, 0x5E, 0x5C, 0xE6));
    private static readonly SolidColorBrush HeatBrush = new(Color.FromArgb(0xFF, 0xFF, 0x7B, 0x29));
    private static readonly SolidColorBrush DryBrush = new(Color.FromArgb(0xFF, 0x7B, 0x61, 0xFF));
    private static readonly SolidColorBrush NeutralClimateBrush = new(Color.FromArgb(0xFF, 0x6E, 0x72, 0x7E));

    public ThemePalette Palette => ThemePalette.Current;

    public event Action? CloseRequested;

    private bool _paletteSubscribed;
    private bool _itemSubscribed;
    private string[] _renderedHvacModes = [];
    private string[] _renderedFanModes = [];
    private string[] _renderedFanPresetModes = [];

    public DeviceDetailOverlay()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public EntityItemViewModel? Item
    {
        get => (EntityItemViewModel?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    public double DesiredCardHeight
    {
        get
        {
            DetailCardBorder.Measure(new Windows.Foundation.Size(348, double.PositiveInfinity));
            return DetailCardBorder.DesiredSize.Height + 40;
        }
    }

    public bool IsUnavailable => Item?.IsUnavailable == true;
    private bool IsAvailable => Item is not null && !Item.IsUnavailable;

    public string ItemIconName => Item is not null
        ? (Item.JustTriggered ? "check" : VectorIcon.IconNameForDomain(Item.Domain, Item.DeviceClass))
        : "plug";

    public Brush BadgeBackground
    {
        get
        {
            if (Item is null) return Palette.BadgeOffBackground;
            if (Item.IsUnavailable) return Palette.BadgeUnavailableBackground;
            if (Item.JustTriggered) return GreenBrush;
            if (!Item.IsOn) return Palette.BadgeOffBackground;

            return Item.Domain switch
            {
                "light" => AmberBrush,
                "climate" => ClimateAccentBrush,
                "fan" => TealBrush,
                "cover" => GreenBrush,
                "scene" => PurpleBrush,
                "script" or "automation" => IndigoBrush,
                _ => BlueBrush
            };
        }
    }

    public Brush BadgeForeground
    {
        get
        {
            if (Item is null) return Palette.BadgeOffForeground;
            if (Item.IsUnavailable) return Palette.BadgeUnavailableForeground;
            if (Item.JustTriggered || Item.IsOn) return WhiteBrush;
            return Palette.BadgeOffForeground;
        }
    }

    public Brush StatusForeground => IsUnavailable
        ? Palette.UnavailableAccentText
        : (Item?.JustTriggered == true ? GreenBrush : Palette.SecondaryText);

    public string UnavailableTitle => Item?.IsUnknown == true ? "设备状态未知" : "设备当前不可用";
    public string UnavailableDescription => Item?.IsUnknown == true
        ? "Home Assistant 尚未上报有效状态，暂时无法操作该设备。"
        : "设备可能已断电、离线或网关不可达，恢复在线后会自动同步状态。";

    public bool ShowLightSection => IsAvailable && Item!.Domain == "light";
    public bool ShowLightBrightness => ShowLightSection && Item!.IsOn && Item.SupportsBrightness;
    public bool ShowLightColorTemp => ShowLightSection && Item!.IsOn && Item.SupportsColorTemp;
    public Brush LightPowerBackground => Item?.IsOn == true ? AmberBrush : Palette.OverlayPillBackground;
    public string LightPowerLabel => Item?.IsOn == true ? "关闭灯光" : "开启灯光";
    public double LightBrightnessValue => Item?.BrightnessPct ?? 100;
    public string LightBrightnessText => $"{Math.Round(LightBrightnessValue)}%";
    public double LightMinKelvin => Item?.MinKelvin ?? 2000;
    public double LightMaxKelvin => Item?.MaxKelvin ?? 6500;
    public double LightColorTempValue => Item?.ColorTempKelvin ?? 4000;
    public string LightColorTempText => $"{Math.Round(LightColorTempValue)}K";

    public bool ShowClimateSection => IsAvailable && Item!.Domain == "climate";
    public bool ShowClimateFanSection => ShowClimateSection && Item!.HasFanModes;
    public double ClimateMinTemp => Item?.ClimateMinTemp ?? 7;
    public double ClimateMaxTemp => Item?.ClimateMaxTemp ?? 35;
    public double ClimateStep => Item?.ClimateStep ?? 0.5;
    public string ClimateUnit => Item?.TemperatureUnit ?? "°";
    public double ClimateTargetValue => Math.Clamp(Item?.TargetTemperature ?? ClimateMinTemp, ClimateMinTemp, ClimateMaxTemp);
    public Brush ClimateAccentBrush => Item is null ? BlueBrush : AccentForClimateMode(Item.CurrentHvacMode);

    public bool ShowCoverSection => IsAvailable && Item!.Domain == "cover";
    public bool ShowCoverPositionSlider => ShowCoverSection && Item!.HasCoverPosition;
    public double CoverPositionValue => Item?.CoverPosition ?? 0;
    public string CoverPositionText => $"{Math.Round(CoverPositionValue)}%";
    private bool IsCoverOpen => Item?.IsOn == true;
    public Brush CoverOpenBackground => IsCoverOpen ? GreenBrush : Palette.OverlayPillBackground;
    public Brush CoverOpenForeground => IsCoverOpen ? WhiteBrush : Palette.PrimaryText;
    public Thickness CoverOpenBorderThickness => IsCoverOpen ? new Thickness(0) : new Thickness(1);
    public Brush CoverCloseBackground => !IsCoverOpen ? BlueBrush : Palette.OverlayPillBackground;
    public Brush CoverCloseForeground => !IsCoverOpen ? WhiteBrush : Palette.PrimaryText;
    public Thickness CoverCloseBorderThickness => !IsCoverOpen ? new Thickness(0) : new Thickness(1);

    public bool ShowFanSection => IsAvailable && Item!.Domain == "fan";
    public bool ShowFanSpeedSlider => ShowFanSection && Item!.IsOn && Item.HasFanPercentage;
    public bool ShowFanPresetSection => ShowFanSection && Item!.IsOn && Item.HasFanPresetModes;
    public Brush FanPowerBackground => Item?.IsOn == true ? TealBrush : Palette.OverlayPillBackground;
    public string FanPowerLabel => Item?.IsOn == true ? "关闭" : "开启";
    public double FanSpeedValue => Item?.FanPercentage ?? 100;
    public string FanSpeedText => $"{Math.Round(FanSpeedValue)}%";

    public bool ShowSensorSection => IsAvailable && Item!.Domain is "sensor" or "binary_sensor";
    public string SensorSubtitle => Item?.Domain == "binary_sensor" ? "二元传感器" : "传感器读数";

    public bool ShowDefaultToggleSection => IsAvailable && Item!.Domain is not ("light" or "climate" or "cover" or "fan" or "sensor" or "binary_sensor");

    private bool IsDefaultActive => Item is not null && (Item.JustTriggered || (Item.Domain is not ("scene" or "script") && Item.IsOn));

    public Brush DefaultPowerBackground
    {
        get
        {
            if (Item is null) return Palette.OverlayPillBackground;
            if (Item.JustTriggered) return GreenBrush;
            if (Item.Domain is "scene" or "script")
                return Item.Domain == "scene" ? PurpleBrush : IndigoBrush;
            return Item.IsOn ? BlueBrush : Palette.OverlayPillBackground;
        }
    }

    public string DefaultPowerLabel
    {
        get
        {
            if (Item is null) return "开启";
            if (Item.Domain is "scene" or "script")
                return Item.JustTriggered ? "已执行" : "执行";
            return Item.IsOn ? "关闭" : "开启";
        }
    }

    public Thickness PowerButtonBorderThickness =>
        (Item?.IsOn == true || Item?.JustTriggered == true || Item?.Domain is "scene" or "script")
            ? new Thickness(0)
            : new Thickness(1);

    public Brush PowerButtonForeground =>
        (Item?.IsOn == true || Item?.JustTriggered == true || Item?.Domain is "scene" or "script")
            ? WhiteBrush
            : Palette.PrimaryText;

    public bool HasLastUpdated => !string.IsNullOrEmpty(Item?.LastUpdatedDisplay);
    public string LastUpdatedFooterText => HasLastUpdated ? $"更新于 {Item!.LastUpdatedDisplay}" : string.Empty;

    private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DeviceDetailOverlay overlay)
            overlay.BindItem(e.OldValue as EntityItemViewModel, e.NewValue as EntityItemViewModel);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_paletteSubscribed)
        {
            Palette.PropertyChanged += OnPalettePropertyChanged;
            _paletteSubscribed = true;
        }
        if (Item is not null && !_itemSubscribed)
        {
            Item.PropertyChanged += OnItemPropertyChanged;
            _itemSubscribed = true;
        }
        RebuildClimateModes();
        RebuildClimateFanModes();
        RebuildFanPresetModes();
        RefreshAll();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_paletteSubscribed)
        {
            Palette.PropertyChanged -= OnPalettePropertyChanged;
            _paletteSubscribed = false;
        }
        if (Item is not null && _itemSubscribed)
        {
            Item.PropertyChanged -= OnItemPropertyChanged;
            _itemSubscribed = false;
        }
    }

    private void OnPalettePropertyChanged(object? sender, PropertyChangedEventArgs e) => RefreshAll();

    private void BindItem(EntityItemViewModel? oldItem, EntityItemViewModel? newItem)
    {
        if (oldItem is not null && _itemSubscribed)
        {
            oldItem.PropertyChanged -= OnItemPropertyChanged;
            _itemSubscribed = false;
        }
        if (newItem is not null)
        {
            newItem.PropertyChanged += OnItemPropertyChanged;
            _itemSubscribed = true;
        }

        RebuildClimateModes();
        RebuildClimateFanModes();
        RebuildFanPresetModes();
        RefreshAll();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(EntityItemViewModel.CurrentHvacMode) or nameof(EntityItemViewModel.AvailableHvacModes))
            RebuildClimateModes();
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(EntityItemViewModel.CurrentFanMode) or nameof(EntityItemViewModel.AvailableFanModes))
            RebuildClimateFanModes();
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(EntityItemViewModel.CurrentFanPresetMode) or nameof(EntityItemViewModel.AvailableFanPresetModes))
            RebuildFanPresetModes();

        RefreshAll();
    }

    private void RefreshAll()
    {
        Bindings.Update();
        UpdateClimateModeVisuals();
        UpdateClimateFanVisuals();
        UpdateFanPresetVisuals();
    }

    private void RebuildClimateModes()
    {
        var modes = (Item is not null && Item.Domain == "climate")
            ? Item.AvailableHvacModes
            : Array.Empty<string>();
        if (modes.SequenceEqual(_renderedHvacModes))
        {
            UpdateClimateModeVisuals();
            return;
        }

        _renderedHvacModes = [.. modes];
        ClimateModesGrid.Children.Clear();
        ClimateModesGrid.ColumnDefinitions.Clear();
        ClimateModesGrid.RowDefinitions.Clear();
        if (Item is null || Item.Domain != "climate" || modes.Count == 0) return;

        int cols = Math.Min(4, modes.Count);
        for (int c = 0; c < cols; c++)
            ClimateModesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int rows = (int)Math.Ceiling(modes.Count / (double)cols);
        for (int r = 0; r < rows; r++)
            ClimateModesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int i = 0; i < modes.Count; i++)
        {
            string mode = modes[i];
            var btn = new Button
            {
                Content = HvacLabels.TranslateMode(mode),
                Tag = mode,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(4, 6, 4, 6),
                MinWidth = 0,
                MinHeight = 28,
                CornerRadius = new CornerRadius(10),
                FontSize = 11.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            };
            btn.Click += (_, _) => Item?.SetHvacMode(mode);
            Grid.SetRow(btn, i / cols);
            Grid.SetColumn(btn, i % cols);
            ClimateModesGrid.Children.Add(btn);
        }

        UpdateClimateModeVisuals();
    }

    private void UpdateClimateModeVisuals()
    {
        if (Item is null || Item.Domain != "climate") return;
        string current = Item.CurrentHvacMode;
        Brush activeBrush = AccentForClimateMode(current);

        foreach (var child in ClimateModesGrid.Children)
        {
            if (child is Button btn && btn.Tag is string mode)
            {
                bool active = string.Equals(mode, current, StringComparison.Ordinal);
                btn.Background = active ? activeBrush : Palette.OverlayPillBackground;
                btn.BorderBrush = Palette.PillBorderBrush;
                btn.BorderThickness = active ? new Thickness(0) : new Thickness(1);
                btn.Foreground = active ? WhiteBrush : Palette.SecondaryText;
            }
        }
    }

    private void RebuildClimateFanModes()
    {
        var rawModes = (Item is not null && Item.Domain == "climate")
            ? Item.AvailableFanModes
            : Array.Empty<string>();
        var modes = rawModes.Count <= 1 ? Array.Empty<string>() : rawModes;
        if (modes.SequenceEqual(_renderedFanModes))
        {
            UpdateClimateFanVisuals();
            return;
        }

        _renderedFanModes = [.. modes];
        ClimateFanModesGrid.Children.Clear();
        ClimateFanModesGrid.ColumnDefinitions.Clear();
        ClimateFanModesGrid.RowDefinitions.Clear();
        if (Item is null || Item.Domain != "climate" || modes.Count == 0) return;

        int cols = Math.Min(4, modes.Count);
        for (int c = 0; c < cols; c++)
            ClimateFanModesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int rows = (int)Math.Ceiling(modes.Count / (double)cols);
        for (int r = 0; r < rows; r++)
            ClimateFanModesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int i = 0; i < modes.Count; i++)
        {
            string mode = modes[i];
            var btn = new Button
            {
                Content = HvacLabels.TranslateFanMode(mode),
                Tag = mode,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(4, 5, 4, 5),
                MinWidth = 0,
                MinHeight = 26,
                CornerRadius = new CornerRadius(10),
                FontSize = 11
            };
            btn.Click += (_, _) => Item?.SetFanMode(mode);
            Grid.SetRow(btn, i / cols);
            Grid.SetColumn(btn, i % cols);
            ClimateFanModesGrid.Children.Add(btn);
        }

        UpdateClimateFanVisuals();
    }

    private void UpdateClimateFanVisuals()
    {
        if (Item is null || Item.Domain != "climate") return;
        string? current = Item.CurrentFanMode;

        foreach (var child in ClimateFanModesGrid.Children)
        {
            if (child is Button btn && btn.Tag is string mode)
            {
                bool active = string.Equals(mode, current, StringComparison.Ordinal);
                btn.Background = active ? TealBrush : Palette.OverlayPillBackground;
                btn.BorderBrush = Palette.PillBorderBrush;
                btn.BorderThickness = active ? new Thickness(0) : new Thickness(1);
                btn.Foreground = active ? WhiteBrush : Palette.SecondaryText;
            }
        }
    }

    private void RebuildFanPresetModes()
    {
        var modes = (Item is not null && Item.Domain == "fan")
            ? Item.AvailableFanPresetModes
            : Array.Empty<string>();
        if (modes.SequenceEqual(_renderedFanPresetModes))
        {
            UpdateFanPresetVisuals();
            return;
        }

        _renderedFanPresetModes = [.. modes];
        FanPresetModesGrid.Children.Clear();
        FanPresetModesGrid.ColumnDefinitions.Clear();
        FanPresetModesGrid.RowDefinitions.Clear();
        if (Item is null || Item.Domain != "fan" || modes.Count == 0) return;

        int cols = Math.Min(4, modes.Count);
        for (int c = 0; c < cols; c++)
            FanPresetModesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int rows = (int)Math.Ceiling(modes.Count / (double)cols);
        for (int r = 0; r < rows; r++)
            FanPresetModesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int i = 0; i < modes.Count; i++)
        {
            string mode = modes[i];
            var btn = new Button
            {
                Content = HvacLabels.TranslatePresetMode(mode),
                Tag = mode,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(4, 5, 4, 5),
                MinWidth = 0,
                MinHeight = 26,
                CornerRadius = new CornerRadius(10),
                FontSize = 11
            };
            btn.Click += (_, _) => Item?.SetFanPresetMode(mode);
            Grid.SetRow(btn, i / cols);
            Grid.SetColumn(btn, i % cols);
            FanPresetModesGrid.Children.Add(btn);
        }

        UpdateFanPresetVisuals();
    }

    private void UpdateFanPresetVisuals()
    {
        if (Item is null || Item.Domain != "fan") return;
        string? current = Item.CurrentFanPresetMode;

        foreach (var child in FanPresetModesGrid.Children)
        {
            if (child is Button btn && btn.Tag is string mode)
            {
                bool active = string.Equals(mode, current, StringComparison.OrdinalIgnoreCase);
                btn.Background = active ? TealBrush : Palette.OverlayPillBackground;
                btn.BorderBrush = Palette.PillBorderBrush;
                btn.BorderThickness = active ? new Thickness(0) : new Thickness(1);
                btn.Foreground = active ? WhiteBrush : Palette.SecondaryText;
            }
        }
    }

    private static Brush AccentForClimateMode(string mode) => mode switch
    {
        "heat" => HeatBrush,
        "cool" => BlueBrush,
        "dry" => DryBrush,
        "heat_cool" or "auto" => GreenBrush,
        "fan_only" => TealBrush,
        _ => NeutralClimateBrush
    };

    private void OnBackdropPressed(object sender, PointerRoutedEventArgs e) => CloseRequested?.Invoke();
    private void OnCardPressed(object sender, PointerRoutedEventArgs e) => e.Handled = true;
    private void OnCloseClick(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    private void OnQuickActionClick(object sender, RoutedEventArgs e) => Item?.ActivateQuickAction();
    private void OnLightBrightnessScrubbed(double val) => Item?.ScrubLightBrightness(val);
    private void OnLightKelvinScrubbed(double val) => Item?.ScrubLightKelvin(val);
    private void OnClimateDecreaseClick(object sender, RoutedEventArgs e) => Item?.AdjustClimateTarget(-1);
    private void OnClimateIncreaseClick(object sender, RoutedEventArgs e) => Item?.AdjustClimateTarget(+1);
    private void OnClimateTempScrubbed(double val) => Item?.SetClimateTargetTemperature(val);
    private void OnCoverOpenClick(object sender, RoutedEventArgs e) => Item?.CallCoverCommand("open_cover");
    private void OnCoverStopClick(object sender, RoutedEventArgs e) => Item?.CallCoverCommand("stop_cover");
    private void OnCoverCloseClick(object sender, RoutedEventArgs e) => Item?.CallCoverCommand("close_cover");
    private void OnCoverPositionScrubbed(double val) => Item?.ScrubCoverPosition(val);
    private void OnFanSpeedScrubbed(double val) => Item?.ScrubFanPercentage(val);
}
