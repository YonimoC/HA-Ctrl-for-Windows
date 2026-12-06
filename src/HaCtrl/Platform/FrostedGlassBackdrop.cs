using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Xaml;
using WinUIEx;
using WinUIEx.Messaging;
using Muc = Microsoft.UI.Composition;
using Wuc = Windows.UI.Composition;
using Wui = Windows.UI;

namespace HaCtrl.Platform;

/// <summary>
/// Real-time GPU frosted glass backdrop using Windows.UI.Composition HostBackdropBrush,
/// Win2D Gaussian blur + saturation + tint, and an anti-aliased rounded-rectangle mask
/// matching arbitrary corner radii (20px) without Windows 11's 8px DWM corner restriction.
/// </summary>
public sealed class FrostedGlassBackdrop : CompositionBrushBackdrop
{
    private WindowMessageMonitor? _monitor;
    private Muc.ICompositionSupportsSystemBackdrop? _target;
    private Wuc.Compositor? _compositor;
    private Wuc.CompositionBrush? _frostedMaskBrush;
    private Wuc.CompositionColorBrush? _transparentBrush;
    private Wuc.CompositionEffectBrush? _effectBrush;
    private Wuc.ShapeVisual? _maskShapeVisual;
    private Wuc.CompositionRoundedRectangleGeometry? _maskGeometry;
    private Wuc.CompositionVisualSurface? _maskSurface;
    private Wuc.CompositionSurfaceBrush? _maskSurfaceBrush;
    private IntPtr _blackBrush;

    private bool _frostedEnabled = true;
    private bool _isDark = true;
    private double _windowWidth = 424;
    private double _windowHeight = 460;
    private double _shadowMargin = 22;
    private double _cornerRadius = 20;
    private double _scale = 1.0;

    public bool IsFrostedEnabled => _frostedEnabled;

    protected override Wuc.CompositionBrush CreateBrush(Wuc.Compositor compositor)
    {
        _compositor = compositor;
        EnsureBrushes(compositor);
        return _frostedEnabled ? _frostedMaskBrush! : _transparentBrush!;
    }

    private void EnsureBrushes(Wuc.Compositor compositor)
    {
        if (_transparentBrush is null)
        {
            _transparentBrush = compositor.CreateColorBrush(Wui.Color.FromArgb(0, 0, 0, 0));
        }

        if (_frostedMaskBrush is not null)
        {
            return;
        }

        var (tintColor, saturationAmount) = ThemeParams(_isDark);

        var blurEffect = new GaussianBlurEffect
        {
            Name = "Blur",
            BlurAmount = 26.0f,
            BorderMode = EffectBorderMode.Hard,
            Optimization = EffectOptimization.Balanced,
            Source = new Wuc.CompositionEffectSourceParameter("Backdrop")
        };

        var saturationEffect = new SaturationEffect
        {
            Name = "Saturation",
            Saturation = saturationAmount,
            Source = blurEffect
        };

        var tintEffect = new ColorSourceEffect
        {
            Name = "Tint",
            Color = tintColor
        };

        var compositeEffect = new CompositeEffect
        {
            Mode = CanvasComposite.SourceOver,
            Sources = { saturationEffect, tintEffect }
        };

        var factory = compositor.CreateEffectFactory(
            compositeEffect,
            new[] { "Tint.Color", "Saturation.Saturation" });

        _effectBrush = factory.CreateBrush();
        _effectBrush.SetSourceParameter("Backdrop", compositor.CreateHostBackdropBrush());

        _maskGeometry = compositor.CreateRoundedRectangleGeometry();
        var spriteShape = compositor.CreateSpriteShape(_maskGeometry);
        spriteShape.FillBrush = compositor.CreateColorBrush(Wui.Color.FromArgb(255, 255, 255, 255));

        _maskShapeVisual = compositor.CreateShapeVisual();
        _maskShapeVisual.BorderMode = Wuc.CompositionBorderMode.Soft;
        _maskShapeVisual.Shapes.Add(spriteShape);

        _maskSurface = compositor.CreateVisualSurface();
        _maskSurface.SourceVisual = _maskShapeVisual;

        _maskSurfaceBrush = compositor.CreateSurfaceBrush(_maskSurface);
        _maskSurfaceBrush.Stretch = Wuc.CompositionStretch.Fill;
        _maskSurfaceBrush.BitmapInterpolationMode = Wuc.CompositionBitmapInterpolationMode.Linear;

        ApplyGeometryToVisuals();

        var maskBrush = compositor.CreateMaskBrush();
        maskBrush.Source = _effectBrush;
        maskBrush.Mask = _maskSurfaceBrush;
        _frostedMaskBrush = maskBrush;
    }

