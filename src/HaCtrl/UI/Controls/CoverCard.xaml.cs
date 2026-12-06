using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class CoverCard : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(EntityItemViewModel), typeof(CoverCard), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush GreenBrush = new(Color.FromArgb(0xFF, 0x30, 0xD1, 0x58));
    private static readonly SolidColorBrush WhiteBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    private bool _hovered;

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? EditRequested;
    public event Action<string>? RemoveRequested;

    public CoverCard()
    {
        InitializeComponent();
        Palette.PropertyChanged += (_, _) => Bindings.Update();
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
        ViewModel?.IsOn == true ? GreenBrush : Palette.BadgeOffBackground;

    public Brush IconBadgeForeground =>
        ViewModel?.IsOn == true ? WhiteBrush : Palette.BadgeOffForeground;

    public bool ShowActionButtons => ViewModel is not null && !ViewModel.IsEditMode;

    public bool ShowPositionSlider =>
        ViewModel is not null && !ViewModel.IsEditMode && ViewModel.ControlKind == EntityControlKind.PositionCover;

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CoverCard card)
            card.BindViewModel(e.OldValue as EntityItemViewModel, e.NewValue as EntityItemViewModel);
    }

    private void BindViewModel(EntityItemViewModel? oldVm, EntityItemViewModel? newVm)
    {
        if (oldVm is not null) oldVm.PropertyChanged -= OnVmPropertyChanged;
        if (newVm is not null) newVm.PropertyChanged += OnVmPropertyChanged;
        Bindings.Update();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Bindings.Update();

    private void OnOpenClick(object sender, RoutedEventArgs e) => ViewModel?.CallCoverCommand("open_cover");
    private void OnStopClick(object sender, RoutedEventArgs e) => ViewModel?.CallCoverCommand("stop_cover");
    private void OnCloseClick(object sender, RoutedEventArgs e) => ViewModel?.CallCoverCommand("close_cover");
    private void OnSliderScrubbed(double position) => ViewModel?.ScrubCoverPosition(position);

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
