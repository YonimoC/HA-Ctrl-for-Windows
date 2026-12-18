using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class VectorIcon : UserControl
{
    public static readonly DependencyProperty IconNameProperty = DependencyProperty.Register(
        nameof(IconName),
        typeof(string),
        typeof(VectorIcon),
        new PropertyMetadata("plug", OnIconPropertyChanged));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size),
        typeof(double),
        typeof(VectorIcon),
        new PropertyMetadata(16.0, OnIconPropertyChanged));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness),
        typeof(double),
        typeof(VectorIcon),
        new PropertyMetadata(1.75));

    private XamlRoot? _subscribedXamlRoot;
    private long _fgCallbackToken;
    private bool _hasRendered;
    private string? _lastIconName;
    private int _lastPixelSize;
    private uint _lastColorArgb;

    public VectorIcon()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += OnActualThemeChanged;
        RenderIcon();
    }

    public string IconName
    {
        get => (string)GetValue(IconNameProperty);
        set => SetValue(IconNameProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public static string IconNameForDomain(string domain, string? deviceClass = null)
    {
        return domain switch
        {
            "light" => "bulb",
            "climate" => "thermometer",
            "fan" => "fan",
            "cover" => "blinds",
            "scene" => "sparkles",
            "script" or "automation" => "script",
            "sensor" or "binary_sensor" => deviceClass is "temperature" or "humidity" ? "thermometer" : "activity",
            _ => "plug"
        };
    }

    private static void OnIconPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is VectorIcon icon)
            icon.RenderIcon();
    }

    private void OnForegroundChanged(DependencyObject sender, DependencyProperty dp)
    {
        RenderIcon();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_fgCallbackToken == 0)
            _fgCallbackToken = RegisterPropertyChangedCallback(ForegroundProperty, OnForegroundChanged);
        AttachXamlRoot();
        RenderIcon();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_fgCallbackToken != 0)
        {
            UnregisterPropertyChangedCallback(ForegroundProperty, _fgCallbackToken);
            _fgCallbackToken = 0;
        }
        DetachXamlRoot();
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        RenderIcon();
    }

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

    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        RenderIcon();
    }

    private void RenderIcon()
    {
        double dipSize = Size > 0 ? Size : 16.0;
        double scale = XamlRoot?.RasterizationScale is > 0 and var s ? s : 1.0;
        int pixelSize = Math.Max(8, (int)Math.Round(dipSize * scale));
        Color fg = ResolveForegroundColor();
        uint argb = ((uint)fg.A << 24) | ((uint)fg.R << 16) | ((uint)fg.G << 8) | fg.B;

        if (_hasRendered &&
            _lastPixelSize == pixelSize &&
            _lastColorArgb == argb &&
            string.Equals(_lastIconName, IconName, StringComparison.Ordinal))
        {
            return;
        }

        _hasRendered = true;
        _lastIconName = IconName;
        _lastPixelSize = pixelSize;
        _lastColorArgb = argb;

        IconImage.Width = pixelSize / scale;
        IconImage.Height = pixelSize / scale;
        IconImage.Source = SdfIconRenderer.GetBitmap(IconName, pixelSize, fg);
    }

    private Color ResolveForegroundColor()
    {
        if (Foreground is SolidColorBrush solid)
            return solid.Color;

        return ActualTheme == ElementTheme.Light
            ? Color.FromArgb(0xFF, 0x16, 0x17, 0x1C)
            : Color.FromArgb(0xFF, 0xF5, 0xF7, 0xFA);
    }
}