    public void UpdateGeometry(
        double windowWidthDip,
        double windowHeightDip,
        double shadowMarginDip,
        double cornerRadiusDip,
        double rasterizationScale)
    {
        _windowWidth = Math.Max(1, windowWidthDip);
        _windowHeight = Math.Max(1, windowHeightDip);
        _shadowMargin = Math.Max(0, shadowMarginDip);
        _cornerRadius = Math.Max(0, cornerRadiusDip);
        _scale = Math.Max(1.0, rasterizationScale);

        ApplyGeometryToVisuals();
    }

    public void UpdateTheme(bool isDark)
    {
        _isDark = isDark;
        if (_effectBrush is null) return;

        var (tintColor, saturation) = ThemeParams(isDark);
        _effectBrush.Properties.InsertColor("Tint.Color", tintColor);
        _effectBrush.Properties.InsertScalar("Saturation.Saturation", saturation);
    }

    public void SetEnabled(bool frosted)
    {
        _frostedEnabled = frosted;
        if (_target is null || _compositor is null) return;

        EnsureBrushes(_compositor);
        _target.SystemBackdrop = frosted ? _frostedMaskBrush : _transparentBrush;
    }

    private void ApplyGeometryToVisuals()
    {
        if (_maskShapeVisual is null || _maskGeometry is null || _maskSurface is null)
            return;

        float maskScale = (float)(_scale * 2.0);
        float winW = (float)(_windowWidth * maskScale);
        float winH = (float)(_windowHeight * maskScale);
        float margin = (float)(_shadowMargin * maskScale);
        float cardW = Math.Max(1f, winW - margin * 2f);
        float cardH = Math.Max(1f, winH - margin * 2f);
        float radius = (float)(_cornerRadius * maskScale);

        _maskShapeVisual.Size = new Vector2(winW, winH);
        _maskSurface.SourceSize = new Vector2(winW, winH);
        _maskGeometry.Offset = new Vector2(margin, margin);
        _maskGeometry.Size = new Vector2(cardW, cardH);
        _maskGeometry.CornerRadius = new Vector2(radius, radius);
    }

    private static (Wui.Color Tint, float Saturation) ThemeParams(bool isDark)
    {
        return isDark
            ? (Wui.Color.FromArgb(0xB0, 0x16, 0x18, 0x20), 1.42f)
            : (Wui.Color.FromArgb(0xBA, 0xF3, 0xF4, 0xF8), 1.55f);
    }

    protected override void OnTargetConnected(Muc.ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        _target = connectedTarget;
        nint hWnd = (nint)xamlRoot.ContentIslandEnvironment.AppWindowId.Value;

        _monitor = new WindowMessageMonitor(hWnd);
        _monitor.WindowMessageReceived += OnWindowMessageReceived;

        ApplyDwmTransparency(hWnd);
        base.OnTargetConnected(connectedTarget, xamlRoot);

        IntPtr hdc = NativeMethods.GetDC(hWnd);
        if (hdc != IntPtr.Zero)
        {
            ClearBackground(hWnd, hdc);
            NativeMethods.ReleaseDC(hWnd, hdc);
        }
    }

