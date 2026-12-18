using CommunityToolkit.Mvvm.ComponentModel;
using HaCtrl.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using WinPoint = Windows.Foundation.Point;

namespace HaCtrl.UI.Themes;

/// <summary>
/// Reactive visual token palette supporting macOS Liquid Glass (Fresnel specular rims,
/// inner caustic highlights, and translucent crystal layers) as well as clean opaque Windows cards.
/// </summary>
public sealed partial class ThemePalette : ObservableObject
{
    public static ThemePalette Current { get; } = new();

    private bool _isDark = true;
    private UiStyle _style = UiStyle.MacOs;

    public bool IsDark => _isDark;
    public UiStyle Style => _style;
    public bool IsMacOs => _style == UiStyle.MacOs;

    public CornerRadius PanelCornerRadius => IsMacOs ? new CornerRadius(24) : new CornerRadius(12);
    public CornerRadius PanelTopSheenCornerRadius => IsMacOs ? new CornerRadius(23, 23, 0, 0) : new CornerRadius(11, 11, 0, 0);
    public CornerRadius ModuleCornerRadius => IsMacOs ? new CornerRadius(18) : new CornerRadius(10);
    public CornerRadius TileCornerRadius => IsMacOs ? new CornerRadius(14) : new CornerRadius(8);

