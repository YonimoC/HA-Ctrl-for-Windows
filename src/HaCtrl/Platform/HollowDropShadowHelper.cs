using System.Numerics;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace HaCtrl.Platform;

/// <summary>
/// Renders a GPU drop shadow around the rounded panel card, clipped by a hollow ring geometry
/// so the shadow never bleeds into or darkens the translucent frosted glass interior.
/// </summary>
public sealed class HollowDropShadowHelper : IDisposable
{
    private readonly UIElement _hostElement;
    private readonly Compositor _compositor;
    private readonly ContainerVisual _rootVisual;
    private readonly SpriteVisual _shadowVisual;
    private readonly DropShadow _dropShadow;
    private readonly ShapeVisual _maskShapeVisual;
    private readonly CompositionRoundedRectangleGeometry _maskGeometry;
    private readonly CompositionVisualSurface _maskSurface;
    private CompositionPathGeometry? _clipPathGeometry;
    private bool _hasGeometry;

    private double _outerW = 424;
    private double _outerH = 460;
    private double _margin = 22;
    private double _radius = 20;

    public HollowDropShadowHelper(UIElement hostElement)
    {
        _hostElement = hostElement;
        var hostVisual = ElementCompositionPreview.GetElementVisual(hostElement);
        _compositor = hostVisual.Compositor;

        _rootVisual = _compositor.CreateContainerVisual();
        _shadowVisual = _compositor.CreateSpriteVisual();

        _maskGeometry = _compositor.CreateRoundedRectangleGeometry();
        var shape = _compositor.CreateSpriteShape(_maskGeometry);
        shape.FillBrush = _compositor.CreateColorBrush(Colors.White);

        _maskShapeVisual = _compositor.CreateShapeVisual();
        _maskShapeVisual.Shapes.Add(shape);

        _maskSurface = _compositor.CreateVisualSurface();
        _maskSurface.SourceVisual = _maskShapeVisual;

        var maskBrush = _compositor.CreateSurfaceBrush(_maskSurface);
        maskBrush.Stretch = CompositionStretch.Fill;

        _dropShadow = _compositor.CreateDropShadow();
        _dropShadow.Color = Colors.Black;
        _dropShadow.BlurRadius = 18f;
        _dropShadow.Offset = new Vector3(0f, 4f, 0f);
        _dropShadow.Opacity = 0.34f;
        _dropShadow.Mask = maskBrush;

        _shadowVisual.Shadow = _dropShadow;
        _rootVisual.Children.InsertAtBottom(_shadowVisual);

        ElementCompositionPreview.SetElementChildVisual(_hostElement, _rootVisual);
    }

    public void UpdateTheme(bool isDark)
    {
        _dropShadow.Opacity = isDark ? 0.34f : 0.18f;
    }

    public void UpdateGeometry(double outerWidthDip, double outerHeightDip, double marginDip, double cornerRadiusDip)
    {
        double nextW = Math.Max(1, outerWidthDip);
        double nextH = Math.Max(1, outerHeightDip);
        double nextM = Math.Max(0, marginDip);
        double nextR = Math.Max(0, cornerRadiusDip);

        if (_hasGeometry &&
            Math.Abs(_outerW - nextW) < 0.01 &&
            Math.Abs(_outerH - nextH) < 0.01 &&
            Math.Abs(_margin - nextM) < 0.01 &&
            Math.Abs(_radius - nextR) < 0.01)
        {
            return;
        }

        _outerW = nextW;
        _outerH = nextH;
        _margin = nextM;
        _radius = nextR;
        _hasGeometry = true;

        float w = (float)_outerW;
        float h = (float)_outerH;
        float m = (float)_margin;
        float cardW = Math.Max(1f, w - m * 2f);
        float cardH = Math.Max(1f, h - m * 2f);
        float r = (float)_radius;

        _rootVisual.Size = new Vector2(w, h);
        _shadowVisual.Offset = new Vector3(m, m, 0f);
        _shadowVisual.Size = new Vector2(cardW, cardH);

        _maskShapeVisual.Size = new Vector2(cardW, cardH);
        _maskSurface.SourceSize = new Vector2(cardW, cardH);
        _maskGeometry.Size = new Vector2(cardW, cardH);
        _maskGeometry.CornerRadius = new Vector2(r, r);

        // Clip coordinates are relative to _shadowVisual (which sits at offset (m, m)).
        using var outerGeo = CanvasGeometry.CreateRectangle(null, -m, -m, w, h);
        using var innerGeo = CanvasGeometry.CreateRoundedRectangle(null, 0, 0, cardW, cardH, r, r);
        using var ringGeo = outerGeo.CombineWith(innerGeo, Matrix3x2.Identity, CanvasGeometryCombine.Exclude);
        var path = new CompositionPath(ringGeo);
        var pathGeo = _compositor.CreatePathGeometry(path);
        var clip = _compositor.CreateGeometricClip(pathGeo);

        var oldClip = _shadowVisual.Clip;
        var oldPathGeo = _clipPathGeometry;
        _clipPathGeometry = pathGeo;
        _shadowVisual.Clip = clip;
        oldClip?.Dispose();
        oldPathGeo?.Dispose();
    }

    public void Dispose()
    {
        ElementCompositionPreview.SetElementChildVisual(_hostElement, null);
        _shadowVisual.Clip?.Dispose();
        _clipPathGeometry?.Dispose();
        _clipPathGeometry = null;
        _dropShadow.Dispose();
        _maskSurface.Dispose();
        _maskShapeVisual.Dispose();
        _maskGeometry.Dispose();
        _shadowVisual.Dispose();
        _rootVisual.Dispose();
    }
}
