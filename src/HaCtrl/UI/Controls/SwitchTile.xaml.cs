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

public sealed partial class SwitchTile : UserControl, IDetachableControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(EntityItemViewModel), typeof(SwitchTile), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush WhiteBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BlueBrush = new(Color.FromArgb(0xFF, 0x0A, 0x84, 0xFF));
    private static readonly SolidColorBrush AmberBrush = new(Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
    private static readonly SolidColorBrush TealBrush = new(Color.FromArgb(0xFF, 0x32, 0xAD, 0xE6));
    private static readonly SolidColorBrush PurpleBrush = new(Color.FromArgb(0xFF, 0xAF, 0x52, 0xDE));
    private static readonly SolidColorBrush IndigoBrush = new(Color.FromArgb(0xFF, 0x5E, 0x5C, 0xE6));
    private static readonly SolidColorBrush GreenBrush = new(Color.FromArgb(0xFF, 0x30, 0xD1, 0x58));

    private bool _hovered;
    private bool _cardPressPending;
    private Windows.Foundation.Point _cardPressOrigin;
    private bool _paletteSubscribed;
    private bool _vmSubscribed;
    private bool _detached;

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? DetailRequested;
    public event Action<string>? RemoveRequested;

    public SwitchTile()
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

    public bool IsActiveVisual => ViewModel is not null && !ViewModel.IsUnavailable && (ViewModel.IsOn || ViewModel.JustTriggered);

    public Brush CardBackground => IsUnavailable
        ? (_hovered ? Palette.TileOffBackground : Palette.TileUnavailableBackground)
        : (IsActiveVisual ? Palette.TileOnBackground : (_hovered ? Palette.TileOnBackground : Palette.TileOffBackground));

    public Brush CardBorderBrush => IsUnavailable
        ? Palette.TileUnavailableBorderBrush
        : (IsActiveVisual ? Palette.TileOnBorderBrush : Palette.TileBorderBrush);

    public Brush IconBadgeBackground
    {
        get
        {
            if (ViewModel is null) return Palette.BadgeOffBackground;
            if (ViewModel.IsUnavailable) return Palette.BadgeUnavailableBackground;
            if (ViewModel.JustTriggered) return GreenBrush;
            if (!ViewModel.IsOn && ViewModel.Domain is not ("scene" or "script"))
                return Palette.BadgeOffBackground;

            return ViewModel.Domain switch
            {
                "light" => AmberBrush,
                "fan" => TealBrush,
                "cover" => GreenBrush,
                "scene" => ViewModel.IsOn ? PurpleBrush : Palette.BadgeOffBackground,
                "script" or "automation" => ViewModel.IsOn ? IndigoBrush : Palette.BadgeOffBackground,
                _ => BlueBrush
            };
        }
    }

    public Brush IconBadgeForeground
    {
        get
        {
            if (ViewModel is null) return Palette.BadgeOffForeground;
            if (ViewModel.IsUnavailable) return Palette.BadgeUnavailableForeground;
            if (ViewModel.JustTriggered || ViewModel.IsOn) return WhiteBrush;
            return Palette.BadgeOffForeground;
        }
    }

    public Brush TitleForeground => IsUnavailable ? Palette.SecondaryText : Palette.PrimaryText;

    public Brush StatusForeground => IsUnavailable
        ? Palette.UnavailableAccentText
        : (ViewModel?.JustTriggered == true ? GreenBrush : Palette.SecondaryText);

    public string PowerTooltip => ViewModel?.Domain is "scene" or "script"
        ? "执行"
        : (ViewModel?.IsOn == true ? "关闭" : "开启");

    public string TileIconName
    {
        get
        {
            if (ViewModel is null) return "plug";
            if (ViewModel.JustTriggered) return "check";
            return VectorIcon.IconNameForDomain(ViewModel.Domain, ViewModel.DeviceClass);
        }
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SwitchTile tile)
            tile.BindViewModel(e.OldValue as EntityItemViewModel, e.NewValue as EntityItemViewModel);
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

    private void OnTilePointerPressed(object sender, PointerRoutedEventArgs e)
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

    private void OnTilePointerReleased(object sender, PointerRoutedEventArgs e)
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

    private void OnTilePointerCanceled(object sender, PointerRoutedEventArgs e) => _cardPressPending = false;

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null) RemoveRequested?.Invoke(ViewModel.EntityId);
    }

    private void OnTilePointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _hovered = true;
        Bindings.Update();
    }

    private void OnTilePointerExited(object sender, PointerRoutedEventArgs e)
    {
        _hovered = false;
        _cardPressPending = false;
        Bindings.Update();
    }
}
