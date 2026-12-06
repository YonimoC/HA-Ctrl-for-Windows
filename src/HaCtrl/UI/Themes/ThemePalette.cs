using CommunityToolkit.Mvvm.ComponentModel;
using HaCtrl.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Themes;

/// <summary>
/// Reactive visual token palette that updates instantaneously on both
/// Windows Light/Dark theme changes and macOS/Windows style switches.
/// </summary>
public sealed partial class ThemePalette : ObservableObject
{
    public static ThemePalette Current { get; } = new();

    private bool _isDark = true;
    private UiStyle _style = UiStyle.MacOs;

    public bool IsDark => _isDark;
    public UiStyle Style => _style;
    public bool IsMacOs => _style == UiStyle.MacOs;

    public CornerRadius PanelCornerRadius => IsMacOs ? new CornerRadius(20) : new CornerRadius(12);
    public CornerRadius ModuleCornerRadius => IsMacOs ? new CornerRadius(14) : new CornerRadius(10);
    public CornerRadius TileCornerRadius => IsMacOs ? new CornerRadius(12) : new CornerRadius(8);

    public Brush PanelBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x01, 0, 0, 0));
    public Brush PanelBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
    public Brush HeaderSeparatorBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF));

    public Brush ModuleBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
    public Brush ModuleBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));

    public Brush TileOffBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
    public Brush TileOnBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF));
    public Brush TileBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    public Brush TileOnBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

    public Brush PillBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
    public Brush PillActiveBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0x0A, 0x84, 0xFF));
    public Brush PillActiveForeground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    public Brush PrimaryText { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0xF5, 0xF7, 0xFA));
    public Brush SecondaryText { get; private set; } = new SolidColorBrush(Color.FromArgb(0xC0, 0xEB, 0xEB, 0xF5));
    public Brush MutedText { get; private set; } = new SolidColorBrush(Color.FromArgb(0x78, 0xEB, 0xEB, 0xF5));

    public Brush BadgeOffBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
    public Brush BadgeOffForeground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xD8, 0xF2, 0xF4, 0xF8));

    public Brush SliderTrackBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF));
    public Brush SliderTrackBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
    public Brush SliderFillBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xEA, 0xFF, 0xFF, 0xFF));
    public Brush SliderThumbBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    public Brush SliderTextOnTrack { get; private set; } = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));
    public Brush SliderTextOnFill { get; private set; } = new SolidColorBrush(Color.FromArgb(0xCC, 0x18, 0x18, 0x1C));

    public Brush InputBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));
    public Brush OverlayBackdrop { get; private set; } = new SolidColorBrush(Color.FromArgb(0x78, 0x00, 0x00, 0x00));
    public Brush OverlayCardBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xF0, 0x24, 0x26, 0x2E));

    public void Update(bool isDark, UiStyle style)
    {
        _isDark = isDark;
        _style = style;
        bool mac = style == UiStyle.MacOs;

        if (isDark)
        {
            PanelBackground = mac
                ? Brush(0x01, 0x00, 0x00, 0x00) // Hit-testable transparent over HostBackdropBrush
                : Brush(0xFF, 0x1C, 0x1E, 0x24);
            PanelBorderBrush = mac ? Brush(0x30, 0xFF, 0xFF, 0xFF) : Brush(0x20, 0xFF, 0xFF, 0xFF);
            HeaderSeparatorBrush = Brush(0x18, 0xFF, 0xFF, 0xFF);

            ModuleBackground = mac ? Brush(0x1E, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0x25, 0x28, 0x30);
            ModuleBorderBrush = mac ? Brush(0x1A, 0xFF, 0xFF, 0xFF) : Brush(0x16, 0xFF, 0xFF, 0xFF);

            TileOffBackground = mac ? Brush(0x14, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0x2D, 0x31, 0x3A);
            TileOnBackground = mac ? Brush(0x32, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0x36, 0x3B, 0x46);
            TileBorderBrush = mac ? Brush(0x14, 0xFF, 0xFF, 0xFF) : Brush(0x14, 0xFF, 0xFF, 0xFF);
            TileOnBorderBrush = mac ? Brush(0x3A, 0xFF, 0xFF, 0xFF) : Brush(0x2E, 0xFF, 0xFF, 0xFF);

            PillBackground = mac ? Brush(0x1E, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0x32, 0x36, 0x40);
            PillActiveBackground = Brush(0xFF, 0x0A, 0x84, 0xFF);
            PillActiveForeground = Brush(0xFF, 0xFF, 0xFF, 0xFF);

            PrimaryText = Brush(0xFF, 0xF5, 0xF7, 0xFA);
            SecondaryText = Brush(0xC2, 0xEB, 0xEB, 0xF5);
            MutedText = Brush(0x76, 0xEB, 0xEB, 0xF5);

            BadgeOffBackground = mac ? Brush(0x22, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0x3A, 0x3E, 0x48);
            BadgeOffForeground = Brush(0xDE, 0xF2, 0xF4, 0xF8);

            SliderTrackBackground = mac ? Brush(0x34, 0x00, 0x00, 0x00) : Brush(0xFF, 0x1B, 0x1D, 0x22);
            SliderTrackBorderBrush = mac ? Brush(0x22, 0xFF, 0xFF, 0xFF) : Brush(0x18, 0xFF, 0xFF, 0xFF);
            SliderFillBackground = Brush(0xFF, 0x0A, 0x84, 0xFF);
            SliderThumbBackground = Brush(0xFF, 0xFF, 0xFF, 0xFF);
            SliderTextOnTrack = Brush(0xCC, 0xFF, 0xFF, 0xFF);
            SliderTextOnFill = Brush(0xFF, 0xFF, 0xFF, 0xFF);

            InputBackground = mac ? Brush(0x1E, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0x2A, 0x2E, 0x36);
            OverlayBackdrop = Brush(0x78, 0x00, 0x00, 0x00);
            OverlayCardBackground = Brush(0xF5, 0x24, 0x27, 0x30);
        }
        else
        {
            PanelBackground = mac
                ? Brush(0x01, 0x00, 0x00, 0x00)
                : Brush(0xFF, 0xF4, 0xF5, 0xF7);
            PanelBorderBrush = mac ? Brush(0x45, 0xFF, 0xFF, 0xFF) : Brush(0x18, 0x00, 0x00, 0x00);
            HeaderSeparatorBrush = Brush(0x14, 0x00, 0x00, 0x00);

            ModuleBackground = mac ? Brush(0x72, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0xFF, 0xFF, 0xFF);
            ModuleBorderBrush = mac ? Brush(0x18, 0x00, 0x00, 0x00) : Brush(0x12, 0x00, 0x00, 0x00);

            TileOffBackground = mac ? Brush(0x5A, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0xEE, 0xF0, 0xF4);
            TileOnBackground = mac ? Brush(0xDA, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0xFF, 0xFF, 0xFF);
            TileBorderBrush = mac ? Brush(0x10, 0x00, 0x00, 0x00) : Brush(0x12, 0x00, 0x00, 0x00);
            TileOnBorderBrush = mac ? Brush(0x22, 0x00, 0x00, 0x00) : Brush(0x28, 0x0A, 0x84, 0xFF);

            PillBackground = mac ? Brush(0x16, 0x00, 0x00, 0x00) : Brush(0xFF, 0xE6, 0xE8, 0xEE);
            PillActiveBackground = Brush(0xFF, 0x0A, 0x84, 0xFF);
            PillActiveForeground = Brush(0xFF, 0xFF, 0xFF, 0xFF);

            PrimaryText = Brush(0xFF, 0x16, 0x17, 0x1C);
            SecondaryText = Brush(0xB8, 0x2C, 0x2E, 0x36);
            MutedText = Brush(0x7A, 0x3C, 0x3C, 0x43);

            BadgeOffBackground = mac ? Brush(0x18, 0x00, 0x00, 0x00) : Brush(0xFF, 0xE2, 0xE5, 0xEC);
            BadgeOffForeground = Brush(0xD8, 0x3A, 0x3C, 0x44);

            SliderTrackBackground = mac ? Brush(0x1C, 0x00, 0x00, 0x00) : Brush(0xFF, 0xDF, 0xE2, 0xE9);
            SliderTrackBorderBrush = mac ? Brush(0x18, 0x00, 0x00, 0x00) : Brush(0x18, 0x00, 0x00, 0x00);
            SliderFillBackground = Brush(0xFF, 0x0A, 0x84, 0xFF);
            SliderThumbBackground = Brush(0xFF, 0xFF, 0xFF, 0xFF);
            SliderTextOnTrack = Brush(0xCC, 0x1E, 0x20, 0x26);
            SliderTextOnFill = Brush(0xFF, 0xFF, 0xFF, 0xFF);

            InputBackground = mac ? Brush(0x88, 0xFF, 0xFF, 0xFF) : Brush(0xFF, 0xED, 0xEF, 0xF4);
            OverlayBackdrop = Brush(0x46, 0x00, 0x00, 0x00);
            OverlayCardBackground = Brush(0xFA, 0xFA, 0xFB, 0xFC);
        }

        OnPropertyChanged(string.Empty);
    }

    private static SolidColorBrush Brush(byte a, byte r, byte g, byte b) =>
        new(Color.FromArgb(a, r, g, b));
}
