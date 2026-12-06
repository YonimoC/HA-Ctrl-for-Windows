using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class SwitchTile : UserControl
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

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? EditRequested;
    public event Action<string>? RemoveRequested;

    public SwitchTile()
    {
        InitializeComponent();
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
        Palette.PropertyChanged += (_, _) => Bindings.Update();
    }

    public EntityItemViewModel? ViewModel
    {
        get => (EntityItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public bool IsActiveVisual => ViewModel is not null && (ViewModel.IsOn || ViewModel.JustTriggered);

    public Brush CardBackground =>
        IsActiveVisual ? Palette.TileOnBackground : (_hovered ? Palette.TileOnBackground : Palette.TileOffBackground);

    public Brush CardBorderBrush =>
        IsActiveVisual ? Palette.TileOnBorderBrush : Palette.TileBorderBrush;

    public Brush IconBadgeBackground
    {
        get
        {
            if (ViewModel is null) return Palette.BadgeOffBackground;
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
            if (ViewModel.JustTriggered || ViewModel.IsOn) return WhiteBrush;
            return Palette.BadgeOffForeground;
        }
    }

    public Brush StatusForeground =>
        ViewModel?.JustTriggered == true ? GreenBrush : Palette.SecondaryText;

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
        if (oldVm is not null) oldVm.PropertyChanged -= OnVmPropertyChanged;
        if (newVm is not null) newVm.PropertyChanged += OnVmPropertyChanged;
        Bindings.Update();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Bindings.Update();

    private void OnTilePointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (ViewModel is null) return;
        if (ViewModel.IsEditMode)
        {
            EditRequested?.Invoke(ViewModel.EntityId);
        }
        else if (ViewModel.Domain is not ("sensor" or "binary_sensor"))
        {
            ViewModel.ActivateQuickAction();
        }
        e.Handled = true;
    }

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
        Bindings.Update();
    }
}
