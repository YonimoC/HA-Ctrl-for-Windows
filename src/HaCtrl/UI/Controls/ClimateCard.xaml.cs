using System.ComponentModel;
using HaCtrl.Core.Models;
using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class ClimateCard : UserControl, IDetachableControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(EntityItemViewModel), typeof(ClimateCard), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush WhiteBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush CoolBrush = new(Color.FromArgb(0xFF, 0x0A, 0x84, 0xFF));
    private static readonly SolidColorBrush HeatBrush = new(Color.FromArgb(0xFF, 0xFF, 0x7B, 0x29));
    private static readonly SolidColorBrush DryBrush = new(Color.FromArgb(0xFF, 0x7B, 0x61, 0xFF));
    private static readonly SolidColorBrush AutoBrush = new(Color.FromArgb(0xFF, 0x30, 0xD1, 0x58));
    private static readonly SolidColorBrush FanBrush = new(Color.FromArgb(0xFF, 0x32, 0xAD, 0xE6));
    private static readonly SolidColorBrush NeutralClimateBrush = new(Color.FromArgb(0xFF, 0x6E, 0x72, 0x7E));

    private bool _hovered;
    private bool _cardPressPending;
    private Windows.Foundation.Point _cardPressOrigin;
    private bool _paletteSubscribed;
    private bool _vmSubscribed;
    private bool _detached;
    private string[] _renderedHvacModes = [];
    private string[] _renderedFanModes = [];

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? DetailRequested;
    public event Action<string>? RemoveRequested;

    public ClimateCard()
    {
        InitializeComponent();
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public EntityItemViewModel? ViewModel
    {
        get => (EntityItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public bool IsUnavailable => ViewModel?.IsUnavailable == true;
    public bool IsNotEditMode => ViewModel?.IsEditMode != true;
    public bool CanQuickToggle => ViewModel?.CanQuickToggle == true;
    public double CardContentOpacity => IsUnavailable ? 0.78 : 1.0;
    public bool ShowOnlineControls => ViewModel is not null && !ViewModel.IsUnavailable;
    public bool ShowFanPanel => ShowOnlineControls && ViewModel!.IsClimateFanExpanded;

    public Brush CardBackground => IsUnavailable
        ? (_hovered ? Palette.TileOffBackground : Palette.TileUnavailableBackground)
        : (ViewModel?.IsOn == true ? Palette.TileOnBackground : (_hovered ? Palette.TileOnBackground : Palette.TileOffBackground));

    public Brush CardBorderBrush => IsUnavailable
        ? Palette.TileUnavailableBorderBrush
        : (ViewModel?.IsOn == true ? Palette.TileOnBorderBrush : Palette.TileBorderBrush);

    public Brush IconBadgeBackground => IsUnavailable
        ? Palette.BadgeUnavailableBackground
        : (ViewModel?.IsOn == true ? AccentForMode(ViewModel.CurrentHvacMode) : Palette.BadgeOffBackground);

    public Brush IconBadgeForeground => IsUnavailable
        ? Palette.BadgeUnavailableForeground
        : (ViewModel?.IsOn == true ? WhiteBrush : Palette.BadgeOffForeground);

    public Brush TitleForeground => Palette.SecondaryText;
    public string PowerTooltip => ViewModel?.IsOn == true ? "关闭空调" : "打开空调";

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ClimateCard card) card.BindViewModel(e.OldValue as EntityItemViewModel, e.NewValue as EntityItemViewModel);
    }

    private void BindViewModel(EntityItemViewModel? oldVm, EntityItemViewModel? newVm)
    {
        if (oldVm is not null && _vmSubscribed)
        {
            oldVm.PropertyChanged -= OnVmPropertyChanged;
            _vmSubscribed = false;
        }
        if (!_detached && newVm is not null)
        {
            newVm.PropertyChanged += OnVmPropertyChanged;
            _vmSubscribed = true;
        }

        if (_detached) return;
        RebuildModeButtons();
        RebuildFanModeButtons();
        RefreshVisuals();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_detached) return;
        if (!_paletteSubscribed)
        {
            Palette.PropertyChanged += OnPalettePropertyChanged;
            _paletteSubscribed = true;
        }
        if (ViewModel is not null && !_vmSubscribed)
        {
            ViewModel.PropertyChanged += OnVmPropertyChanged;
            _vmSubscribed = true;
        }
        RebuildModeButtons();
        RebuildFanModeButtons();
        RefreshVisuals();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        UnsubscribeListeners();
    }

    public void Detach()
    {
        if (_detached) return;
        _detached = true;
        UnsubscribeListeners();
        ModesGrid.Children.Clear();
        FanModesGrid.Children.Clear();
        _renderedHvacModes = [];
        _renderedFanModes = [];
        Bindings.StopTracking();
    }

    private void UnsubscribeListeners()
    {
        if (_paletteSubscribed)
        {
            Palette.PropertyChanged -= OnPalettePropertyChanged;
            _paletteSubscribed = false;
        }
        if (ViewModel is not null && _vmSubscribed)
        {
            ViewModel.PropertyChanged -= OnVmPropertyChanged;
            _vmSubscribed = false;
        }
    }

    private void OnPalettePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_detached) RefreshVisuals();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_detached) return;
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(EntityItemViewModel.CurrentHvacMode) or nameof(EntityItemViewModel.AvailableHvacModes))
        {
            RebuildModeButtons();
        }
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(EntityItemViewModel.CurrentFanMode) or nameof(EntityItemViewModel.AvailableFanModes))
        {
            RebuildFanModeButtons();
        }

        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        if (_detached) return;
        Bindings.Update();
        UpdateModeButtonVisuals();
        UpdateFanButtonVisuals();
    }

    private void RebuildModeButtons()
    {
        var modes = ViewModel?.AvailableHvacModes ?? Array.Empty<string>();
        if (modes.SequenceEqual(_renderedHvacModes))
        {
            UpdateModeButtonVisuals();
            return;
        }

        _renderedHvacModes = [.. modes];
        ModesGrid.Children.Clear();
        ModesGrid.ColumnDefinitions.Clear();
        if (ViewModel is null) return;

        for (int i = 0; i < modes.Count; i++)
        {
            string mode = modes[i];
            ModesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var btn = new Button
            {
                Content = HvacLabels.TranslateMode(mode),
                Tag = mode,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(4, 6, 4, 6),
                MinWidth = 0,
                MinHeight = 28,
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(0),
                FontSize = 11.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            };
            btn.Click += (_, _) => ViewModel?.SetHvacMode(mode);
            Grid.SetColumn(btn, i);
            ModesGrid.Children.Add(btn);
        }

        UpdateModeButtonVisuals();
    }

    private void UpdateModeButtonVisuals()
    {
        if (ViewModel is null) return;
        string current = ViewModel.CurrentHvacMode;
        Brush activeBrush = AccentForMode(current);

        foreach (var child in ModesGrid.Children)
        {
            if (child is Button btn && btn.Tag is string mode)
            {
                bool active = string.Equals(mode, current, StringComparison.Ordinal);
                btn.Background = active ? activeBrush : Palette.PillBackground;
                btn.BorderBrush = Palette.PillBorderBrush;
                btn.BorderThickness = active ? new Thickness(0) : new Thickness(1);
                btn.Foreground = active ? WhiteBrush : Palette.SecondaryText;
            }
        }
    }

    private void RebuildFanModeButtons()
    {
        var modes = ViewModel?.AvailableFanModes ?? Array.Empty<string>();
        var effectiveModes = modes.Count <= 1 ? Array.Empty<string>() : modes;
        if (effectiveModes.SequenceEqual(_renderedFanModes))
        {
            UpdateFanButtonVisuals();
            return;
        }

        _renderedFanModes = [.. effectiveModes];
        FanModesGrid.Children.Clear();
        FanModesGrid.ColumnDefinitions.Clear();
        FanModesGrid.RowDefinitions.Clear();
        if (ViewModel is null || effectiveModes.Count == 0) return;

        int cols = Math.Min(4, effectiveModes.Count);
        for (int c = 0; c < cols; c++)
            FanModesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int rows = (int)Math.Ceiling(effectiveModes.Count / (double)cols);
        for (int r = 0; r < rows; r++)
            FanModesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int i = 0; i < effectiveModes.Count; i++)
        {
            string mode = effectiveModes[i];
            var btn = new Button
            {
                Content = HvacLabels.TranslateFanMode(mode),
                Tag = mode,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(4, 5, 4, 5),
                MinWidth = 0,
                MinHeight = 26,
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(0),
                FontSize = 11
            };
            btn.Click += (_, _) => ViewModel?.SetFanMode(mode);
            Grid.SetRow(btn, i / cols);
            Grid.SetColumn(btn, i % cols);
            FanModesGrid.Children.Add(btn);
        }

        UpdateFanButtonVisuals();
    }

    private void UpdateFanButtonVisuals()
    {
        if (ViewModel is null) return;
        string? current = ViewModel.CurrentFanMode;

        foreach (var child in FanModesGrid.Children)
        {
            if (child is Button btn && btn.Tag is string mode)
            {
                bool active = string.Equals(mode, current, StringComparison.Ordinal);
                btn.Background = active ? FanBrush : Palette.PillBackground;
                btn.BorderBrush = Palette.PillBorderBrush;
                btn.BorderThickness = active ? new Thickness(0) : new Thickness(1);
                btn.Foreground = active ? WhiteBrush : Palette.SecondaryText;
            }
        }
    }

    private static Brush AccentForMode(string mode) => mode switch
    {
        "heat" => HeatBrush,
        "cool" => CoolBrush,
        "dry" => DryBrush,
        "heat_cool" or "auto" => AutoBrush,
        "fan_only" => FanBrush,
        _ => NeutralClimateBrush
    };

    private void OnPowerBadgeClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.CanQuickToggle == true)
            ViewModel.ActivateQuickAction();
    }

    private void OnDecreaseTempClick(object sender, RoutedEventArgs e) => ViewModel?.AdjustClimateTarget(-1);
    private void OnIncreaseTempClick(object sender, RoutedEventArgs e) => ViewModel?.AdjustClimateTarget(+1);
    private void OnFanExpandClick(object sender, RoutedEventArgs e) => ViewModel?.ToggleClimateFanExpanded();

    private void OnCardPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (ViewModel is null || ViewModel.IsEditMode) return;
        var pt = e.GetCurrentPoint(CardBorder);
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse && !pt.Properties.IsLeftButtonPressed)
            return;
        if (CardInteractionHelper.IsFromInteractiveChild(e.OriginalSource, CardBorder))
            return;

        _cardPressPending = true;
        _cardPressOrigin = pt.Position;
    }

    private void OnCardPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_cardPressPending) return;
        _cardPressPending = false;
        if (ViewModel is null || ViewModel.IsEditMode) return;
        if (CardInteractionHelper.IsFromInteractiveChild(e.OriginalSource, CardBorder)) return;

        var pos = e.GetCurrentPoint(CardBorder).Position;
        double dx = pos.X - _cardPressOrigin.X;
        double dy = pos.Y - _cardPressOrigin.Y;
        if (dx * dx + dy * dy <= 64.0)
        {
            DetailRequested?.Invoke(ViewModel.EntityId);
            e.Handled = true;
        }
    }

    private void OnCardPointerCanceled(object sender, PointerRoutedEventArgs e) => _cardPressPending = false;

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null) RemoveRequested?.Invoke(ViewModel.EntityId);
    }

    private void OnCardPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _hovered = true;
        Bindings.Update();
    }

    private void OnCardPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _hovered = false;
        _cardPressPending = false;
        Bindings.Update();
    }
}
