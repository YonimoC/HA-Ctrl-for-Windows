using System.ComponentModel;
using HaCtrl.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

/// <summary>
/// Renders an anti-aliased circular icon badge as a single linear-light composited bitmap,
/// eliminating both sRGB edge darkening and full-radius Border clipping on 100% DPI screens.
/// </summary>
public sealed partial class CircleIconBadge : UserControl
{
    public static readonly DependencyProperty IconNameProperty = DependencyProperty.Register(
        nameof(IconName),
        typeof(string),
        typeof(CircleIconBadge),
        new PropertyMetadata("plug", OnVisualPropChanged));

    public static readonly DependencyProperty BadgeSizeProperty = DependencyProperty.Register(
        nameof(BadgeSize),
        typeof(double),
        typeof(CircleIconBadge),
        new PropertyMetadata(34.0, OnVisualPropChanged));

    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
        nameof(IconSize),
        typeof(double),
        typeof(CircleIconBadge),
        new PropertyMetadata(18.0, OnVisualPropChanged));

    public static readonly DependencyProperty BadgeBackgroundProperty = DependencyProperty.Register(
        nameof(BadgeBackground),
        typeof(Brush),
        typeof(CircleIconBadge),
        new PropertyMetadata(null, OnVisualPropChanged));

    public static readonly DependencyProperty IconForegroundProperty = DependencyProperty.Register(
        nameof(IconForeground),
        typeof(Brush),
        typeof(CircleIconBadge),
        new PropertyMetadata(null, OnVisualPropChanged));

    private XamlRoot? _subscribedXamlRoot;
    private bool _paletteSubscribed;
    private bool _hasRendered;
    private string? _lastIconName;
    private int _lastBadgePx;
    private int _lastIconPx;
    private uint _lastBgArgb;
    private uint _lastFgArgb;
    private bool _lastIsLight;

    public CircleIconBadge()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += OnActualThemeChanged;
        RenderBadge();
    }

    public string IconName
    {
        get => (string)GetValue(IconNameProperty);
        set => SetValue(IconNameProperty, value);
    }

    public double BadgeSize
    {
        get => (double)GetValue(BadgeSizeProperty);
        set => SetValue(BadgeSizeProperty, value);
    }

    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public Brush? BadgeBackground
    {
        get => (Brush?)GetValue(BadgeBackgroundProperty);
        set => SetValue(BadgeBackgroundProperty, value);
    }

    public Brush? IconForeground
    {
        get => (Brush?)GetValue(IconForegroundProperty);
        set => SetValue(IconForegroundProperty, value);
    }

    private static void OnVisualPropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CircleIconBadge badge)
            badge.RenderBadge();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachXamlRoot();
        if (!_paletteSubscribed)
        {
            ThemePalette.Current.PropertyChanged += OnPalettePropertyChanged;
            _paletteSubscribed = true;
        }
        RenderBadge();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachXamlRoot();
        if (_paletteSubscribed)
        {
            ThemePalette.Current.PropertyChanged -= OnPalettePropertyChanged;
            _paletteSubscribed = false;
        }
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args) => RenderBadge();

    private void OnPalettePropertyChanged(object? sender, PropertyChangedEventArgs e) => RenderBadge();

    private void AttachXamlRoot()
    {
        if (_subscribedXamlRoot == XamlRoot) return;
        DetachXamlRoot();
        _subscribedXamlRoot = XamlRoot;
        if (_subscribedXamlRoot is not null)
        {
            _subscribedXamlRoot.Changed += OnXamlRootChanged;
        }
    }

    private void DetachXamlRoot()
    {
        if (_subscribedXamlRoot is not null)
        {
            _subscribedXamlRoot.Changed -= OnXamlRootChanged;
            _subscribedXamlRoot = null;
        }
    }

    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => RenderBadge();

    private void RenderBadge()
    {
        double badgeDip = BadgeSize > 0 ? BadgeSize : 34.0;
        double iconDip = IconSize > 0 ? IconSize : 18.0;
        double scale = XamlRoot?.RasterizationScale is > 0 and var s ? s : 1.0;

        int badgePx = Math.Max(12, (int)Math.Round(badgeDip * scale));
        int iconPx = Math.Max(8, (int)Math.Round(iconDip * scale));
        bool isLightSurface = !ThemePalette.Current.IsDark;

        Color fallbackBg = isLightSurface
            ? Color.FromArgb(0x18, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
        Color fallbackFg = isLightSurface
            ? Color.FromArgb(0xD8, 0x3A, 0x3C, 0x44)
            : Color.FromArgb(0xDE, 0xF2, 0xF4, 0xF8);

        Color bg = ResolveColor(BadgeBackground, fallbackBg);
        Color fg = ResolveColor(IconForeground, fallbackFg);
        uint bgArgb = ((uint)bg.A << 24) | ((uint)bg.R << 16) | ((uint)bg.G << 8) | bg.B;
        uint fgArgb = ((uint)fg.A << 24) | ((uint)fg.R << 16) | ((uint)fg.G << 8) | fg.B;

        if (_hasRendered &&
            _lastBadgePx == badgePx &&
            _lastIconPx == iconPx &&
            _lastBgArgb == bgArgb &&
            _lastFgArgb == fgArgb &&
            _lastIsLight == isLightSurface &&
            string.Equals(_lastIconName, IconName, StringComparison.Ordinal))
        {
            return;
        }

        _hasRendered = true;
        _lastIconName = IconName;
        _lastBadgePx = badgePx;
        _lastIconPx = iconPx;
        _lastBgArgb = bgArgb;
        _lastFgArgb = fgArgb;
        _lastIsLight = isLightSurface;

        BadgeImage.Width = badgePx / scale;
        BadgeImage.Height = badgePx / scale;
        BadgeImage.Source = SdfIconRenderer.GetBadgeBitmap(IconName, badgePx, iconPx, bg, fg, isLightSurface);
    }

    private static Color ResolveColor(Brush? brush, Color fallback) =>
        brush is SolidColorBrush solid ? solid.Color : fallback;
}
