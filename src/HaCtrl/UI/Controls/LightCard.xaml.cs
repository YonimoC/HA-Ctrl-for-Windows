using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class LightCard : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(EntityItemViewModel), typeof(LightCard), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush AmberBrush = new(Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
    private static readonly SolidColorBrush WhiteBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    private bool _hovered;

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? EditRequested;
    public event Action<string>? RemoveRequested;

    public LightCard()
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
        ViewModel?.IsOn == true ? AmberBrush : Palette.BadgeOffBackground;

    public Brush IconBadgeForeground =>
        ViewModel?.IsOn == true ? WhiteBrush : Palette.BadgeOffForeground;

    public string PowerTooltip => ViewModel?.IsOn == true ? "关闭灯光" : "打开灯光";

    public bool ShowSlider =>
        ViewModel is not null && !ViewModel.IsEditMode && ViewModel.IsOn && (ViewModel.SupportsBrightness || ViewModel.SupportsColorTemp);

    public bool ShowModeToggle =>
        ViewModel is not null && !ViewModel.IsEditMode && ViewModel.IsOn && ViewModel.SupportsBrightness && ViewModel.SupportsColorTemp;

    public bool IsTempModeActive => ViewModel is not null && ViewModel.IsLightTempMode && ViewModel.SupportsColorTemp;

    public string ModeLabel => IsTempModeActive ? "色温" : "亮度";
    public string ModeIconName => IsTempModeActive ? "temp" : "sun";

    public double SliderMin => IsTempModeActive ? (ViewModel?.MinKelvin ?? 2000) : 1;
    public double SliderMax => IsTempModeActive ? (ViewModel?.MaxKelvin ?? 6500) : 100;
    public double SliderStep => IsTempModeActive ? 50 : 1;
    public string SliderUnit => IsTempModeActive ? "K" : "%";
    public double SliderValue => IsTempModeActive ? (ViewModel?.ColorTempKelvin ?? 4000) : (ViewModel?.BrightnessPct ?? 100);

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is LightCard card)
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

    private void OnModeToggleClick(object sender, RoutedEventArgs e) => ViewModel?.ToggleLightMode();

    private void OnSliderScrubbed(double val)
    {
        if (ViewModel is null) return;
        if (IsTempModeActive)
            ViewModel.ScrubLightKelvin(val);
        else
            ViewModel.ScrubLightBrightness(val);
    }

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