    protected override void OnTargetDisconnected(Muc.ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        _monitor?.Dispose();
        _monitor = null;

        if (_target is not null)
        {
            _target.SystemBackdrop = null;
            _target = null;
        }

        _frostedMaskBrush?.Dispose();
        _frostedMaskBrush = null;
        _transparentBrush?.Dispose();
        _transparentBrush = null;
        _effectBrush?.Dispose();
        _effectBrush = null;
        _maskSurfaceBrush?.Dispose();
        _maskSurfaceBrush = null;
        _maskSurface?.Dispose();
        _maskSurface = null;
        _maskShapeVisual?.Dispose();
        _maskShapeVisual = null;
        _maskGeometry?.Dispose();
        _maskGeometry = null;

        if (_blackBrush != IntPtr.Zero)
        {
            NativeMethods.DeleteObject(_blackBrush);
            _blackBrush = IntPtr.Zero;
        }

        base.OnTargetDisconnected(disconnectedTarget);
    }

    public static void ApplyDwmTransparency(nint hWnd)
    {
        int ncrPolicy = NativeMethods.DWMNCRP_DISABLED;
        _ = NativeMethods.DwmSetWindowAttribute(
            hWnd,
            NativeMethods.DWMWA_NCRENDERING_POLICY,
            ref ncrPolicy,
            sizeof(int));

        int cornerPref = NativeMethods.DWMWCP_DONOTROUND;
        _ = NativeMethods.DwmSetWindowAttribute(
            hWnd,
            NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
            ref cornerPref,
            sizeof(int));

        uint borderNone = NativeMethods.DWMWA_COLOR_NONE;
        _ = NativeMethods.DwmSetWindowAttribute(
            hWnd,
            NativeMethods.DWMWA_BORDER_COLOR,
            ref borderNone,
            sizeof(uint));

        uint frameThickness = 0;
        _ = NativeMethods.DwmSetWindowAttribute(
            hWnd,
            NativeMethods.DWMWA_VISIBLE_FRAME_BORDER_THICKNESS,
            ref frameThickness,
            sizeof(uint));

        var margins = new NativeMethods.MARGINS();
        _ = NativeMethods.DwmExtendFrameIntoClientArea(hWnd, ref margins);

        IntPtr rgn = NativeMethods.CreateRectRgn(-2, -2, -1, -1);
        try
        {
            var bb = new NativeMethods.DWM_BLURBEHIND
            {
                dwFlags = 3, // DWM_BB_ENABLE | DWM_BB_BLURREGION
                fEnable = true,
                hRgnBlur = rgn
            };
            _ = NativeMethods.DwmEnableBlurBehindWindow(hWnd, ref bb);
        }
        finally
        {
            if (rgn != IntPtr.Zero)
                NativeMethods.DeleteObject(rgn);
        }
    }

    private bool ClearBackground(nint hWnd, IntPtr hdc)
    {
        if (!NativeMethods.GetClientRect(hWnd, out var rect))
            return false;

        if (_blackBrush == IntPtr.Zero)
            _blackBrush = NativeMethods.CreateSolidBrush(0);

        NativeMethods.FillRect(hdc, ref rect, _blackBrush);
        return true;
    }

    private void OnWindowMessageReceived(object? sender, WindowMessageEventArgs e)
    {
        if (e.Message.MessageId == NativeMethods.WM_ERASEBKGND)
        {
            if (ClearBackground(e.Message.Hwnd, (IntPtr)e.Message.WParam))
            {
                e.Result = 1;
                e.Handled = true;
            }
        }
        else if (e.Message.MessageId == NativeMethods.WM_DWMCOMPOSITIONCHANGED)
        {
            ApplyDwmTransparency(e.Message.Hwnd);
            e.Result = 0;
            e.Handled = true;
        }
    }
}
