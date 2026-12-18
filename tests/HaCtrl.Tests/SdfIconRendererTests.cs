using HaCtrl.UI.Controls;
using Windows.UI;
using Xunit;

namespace HaCtrl.Tests;

public sealed class SdfIconRendererTests
{
    public static TheoryData<string> AllIconNames() =>
    [
        "home",
        "gear",
        "bulb",
        "plug",
        "thermometer",
        "fan",
        "blinds",
        "sparkles",
        "script",
        "activity",
        "plus",
        "minus",
        "close",
        "refresh",
        "search",
        "chevronLeft",
        "chevronRight",
        "chevronDown",
        "check",
        "sun",
        "temp",
        "stop",
        "drag",
        "alert"
    ];

    [Theory]
    [MemberData(nameof(AllIconNames))]
    public void SampleDistance_ShouldBeBoundedFiniteAndNonEmpty(string iconName)
    {
        bool hasInside = false;
        double minDist = double.MaxValue;

        for (int gy = 0; gy <= 20; gy++)
        {
            double y = gy / 20.0;
            for (int gx = 0; gx <= 20; gx++)
            {
                double x = gx / 20.0;
                double d = SdfIconRenderer.SampleDistance(iconName, x, y);
                Assert.False(double.IsNaN(d), $"Icon '{iconName}' produced NaN at ({x}, {y}).");
                Assert.False(double.IsInfinity(d), $"Icon '{iconName}' produced Infinity at ({x}, {y}).");
                if (d < 0.0) hasInside = true;
                if (d < minDist) minDist = d;
            }
        }

        Assert.True(hasInside, $"Icon '{iconName}' had no interior points (minDist={minDist}).");
        Assert.True(SdfIconRenderer.SampleDistance(iconName, 0.01, 0.01) > 0.0, $"Icon '{iconName}' leaked into top-left corner.");
        Assert.True(SdfIconRenderer.SampleDistance(iconName, 0.99, 0.01) > 0.0, $"Icon '{iconName}' leaked into top-right corner.");
        Assert.True(SdfIconRenderer.SampleDistance(iconName, 0.01, 0.99) > 0.0, $"Icon '{iconName}' leaked into bottom-left corner.");
        Assert.True(SdfIconRenderer.SampleDistance(iconName, 0.99, 0.99) > 0.0, $"Icon '{iconName}' leaked into bottom-right corner.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RenderBadgePixels_OpaqueOnBadge_ShouldProduceValidPremultipliedBgraAndGammaCompensatedEdges(bool isLightSurface)
    {
        const int size = 32;
        var blue = Color.FromArgb(0xFF, 0x0A, 0x84, 0xFF);
        var white = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);

        byte[] bgra = SdfIconRenderer.RenderBadgePixels("plug", size, 18, blue, white, isLightSurface);
        Assert.Equal(size * size * 4, bgra.Length);

        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte b = bgra[i];
            byte g = bgra[i + 1];
            byte r = bgra[i + 2];
            byte a = bgra[i + 3];
            Assert.True(b <= a && g <= a && r <= a, $"Non-premultiplied pixel at byte {i}: BGRA=({b},{g},{r},{a}).");
        }

        // Top-left corner (0,0) must be completely transparent.
        Assert.Equal(0, bgra[3]);

        // Topmost perimeter pixel (px=15, py=0) sits near ~50% geometric coverage; gamma compensation adjusts its alpha
        // symmetrically away from ~125 so sRGB compositing stays perceptually uniform in both Light and Dark modes.
        int rimIdx = (0 * size + 15) * 4;
        byte rimAlpha = bgra[rimIdx + 3];
        Assert.True(rimAlpha > 0);
        if (isLightSurface)
            Assert.InRange(rimAlpha, (byte)45, (byte)95);
        else
            Assert.InRange(rimAlpha, (byte)145, (byte)200);
    }

    [Fact]
    public void RenderBadgePixels_TranslucentOffBadge_ShouldProduceValidPremultipliedBgra()
    {
        const int size = 34;
        var offBg = Color.FromArgb(0x18, 0x00, 0x00, 0x00);
        var offFg = Color.FromArgb(0xD8, 0x3A, 0x3C, 0x44);

        byte[] bgra = SdfIconRenderer.RenderBadgePixels("bulb", size, 18, offBg, offFg, isLightSurface: true);
        Assert.Equal(size * size * 4, bgra.Length);
        Assert.Equal(0, bgra[3]);

        bool hasInterior = false;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte b = bgra[i];
            byte g = bgra[i + 1];
            byte r = bgra[i + 2];
            byte a = bgra[i + 3];
            Assert.True(b <= a && g <= a && r <= a, $"Non-premultiplied pixel at byte {i}: BGRA=({b},{g},{r},{a}).");
            if (a > 120) hasInterior = true;
        }
        Assert.True(hasInterior);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RenderBadgePixels_MiniAlertBadge_ShouldProduceValidPremultipliedBgra(bool isLightSurface)
    {
        const int size = 14;
        var amber = Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A);
        var white = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);

        byte[] bgra = SdfIconRenderer.RenderBadgePixels("alert", size, 10, amber, white, isLightSurface);
        Assert.Equal(size * size * 4, bgra.Length);
        Assert.Equal(0, bgra[3]);

        bool hasInterior = false;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte b = bgra[i];
            byte g = bgra[i + 1];
            byte r = bgra[i + 2];
            byte a = bgra[i + 3];
            Assert.True(b <= a && g <= a && r <= a, $"Non-premultiplied pixel at byte {i}: BGRA=({b},{g},{r},{a}).");
            if (a > 200) hasInterior = true;
        }
        Assert.True(hasInterior);
    }
}