    public Brush PanelBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x01, 0, 0, 0));
    public Brush PanelBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x52, 0xFF, 0xFF, 0xFF));
    public Brush PanelTopSheenBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x00, 0, 0, 0));
    public Brush HeaderSeparatorBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));

    public Brush ModuleBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
    public Brush ModuleBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));

    public Brush TileOffBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x0E, 0xFF, 0xFF, 0xFF));
    public Brush TileOnBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
    public Brush TileUnavailableBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x09, 0xFF, 0xFF, 0xFF));
    public Brush TileBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
    public Brush TileOnBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF));
    public Brush TileUnavailableBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x4A, 0xFF, 0x9F, 0x0A));

    public Brush PillBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
    public Brush PillBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
    public Brush PillActiveBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0x0A, 0x84, 0xFF));
    public Brush PillActiveForeground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    public Brush PrimaryText { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0xF7, 0xF9, 0xFC));
    public Brush SecondaryText { get; private set; } = new SolidColorBrush(Color.FromArgb(0xD4, 0xEE, 0xF0, 0xF8));
    public Brush MutedText { get; private set; } = new SolidColorBrush(Color.FromArgb(0x94, 0xDC, 0xE0, 0xEE));
    public Brush UnavailableAccentText { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xB3, 0x40));

    public Brush BadgeOffBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));
    public Brush BadgeOffForeground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xE8, 0xF2, 0xF4, 0xF8));
    public Brush BadgeUnavailableBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    public Brush BadgeUnavailableForeground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x70, 0xDC, 0xE0, 0xEE));
    public Brush UnavailableBadgeAccentBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
    public Brush UnavailableBannerBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0x9F, 0x0A));

    public Brush SliderTrackBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x34, 0x00, 0x00, 0x00));
    public Brush SliderTrackBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF));
    public Brush SliderFillBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0x0A, 0x84, 0xFF));
    public Brush SliderThumbBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    public Brush SliderTextOnTrack { get; private set; } = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));
    public Brush SliderTextOnFill { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    public Brush InputBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
    public Brush OverlayBackdrop { get; private set; } = new SolidColorBrush(Color.FromArgb(0x8C, 0x00, 0x00, 0x00));
    public Brush OverlayCardBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0x1E, 0x22, 0x2B));
    public Brush OverlayCardBorderBrush { get; private set; } = new SolidColorBrush(Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF));
    public Brush OverlaySurfaceBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0x29, 0x2E, 0x39));
    public Brush OverlayPillBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(0xFF, 0x2E, 0x33, 0x40));

    public void Update(bool isDark, UiStyle style)
    {
        _isDark = isDark;
        _style = style;
        bool mac = style == UiStyle.MacOs;

        if (isDark)
        {
            if (mac)
            {
                PanelBackground = LinearGradient(
                    new WinPoint(0, 0),
                    new WinPoint(1, 1),
                    (0.0, 0x22, 0xFF, 0xFF, 0xFF),
                    (0.35, 0x04, 0xFF, 0xFF, 0xFF),
                    (0.70, 0x02, 0xFF, 0xFF, 0xFF),
                    (1.0, 0x12, 0xFF, 0xFF, 0xFF));

                PanelBorderBrush = Brush(0x58, 0xFF, 0xFF, 0xFF);

                PanelTopSheenBrush = LinearGradient(
                    new WinPoint(0, 0),
                    new WinPoint(0, 1),
                    (0.0, 0x2E, 0xFF, 0xFF, 0xFF),
                    (0.38, 0x10, 0xFF, 0xFF, 0xFF),
                    (1.0, 0x00, 0xFF, 0xFF, 0xFF));

                HeaderSeparatorBrush = Brush(0x1E, 0xFF, 0xFF, 0xFF);

                ModuleBackground = LinearGradient(
                    new WinPoint(0, 0),
                    new WinPoint(1, 1),
                    (0.0, 0x18, 0xFF, 0xFF, 0xFF),
                    (0.50, 0x0E, 0xFF, 0xFF, 0xFF),
                    (1.0, 0x14, 0xFF, 0xFF, 0xFF));

                ModuleBorderBrush = Brush(0x2E, 0xFF, 0xFF, 0xFF);

                TileOffBackground = Brush(0x10, 0xFF, 0xFF, 0xFF);

                TileOnBackground = LinearGradient(
                    new WinPoint(0, 0),
                    new WinPoint(1, 1),
                    (0.0, 0x2E, 0xFF, 0xFF, 0xFF),
                    (0.55, 0x20, 0xFF, 0xFF, 0xFF),
                    (1.0, 0x28, 0xFF, 0xFF, 0xFF));

                TileUnavailableBackground = Brush(0x09, 0xFF, 0xFF, 0xFF);
                TileBorderBrush = Brush(0x24, 0xFF, 0xFF, 0xFF);
                TileOnBorderBrush = Brush(0x4C, 0xFF, 0xFF, 0xFF);
                TileUnavailableBorderBrush = Brush(0x4A, 0xFF, 0x9F, 0x0A);

                PillBackground = Brush(0x18, 0xFF, 0xFF, 0xFF);
                PillBorderBrush = Brush(0x2A, 0xFF, 0xFF, 0xFF);

                PrimaryText = Brush(0xFF, 0xF7, 0xF9, 0xFC);
                SecondaryText = Brush(0xD4, 0xEE, 0xF0, 0xF8);
                MutedText = Brush(0x94, 0xDC, 0xE0, 0xEE);

                BadgeOffBackground = Brush(0x1E, 0xFF, 0xFF, 0xFF);
                BadgeOffForeground = Brush(0xE8, 0xF2, 0xF4, 0xF8);
                BadgeUnavailableBackground = Brush(0x14, 0xFF, 0xFF, 0xFF);
                BadgeUnavailableForeground = Brush(0x70, 0xDC, 0xE0, 0xEE);

                SliderTrackBackground = Brush(0x34, 0x00, 0x00, 0x00);
                SliderTrackBorderBrush = Brush(0x2C, 0xFF, 0xFF, 0xFF);
                InputBackground = Brush(0x1A, 0xFF, 0xFF, 0xFF);
                OverlayBackdrop = Brush(0x8C, 0x00, 0x00, 0x00);
                OverlayCardBackground = Brush(0xFF, 0x1E, 0x22, 0x2B);
                OverlayCardBorderBrush = Brush(0x36, 0xFF, 0xFF, 0xFF);
                OverlaySurfaceBackground = Brush(0xFF, 0x29, 0x2E, 0x39);
                OverlayPillBackground = Brush(0xFF, 0x2E, 0x33, 0x40);
            }
            else
            {
                PanelBackground = Brush(0xFF, 0x1C, 0x1E, 0x24);
                PanelBorderBrush = Brush(0x20, 0xFF, 0xFF, 0xFF);
                PanelTopSheenBrush = Brush(0x00, 0x00, 0x00, 0x00);
                HeaderSeparatorBrush = Brush(0x18, 0xFF, 0xFF, 0xFF);

                ModuleBackground = Brush(0xFF, 0x25, 0x28, 0x30);
                ModuleBorderBrush = Brush(0x16, 0xFF, 0xFF, 0xFF);

                TileOffBackground = Brush(0xFF, 0x2D, 0x31, 0x3A);
                TileOnBackground = Brush(0xFF, 0x36, 0x3B, 0x46);
                TileUnavailableBackground = Brush(0xFF, 0x26, 0x29, 0x31);
                TileBorderBrush = Brush(0x14, 0xFF, 0xFF, 0xFF);
                TileOnBorderBrush = Brush(0x2E, 0xFF, 0xFF, 0xFF);
                TileUnavailableBorderBrush = Brush(0x48, 0xFF, 0x9F, 0x0A);

                PillBackground = Brush(0xFF, 0x32, 0x36, 0x40);
                PillBorderBrush = Brush(0x00, 0x00, 0x00, 0x00);

                PrimaryText = Brush(0xFF, 0xF5, 0xF7, 0xFA);
                SecondaryText = Brush(0xC2, 0xEB, 0xEB, 0xF5);
                MutedText = Brush(0x76, 0xEB, 0xEB, 0xF5);

                BadgeOffBackground = Brush(0xFF, 0x3A, 0x3E, 0x48);
                BadgeOffForeground = Brush(0xDE, 0xF2, 0xF4, 0xF8);
                BadgeUnavailableBackground = Brush(0xFF, 0x33, 0x37, 0x40);
                BadgeUnavailableForeground = Brush(0x70, 0xDC, 0xE0, 0xEE);

                SliderTrackBackground = Brush(0xFF, 0x1B, 0x1D, 0x22);
                SliderTrackBorderBrush = Brush(0x18, 0xFF, 0xFF, 0xFF);
                InputBackground = Brush(0xFF, 0x2A, 0x2E, 0x36);
                OverlayBackdrop = Brush(0x8C, 0x00, 0x00, 0x00);
                OverlayCardBackground = Brush(0xFF, 0x24, 0x27, 0x30);
                OverlayCardBorderBrush = Brush(0x28, 0xFF, 0xFF, 0xFF);
                OverlaySurfaceBackground = Brush(0xFF, 0x2D, 0x31, 0x3A);
                OverlayPillBackground = Brush(0xFF, 0x32, 0x36, 0x40);
            }

            PillActiveBackground = Brush(0xFF, 0x0A, 0x84, 0xFF);
            PillActiveForeground = Brush(0xFF, 0xFF, 0xFF, 0xFF);
            SliderFillBackground = Brush(0xFF, 0x0A, 0x84, 0xFF);
            SliderThumbBackground = Brush(0xFF, 0xFF, 0xFF, 0xFF);
            SliderTextOnTrack = Brush(0xCC, 0xFF, 0xFF, 0xFF);
            SliderTextOnFill = Brush(0xFF, 0xFF, 0xFF, 0xFF);
            UnavailableAccentText = Brush(0xFF, 0xFF, 0xB3, 0x40);
            UnavailableBadgeAccentBackground = Brush(0xFF, 0xFF, 0x9F, 0x0A);
            UnavailableBannerBackground = Brush(0x22, 0xFF, 0x9F, 0x0A);
        }
        else
        {
            if (mac)
            {
                PanelBackground = LinearGradient(
                    new WinPoint(0, 0),
                    new WinPoint(1, 1),
                    (0.0, 0x36, 0xFF, 0xFF, 0xFF),
                    (0.38, 0x0A, 0xFF, 0xFF, 0xFF),
                    (0.72, 0x08, 0xFF, 0xFF, 0xFF),
                    (1.0, 0x22, 0xFF, 0xFF, 0xFF));

                PanelBorderBrush = Brush(0x9C, 0xFF, 0xFF, 0xFF);

                PanelTopSheenBrush = LinearGradient(
                    new WinPoint(0, 0),
                    new WinPoint(0, 1),
                    (0.0, 0x5A, 0xFF, 0xFF, 0xFF),
                    (0.38, 0x1E, 0xFF, 0xFF, 0xFF),
                    (1.0, 0x00, 0xFF, 0xFF, 0xFF));

                HeaderSeparatorBrush = Brush(0x14, 0x00, 0x00, 0x00);

                ModuleBackground = LinearGradient(
                    new WinPoint(0, 0),
                    new WinPoint(1, 1),
                    (0.0, 0x32, 0xFF, 0xFF, 0xFF),
                    (0.50, 0x1E, 0xFF, 0xFF, 0xFF),
                    (1.0, 0x2A, 0xFF, 0xFF, 0xFF));

                ModuleBorderBrush = Brush(0x18, 0x10, 0x18, 0x28);

                TileOffBackground = Brush(0x22, 0xFF, 0xFF, 0xFF);

                TileOnBackground = LinearGradient(
                    new WinPoint(0, 0),
                    new WinPoint(1, 1),
                    (0.0, 0x78, 0xFF, 0xFF, 0xFF),
                    (0.55, 0x5E, 0xFF, 0xFF, 0xFF),
                    (1.0, 0x6C, 0xFF, 0xFF, 0xFF));

                TileUnavailableBackground = Brush(0x16, 0xFF, 0xFF, 0xFF);
                TileBorderBrush = Brush(0x16, 0x10, 0x18, 0x28);
                TileOnBorderBrush = Brush(0x22, 0x10, 0x18, 0x28);
                TileUnavailableBorderBrush = Brush(0x52, 0xD9, 0x77, 0x06);

                PillBackground = Brush(0x34, 0xFF, 0xFF, 0xFF);
                PillBorderBrush = Brush(0x18, 0x10, 0x18, 0x28);

                PrimaryText = Brush(0xFF, 0x12, 0x13, 0x18);
                SecondaryText = Brush(0xCC, 0x22, 0x25, 0x2E);
                MutedText = Brush(0x94, 0x32, 0x36, 0x40);

                BadgeOffBackground = Brush(0x1A, 0x00, 0x00, 0x00);
                BadgeOffForeground = Brush(0xDF, 0x2A, 0x2D, 0x36);
                BadgeUnavailableBackground = Brush(0x12, 0x00, 0x00, 0x00);
                BadgeUnavailableForeground = Brush(0x72, 0x3A, 0x3C, 0x44);

                SliderTrackBackground = Brush(0x1E, 0x00, 0x00, 0x00);
                SliderTrackBorderBrush = Brush(0x22, 0x00, 0x00, 0x00);
                InputBackground = Brush(0x55, 0xFF, 0xFF, 0xFF);
                OverlayBackdrop = Brush(0x66, 0x00, 0x00, 0x00);
                OverlayCardBackground = Brush(0xFF, 0xF5, 0xF7, 0xFC);
                OverlayCardBorderBrush = Brush(0x28, 0x10, 0x18, 0x28);
                OverlaySurfaceBackground = Brush(0xFF, 0xEE, 0xF1, 0xF6);
                OverlayPillBackground = Brush(0xFF, 0xEB, 0xEF, 0xF5);
            }
            else
            {
                PanelBackground = Brush(0xFF, 0xF4, 0xF5, 0xF7);
                PanelBorderBrush = Brush(0x18, 0x00, 0x00, 0x00);
                PanelTopSheenBrush = Brush(0x00, 0x00, 0x00, 0x00);
                HeaderSeparatorBrush = Brush(0x14, 0x00, 0x00, 0x00);

                ModuleBackground = Brush(0xFF, 0xFF, 0xFF, 0xFF);
                ModuleBorderBrush = Brush(0x12, 0x00, 0x00, 0x00);

                TileOffBackground = Brush(0xFF, 0xEE, 0xF0, 0xF4);
                TileOnBackground = Brush(0xFF, 0xFF, 0xFF, 0xFF);
                TileUnavailableBackground = Brush(0xFF, 0xE7, 0xE9, 0xEE);
                TileBorderBrush = Brush(0x12, 0x00, 0x00, 0x00);
                TileOnBorderBrush = Brush(0x28, 0x0A, 0x84, 0xFF);
                TileUnavailableBorderBrush = Brush(0x4A, 0xD9, 0x77, 0x06);

                PillBackground = Brush(0xFF, 0xE6, 0xE8, 0xEE);
                PillBorderBrush = Brush(0x00, 0x00, 0x00, 0x00);

                PrimaryText = Brush(0xFF, 0x16, 0x17, 0x1C);
                SecondaryText = Brush(0xB8, 0x2C, 0x2E, 0x36);
                MutedText = Brush(0x7A, 0x3C, 0x3C, 0x43);

                BadgeOffBackground = Brush(0xFF, 0xE2, 0xE5, 0xEC);
                BadgeOffForeground = Brush(0xD8, 0x3A, 0x3C, 0x44);
                BadgeUnavailableBackground = Brush(0xFF, 0xDC, 0xDF, 0xE6);
                BadgeUnavailableForeground = Brush(0x72, 0x3A, 0x3C, 0x44);

                SliderTrackBackground = Brush(0xFF, 0xDF, 0xE2, 0xE9);
                SliderTrackBorderBrush = Brush(0x18, 0x00, 0x00, 0x00);
                InputBackground = Brush(0xFF, 0xED, 0xEF, 0xF4);
                OverlayBackdrop = Brush(0x66, 0x00, 0x00, 0x00);
                OverlayCardBackground = Brush(0xFF, 0xFA, 0xFA, 0xFC);
                OverlayCardBorderBrush = Brush(0x20, 0x00, 0x00, 0x00);
                OverlaySurfaceBackground = Brush(0xFF, 0xEE, 0xF0, 0xF4);
                OverlayPillBackground = Brush(0xFF, 0xE6, 0xE8, 0xEE);
            }

            PillActiveBackground = Brush(0xFF, 0x0A, 0x84, 0xFF);
            PillActiveForeground = Brush(0xFF, 0xFF, 0xFF, 0xFF);
            SliderFillBackground = Brush(0xFF, 0x0A, 0x84, 0xFF);
            SliderThumbBackground = Brush(0xFF, 0xFF, 0xFF, 0xFF);
            SliderTextOnTrack = Brush(0xCC, 0x1E, 0x20, 0x26);
            SliderTextOnFill = Brush(0xFF, 0xFF, 0xFF, 0xFF);
            UnavailableAccentText = Brush(0xFF, 0xC2, 0x62, 0x00);
            UnavailableBadgeAccentBackground = Brush(0xFF, 0xE0, 0x7A, 0x00);
            UnavailableBannerBackground = Brush(0x1A, 0xD9, 0x77, 0x06);
        }

        OnPropertyChanged(string.Empty);
    }

    private static SolidColorBrush Brush(byte a, byte r, byte g, byte b) =>
        new(Color.FromArgb(a, r, g, b));

    private static LinearGradientBrush LinearGradient(
        WinPoint start,
        WinPoint end,
        params (double Offset, byte A, byte R, byte G, byte B)[] stops)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = start,
            EndPoint = end
        };

        foreach (var (offset, a, r, g, b) in stops)
        {
            brush.GradientStops.Add(new GradientStop
            {
                Offset = offset,
                Color = Color.FromArgb(a, r, g, b)
            });
        }

        return brush;
    }
}
