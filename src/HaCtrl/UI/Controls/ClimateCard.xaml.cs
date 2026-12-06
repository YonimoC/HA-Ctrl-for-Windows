using HaCtrl.Core.Models;
using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class ClimateCard : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(EntityItemViewModel), typeof(ClimateCard), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush WhiteBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush CoolBrush = new(Color.FromArgb(0xFF, 0x0A, 0x84, 0xFF));
    private static readonly SolidColorBrush HeatBrush = new(Color.FromArgb(0xFF, 0xFF, 0x7B, 0x29));
    private static readonly SolidColorBrush DryBrush = new(Color.FromArgb(0xFF, 0x7B, 0x61, 0xFF));
    private static readonly SolidColorBrush AutoBrush = new(Color.FromArgb(0xFF, 0x30, 0xD1, 0x58));
    private static readonly SolidColorBrush FanBrush = new(Color.FromArgb(0xFF, 0x32, 0xAD, 0xE6));

    private bool _hovered;

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? EditRequested;
    public event Action<string>? RemoveRequested;

    public ClimateCard()
    {
        InitializeComponent();
        Palette.PropertyChanged += (_, _) => RefreshVisuals();
    }

    public EntityItemViewModel? ViewModel
    {
        get => (EntityItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public Brush CardBackground =>
        ViewModel?.IsOn == true ? Palette.TileOnBackground : (_hovered ? Palette.TileOnBackground : Palette.TileOffBackground);

    public Brush CardBorderBrush =>
        ViewModel?.IsOn == true ? Palette.TileOnBorderBrush : Palette.TileBorderBrush;

    public Brush IconBadgeBackground =>
        ViewModel?.IsOn == true ? AccentForMode(ViewModel.CurrentHvacMode) : Palette.BadgeOffBackground;

    public Brush IconBadgeForeground =>
        ViewModel?.IsOn == true ? WhiteBrush : Palette.BadgeOffForeground;

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ClimateCard card) card.BindViewModel(e.OldValue as EntityItemViewModel, e.NewValue as EntityItemViewModel);
    }

    private void BindViewModel(EntityItemViewModel? oldVm, EntityItemViewModel? newVm)
    {
        if (oldVm is not null)
            oldVm.PropertyChanged -= OnVmPropertyChanged;
        if (newVm is not null)
            newVm.PropertyChanged += OnVmPropertyChanged;

        RebuildModeButtons();
        RebuildFanModeButtons();
        RefreshVisuals();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EntityItemViewModel.CurrentHvacMode) or nameof(EntityItemViewModel.AvailableHvacModes))
            RebuildModeButtons();
        if (e.PropertyName is nameof(EntityItemViewModel.CurrentFanMode) or nameof(EntityItemViewModel.AvailableFanModes))
            RebuildFanModeButtons();

        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        Bindings.Update();
        UpdateModeButtonVisuals();
        UpdateFanButtonVisuals();
    }

    private void RebuildModeButtons()
    {
        ModesGrid.Children.Clear();
        ModesGrid.ColumnDefinitions.Clear();
        if (ViewModel is null) return;

        var modes = ViewModel.AvailableHvacModes;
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
                CornerRadius = new CornerRadius(8),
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
                btn.Foreground = active ? WhiteBrush : Palette.SecondaryText;
            }
        }
    }

    private void RebuildFanModeButtons()
    {
        FanModesGrid.Children.Clear();
        FanModesGrid.ColumnDefinitions.Clear();
        FanModesGrid.RowDefinitions.Clear();
        if (ViewModel is null) return;

        var modes = ViewModel.AvailableFanModes;
        if (modes.Count <= 1) return;

        int cols = Math.Min(4, modes.Count);
        for (int c = 0; c < cols; c++)
            FanModesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int rows = (int)Math.Ceiling(modes.Count / (double)cols);
        for (int r = 0; r < rows; r++)
            FanModesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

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
                CornerRadius = new CornerRadius(7),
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
        _ => new SolidColorBrush(Color.FromArgb(0xFF, 0x6E, 0x72, 0x7E))
    };

    private void OnDecreaseTempClick(object sender, RoutedEventArgs e) => ViewModel?.AdjustClimateTarget(-1);
    private void OnIncreaseTempClick(object sender, RoutedEventArgs e) => ViewModel?.AdjustClimateTarget(+1);
    private void OnFanExpandClick(object sender, RoutedEventArgs e) => ViewModel?.ToggleClimateFanExpanded();

    private void OnCardPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (ViewModel?.IsEditMode == true)
        {
            EditRequested?.Invoke(ViewModel.EntityId);
            e.Handled = true;
        }
    }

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
        Bindings.Update();
    }
}
