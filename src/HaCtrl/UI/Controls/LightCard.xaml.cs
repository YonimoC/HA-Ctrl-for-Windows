using System.ComponentModel;
using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class LightCard : UserControl, IDetachableControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(EntityItemViewModel), typeof(LightCard), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush AmberBrush = new(Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
    private static readonly SolidColorBrush WhiteBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    private bool _hovered;
    private bool _cardPressPending;
    private Windows.Foundation.Point _cardPressOrigin;
    private bool _paletteSubscribed;
    private bool _vmSubscribed;
    private bool _detached;

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? DetailRequested;
    public event Action<string>? RemoveRequested;

    public LightCard()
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

    public Brush CardBackground => IsUnavailable
        ? (_hovered ? Palette.TileOffBackground : Palette.TileUnavailableBackground)
        : (ViewModel?.IsOn == true ? Palette.TileOnBackground : (_hovered ? Palette.TileOnBackground : Palette.TileOffBackground));

    public Brush CardBorderBrush => IsUnavailable
        ? Palette.TileUnavailableBorderBrush
        : (ViewModel?.IsOn == true ? Palette.TileOnBorderBrush : Palette.TileBorderBrush);

    public Brush IconBadgeBackground => IsUnavailable
        ? Palette.BadgeUnavailableBackground
        : (ViewModel?.IsOn == true ? AmberBrush : Palette.BadgeOffBackground);

    public Brush IconBadgeForeground => IsUnavailable
        ? Palette.BadgeUnavailableForeground
        : (ViewModel?.IsOn == true ? WhiteBrush : Palette.BadgeOffForeground);

    public Brush TitleForeground => IsUnavailable ? Palette.SecondaryText : Palette.PrimaryText;
    public Brush StatusForeground => IsUnavailable ? Palette.UnavailableAccentText : Palette.SecondaryText;

    public string PowerTooltip => ViewModel?.IsOn == true ? "关闭灯光" : "打开灯光";

    public bool ShowSlider =>
        ViewModel is not null && !ViewModel.IsEditMode && !ViewModel.IsUnavailable && ViewModel.IsOn && (ViewModel.SupportsBrightness || ViewModel.SupportsColorTemp);

    public bool ShowModeToggle =>
        ViewModel is not null && !ViewModel.IsEditMode && !ViewModel.IsUnavailable && ViewModel.IsOn && ViewModel.SupportsBrightness && ViewModel.SupportsColorTemp;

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
        if (!_detached)
            Bindings.Update();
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
        Bindings.Update();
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
        LightSlider.Detach();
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
        if (!_detached) Bindings.Update();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_detached) Bindings.Update();
    }

    private void OnPowerBadgeClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.CanQuickToggle == true)
            ViewModel.ActivateQuickAction();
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
