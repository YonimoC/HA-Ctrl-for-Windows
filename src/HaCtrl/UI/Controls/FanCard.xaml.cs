using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class FanCard : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(EntityItemViewModel), typeof(FanCard), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush TealBrush = new(Color.FromArgb(0xFF, 0x32, 0xAD, 0xE6));
    private static readonly SolidColorBrush WhiteBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    private bool _hovered;

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? EditRequested;
    public event Action<string>? RemoveRequested;

    public FanCard()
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
        ViewModel?.IsOn == true ? TealBrush : Palette.BadgeOffBackground;

    public Brush IconBadgeForeground =>
        ViewModel?.IsOn == true ? WhiteBrush : Palette.BadgeOffForeground;

    public string PowerTooltip => ViewModel?.IsOn == true ? "关闭风扇" : "打开风扇";

    public bool ShowSlider => ViewModel is not null && !ViewModel.IsEditMode && ViewModel.IsOn;

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FanCard card)
            card.BindViewModel(e.OldValue as EntityItemViewModel, e.NewValue as EntityItemViewModel);
    }

    private void BindViewModel(EntityItemViewModel? oldVm, EntityItemViewModel? newVm)
    {
        if (oldVm is not null) oldVm.PropertyChanged -= OnVmPropertyChanged;
        if (newVm is not null) newVm.PropertyChanged += OnVmPropertyChanged;
        Bindings.Update();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Bindings.Update();

    private void OnPowerBadgeClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.IsEditMode == true)
            EditRequested?.Invoke(ViewModel.EntityId);
        else
            ViewModel?.ActivateQuickAction();
    }

    private void OnSliderScrubbed(double pct) => ViewModel?.ScrubFanPercentage(pct);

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
