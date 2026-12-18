using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;

namespace HaCtrl.UI.Controls;

/// <summary>
/// Analytical signed-distance-field (SDF) icon rasterizer producing ultra-smooth,
/// halo-free premultiplied BGRA bitmaps matched to exact physical DPI pixel dimensions.
/// </summary>
public static class SdfIconRenderer
{
    private readonly record struct CacheKey(string IconName, int PixelSize, uint ColorArgb);
    private readonly record struct BadgeCacheKey(
        string IconName,
        int BadgePx,
        int IconPx,
        uint BadgeArgb,
        uint IconArgb,
        bool IsLightSurface);

    private static readonly Dictionary<CacheKey, WriteableBitmap> BitmapCache = [];
    private static readonly Dictionary<BadgeCacheKey, WriteableBitmap> BadgeCache = [];

    public static WriteableBitmap GetBadgeBitmap(
        string? iconName,
        int badgePixelSize,
        int iconPixelSize,
        Color badgeColor,
        Color iconColor,
        bool isLightSurface)
    {
        string normalized = string.IsNullOrEmpty(iconName) ? "plug" : iconName;
        int clampedBadge = Math.Clamp(badgePixelSize, 12, 128);
        int clampedIcon = Math.Clamp(iconPixelSize, 8, clampedBadge);
        uint badgeArgb = ((uint)badgeColor.A << 24) | ((uint)badgeColor.R << 16) | ((uint)badgeColor.G << 8) | badgeColor.B;
        uint iconArgb = ((uint)iconColor.A << 24) | ((uint)iconColor.R << 16) | ((uint)iconColor.G << 8) | iconColor.B;
        var key = new BadgeCacheKey(normalized, clampedBadge, clampedIcon, badgeArgb, iconArgb, isLightSurface);

        if (BadgeCache.TryGetValue(key, out var cached))
            return cached;

        if (BadgeCache.Count > 256)
            BadgeCache.Clear();

        byte[] bgra = RenderBadgePixels(normalized, clampedBadge, clampedIcon, badgeColor, iconColor, isLightSurface);
        var bitmap = new WriteableBitmap(clampedBadge, clampedBadge);
        using var stream = bitmap.PixelBuffer.AsStream();
        stream.Write(bgra, 0, bgra.Length);
        bitmap.Invalidate();

        BadgeCache[key] = bitmap;
        return bitmap;
    }

    internal static byte[] RenderBadgePixels(
        string iconName,
        int badgePixelSize,
        int iconPixelSize,
        Color badgeColor,
        Color iconColor,
        bool isLightSurface)
    {
        byte[] bgra = new byte[badgePixelSize * badgePixelSize * 4];
        double center = badgePixelSize / 2.0;
        double radius = badgePixelSize / 2.0 - 0.5;
        double iconOffset = (badgePixelSize - iconPixelSize) / 2.0;
        const double circleAa = 0.75;
        const double iconAa = 0.70;

        double bLinR = ToLinear(badgeColor.R / 255.0);
        double bLinG = ToLinear(badgeColor.G / 255.0);
        double bLinB = ToLinear(badgeColor.B / 255.0);
        double iLinR = ToLinear(iconColor.R / 255.0);
        double iLinG = ToLinear(iconColor.G / 255.0);
        double iLinB = ToLinear(iconColor.B / 255.0);
        double badgeLum = 0.2126 * bLinR + 0.7152 * bLinG + 0.0722 * bLinB;
        double badgeAlpha = badgeColor.A / 255.0;
        double iconAlpha = iconColor.A / 255.0;
        bool opaqueBadge = badgeColor.A >= 250;

        for (int py = 0; py < badgePixelSize; py++)
        {
            double dy = (py + 0.5) - center;
            double iy = (py + 0.5 - iconOffset) / iconPixelSize;
            for (int px = 0; px < badgePixelSize; px++)
            {
                double dx = (px + 0.5) - center;
                double dCircle = Math.Sqrt(dx * dx + dy * dy) - radius;
                double covCircle = Smoothstep(circleAa, -circleAa, dCircle);
                if (covCircle <= 0.0)
                    continue;

                double ix = (px + 0.5 - iconOffset) / iconPixelSize;
                double dIconPx = SampleDistance(iconName, ix, iy) * iconPixelSize;
                double covIcon = Smoothstep(iconAa, -iconAa, dIconPx);

                int idx = (py * badgePixelSize + px) * 4;

                if (opaqueBadge)
                {
                    double f = covIcon * iconAlpha;
                    double outR = ToSrgb(bLinR * (1.0 - f) + iLinR * f);
                    double outG = ToSrgb(bLinG * (1.0 - f) + iLinG * f);
                    double outB = ToSrgb(bLinB * (1.0 - f) + iLinB * f);

                    double outA = covCircle;
                    if (isLightSurface && badgeLum < 0.65)
                        outA = 1.0 - Math.Pow(1.0 - covCircle, 1.0 / 2.2);
                    else if (!isLightSurface && badgeLum > 0.12)
                        outA = Math.Pow(covCircle, 1.0 / 1.65);

                    byte a = (byte)Math.Clamp((int)Math.Round(outA * 255.0), 0, 255);
                    if (a == 0) continue;

                    byte cb = (byte)Math.Clamp((int)Math.Round(outB * 255.0), 0, 255);
                    byte cg = (byte)Math.Clamp((int)Math.Round(outG * 255.0), 0, 255);
                    byte cr = (byte)Math.Clamp((int)Math.Round(outR * 255.0), 0, 255);

                    bgra[idx] = (byte)((cb * a + 127) / 255);
                    bgra[idx + 1] = (byte)((cg * a + 127) / 255);
                    bgra[idx + 2] = (byte)((cr * a + 127) / 255);
                    bgra[idx + 3] = a;
                }
                else
                {
                    double ba = covCircle * badgeAlpha;
                    double ia = covIcon * iconAlpha * covCircle;
                    double outA = ia + ba * (1.0 - ia);
                    if (outA <= 0.0) continue;

                    double pb = (iconColor.B / 255.0) * ia + (badgeColor.B / 255.0) * ba * (1.0 - ia);
                    double pg = (iconColor.G / 255.0) * ia + (badgeColor.G / 255.0) * ba * (1.0 - ia);
                    double pr = (iconColor.R / 255.0) * ia + (badgeColor.R / 255.0) * ba * (1.0 - ia);

                    byte a = (byte)Math.Clamp((int)Math.Round(outA * 255.0), 0, 255);
                    if (a == 0) continue;

                    bgra[idx] = (byte)Math.Clamp((int)Math.Round(pb * 255.0), 0, a);
                    bgra[idx + 1] = (byte)Math.Clamp((int)Math.Round(pg * 255.0), 0, a);
                    bgra[idx + 2] = (byte)Math.Clamp((int)Math.Round(pr * 255.0), 0, a);
                    bgra[idx + 3] = a;
                }
            }
        }

        return bgra;
    }

    private static double ToLinear(double srgb) => Math.Pow(Clamp(srgb, 0.0, 1.0), 2.2);

    private static double ToSrgb(double linear) => Math.Pow(Clamp(linear, 0.0, 1.0), 1.0 / 2.2);

    public static WriteableBitmap GetBitmap(string? iconName, int pixelSize, Color color)
    {
        string normalized = string.IsNullOrEmpty(iconName) ? "plug" : iconName;
        int clampedSize = Math.Clamp(pixelSize, 8, 128);
        uint argb = ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
        var key = new CacheKey(normalized, clampedSize, argb);

        if (BitmapCache.TryGetValue(key, out var cached))
            return cached;

        if (BitmapCache.Count > 256)
            BitmapCache.Clear();

        var bitmap = RenderBitmap(normalized, clampedSize, color);
        BitmapCache[key] = bitmap;
        return bitmap;
    }

    private static WriteableBitmap RenderBitmap(string iconName, int pixelSize, Color color)
    {
        var bitmap = new WriteableBitmap(pixelSize, pixelSize);
        byte[] bgra = new byte[pixelSize * pixelSize * 4];
        double aaHalf = pixelSize <= 12 ? 0.55 : 0.60;

        for (int py = 0; py < pixelSize; py++)
        {
            double y = (py + 0.5) / pixelSize;
            for (int px = 0; px < pixelSize; px++)
            {
                double x = (px + 0.5) / pixelSize;
                double distPx = SampleDistance(iconName, x, y) * pixelSize;
                double cov = Smoothstep(aaHalf, -aaHalf, distPx);

                int idx = (py * pixelSize + px) * 4;
                if (cov <= 0.0)
                {
                    continue;
                }

                byte a = (byte)Math.Clamp((int)Math.Round(cov * color.A), 0, 255);
                if (a == 0) continue;

                bgra[idx] = (byte)((color.B * a + 127) / 255);
                bgra[idx + 1] = (byte)((color.G * a + 127) / 255);
                bgra[idx + 2] = (byte)((color.R * a + 127) / 255);
                bgra[idx + 3] = a;
            }
        }

        using var stream = bitmap.PixelBuffer.AsStream();
        stream.Write(bgra, 0, bgra.Length);
        bitmap.Invalidate();
        return bitmap;
    }

    internal static double SampleDistance(string? iconName, double x, double y) => iconName switch
    {
        "home" => IconHome(x, y),
        "gear" => IconGear(x, y),
        "bulb" => IconBulb(x, y),
        "plug" => IconPower(x, y),
        "thermometer" => IconThermometer(x, y),
        "fan" => IconFan(x, y),
        "blinds" => IconBlinds(x, y),
        "sparkles" => IconSparkles(x, y),
        "script" => IconScript(x, y),
        "activity" => IconActivity(x, y),
        "plus" => IconPlus(x, y),
        "minus" => IconMinus(x, y),
        "close" => IconClose(x, y),
        "refresh" => IconRefresh(x, y),
        "search" => IconSearch(x, y),
        "chevronLeft" => IconChevronLeft(x, y),
        "chevronRight" => IconChevronRight(x, y),
        "chevronDown" => IconChevronDown(x, y),
        "check" => IconCheck(x, y),
        "sun" => IconSun(x, y),
        "temp" => IconTemp(x, y),
        "stop" => IconStop(x, y),
        "drag" => IconDrag(x, y),
        "alert" => IconAlert(x, y),
        _ => IconPower(x, y)
    };

    private static double IconPower(double x, double y)
    {
        const double cx = 0.50;
        const double cy = 0.535;
        const double r = 0.315;
        const double t = 0.068;
        double gap = 44.0 * Math.PI / 180.0;

        double dx = x - cx;
        double dy = y - cy;
        double ang = Math.Atan2(dy, dx);
        double rel = ang + Math.PI / 2.0;
        if (rel > Math.PI) rel -= 2.0 * Math.PI;
        if (rel < -Math.PI) rel += 2.0 * Math.PI;

        double dArc;
        if (Math.Abs(rel) >= gap)
        {
            dArc = Math.Abs(Math.Sqrt(dx * dx + dy * dy) - r) - t;
        }
        else
        {
            double ex1 = cx + r * Math.Sin(gap);
            double ey1 = cy - r * Math.Cos(gap);
            double ex2 = cx - r * Math.Sin(gap);
            double ey2 = cy - r * Math.Cos(gap);
            dArc = Math.Min(SdCircle(x, y, ex1, ey1, t), SdCircle(x, y, ex2, ey2, t));
        }

        double dStem = SdSegment(x, y, 0.50, 0.145, 0.50, 0.48, t);
        return Math.Min(dArc, dStem);
    }

    private static double IconFan(double x, double y)
    {
        double d = SdCircle(x, y, 0.50, 0.50, 0.115);
        for (int i = 0; i < 3; i++)
        {
            double a = (i * 120.0 - 90.0) * Math.PI / 180.0;
            double ca = Math.Cos(a);
            double sa = Math.Sin(a);
            double lx = (x - 0.50) * ca + (y - 0.50) * sa;
            double ly = -(x - 0.50) * sa + (y - 0.50) * ca;

            double lobe = SdCircle(lx, ly, 0.275, 0.055, 0.155);
            double arm = SdSegment(lx, ly, 0.05, 0.0, 0.25, 0.045, 0.088);
            double blade = Smin(lobe, arm, 0.045);
            d = Math.Min(d, blade);
        }

        double hole = SdCircle(x, y, 0.50, 0.50, 0.042);
        return Math.Max(d, -hole);
    }

    private static double IconBulb(double x, double y)
    {
        double globe = SdCircle(x, y, 0.50, 0.37, 0.275);
        double neck = SdRoundBox(x, y, 0.50, 0.61, 0.145, 0.13, 0.045);
        double body = Smin(globe, neck, 0.06);
        double base1 = SdSegment(x, y, 0.39, 0.805, 0.61, 0.805, 0.042);
        double base2 = SdSegment(x, y, 0.435, 0.89, 0.565, 0.89, 0.038);
        return Math.Min(body, Math.Min(base1, base2));
    }

    private static double IconThermometer(double x, double y)
    {
        double stem = SdSegment(x, y, 0.50, 0.18, 0.50, 0.68, 0.125);
        double bulb = SdCircle(x, y, 0.50, 0.72, 0.215);
        double outer = Smin(stem, bulb, 0.03);
        double innerSlot = SdSegment(x, y, 0.50, 0.20, 0.50, 0.47, 0.052);
        return Math.Max(outer, -innerSlot);
    }

    private static double IconBlinds(double x, double y)
    {
        double headrail = SdRoundBox(x, y, 0.50, 0.18, 0.38, 0.065, 0.035);
        double slat1 = SdRoundBox(x, y, 0.50, 0.37, 0.33, 0.052, 0.03);
        double slat2 = SdRoundBox(x, y, 0.50, 0.56, 0.33, 0.052, 0.03);
        double slat3 = SdRoundBox(x, y, 0.50, 0.75, 0.33, 0.052, 0.03);
        double cord = SdSegment(x, y, 0.76, 0.22, 0.76, 0.85, 0.025);
        double bead = SdCircle(x, y, 0.76, 0.86, 0.055);
        double slats = Math.Min(Math.Min(headrail, slat1), Math.Min(slat2, slat3));
        return Math.Min(slats, Math.Min(cord, bead));
    }

    private static double IconGear(double x, double y)
    {
        double d = SdCircle(x, y, 0.50, 0.50, 0.31);
        for (int i = 0; i < 6; i++)
        {
            double a = i * 60.0 * Math.PI / 180.0;
            double tx = 0.50 + 0.355 * Math.Cos(a);
            double ty = 0.50 + 0.355 * Math.Sin(a);
            d = Smin(d, SdSegment(x, y, 0.50, 0.50, tx, ty, 0.088), 0.03);
        }

        double hole = SdCircle(x, y, 0.50, 0.50, 0.145);
        return Math.Max(d, -hole);
    }

    private static double IconHome(double x, double y)
    {
        double leftSlope = SdSegment(x, y, 0.50, 0.16, 0.11, 0.48, 0.055);
        double rightSlope = SdSegment(x, y, 0.50, 0.16, 0.89, 0.48, 0.055);
        double gable = SdTriangle(x, y, 0.50, 0.16, 0.15, 0.48, 0.85, 0.48);
        double body = SdRoundBox(x, y, 0.50, 0.66, 0.31, 0.23, 0.065);
        double outer = Math.Min(Math.Min(leftSlope, rightSlope), Math.Min(gable, body));

        double doorBase = SdRoundBox(x, y, 0.50, 0.78, 0.10, 0.13, 0.01);
        double doorArch = SdCircle(x, y, 0.50, 0.65, 0.10);
        double door = Math.Min(doorBase, doorArch);
        return Math.Max(outer, -door);
    }

    private static double IconSparkles(double x, double y)
    {
        double big = SdSparkle(x, y, 0.42, 0.50, 0.36);
        double small = SdSparkle(x, y, 0.76, 0.24, 0.17);
        return Math.Min(big, small);
    }

    private static double SdSparkle(double x, double y, double cx, double cy, double r)
    {
        double box = SdRoundBox(x, y, cx, cy, r, r, 0.02);
        double cr = r * 0.82;
        double c1 = SdCircle(x, y, cx - r, cy - r, cr);
        double c2 = SdCircle(x, y, cx + r, cy - r, cr);
        double c3 = SdCircle(x, y, cx - r, cy + r, cr);
        double c4 = SdCircle(x, y, cx + r, cy + r, cr);
        double corners = Math.Min(Math.Min(c1, c2), Math.Min(c3, c4));
        return Math.Max(box, -corners) - 0.012;
    }

    private static double IconScript(double x, double y) =>
        SdTriangle(x, y, 0.32, 0.22, 0.32, 0.78, 0.78, 0.50) - 0.055;

    private static double IconActivity(double x, double y)
    {
        const double r = 0.065;
        double d1 = SdSegment(x, y, 0.08, 0.52, 0.27, 0.52, r);
        double d2 = SdSegment(x, y, 0.27, 0.52, 0.40, 0.22, r);
        double d3 = SdSegment(x, y, 0.40, 0.22, 0.58, 0.78, r);
        double d4 = SdSegment(x, y, 0.58, 0.78, 0.71, 0.52, r);
        double d5 = SdSegment(x, y, 0.71, 0.52, 0.92, 0.52, r);
        return Math.Min(Math.Min(d1, d2), Math.Min(d3, Math.Min(d4, d5)));
    }

    private static double IconPlus(double x, double y) =>
        Math.Min(
            SdSegment(x, y, 0.50, 0.18, 0.50, 0.82, 0.072),
            SdSegment(x, y, 0.18, 0.50, 0.82, 0.50, 0.072));

    private static double IconMinus(double x, double y) =>
        SdSegment(x, y, 0.18, 0.50, 0.82, 0.50, 0.076);

    private static double IconClose(double x, double y) =>
        Math.Min(
            SdSegment(x, y, 0.22, 0.22, 0.78, 0.78, 0.072),
            SdSegment(x, y, 0.78, 0.22, 0.22, 0.78, 0.072));

    private static double IconCheck(double x, double y) =>
        Math.Min(
            SdSegment(x, y, 0.18, 0.53, 0.41, 0.76, 0.074),
            SdSegment(x, y, 0.41, 0.76, 0.83, 0.26, 0.074));

    private static double IconChevronLeft(double x, double y) =>
        Math.Min(
            SdSegment(x, y, 0.62, 0.20, 0.34, 0.50, 0.068),
            SdSegment(x, y, 0.34, 0.50, 0.62, 0.80, 0.068));

    private static double IconChevronRight(double x, double y) =>
        Math.Min(
            SdSegment(x, y, 0.38, 0.20, 0.66, 0.50, 0.068),
            SdSegment(x, y, 0.66, 0.50, 0.38, 0.80, 0.068));

    private static double IconChevronDown(double x, double y) =>
        Math.Min(
            SdSegment(x, y, 0.20, 0.36, 0.50, 0.66, 0.068),
            SdSegment(x, y, 0.50, 0.66, 0.80, 0.36, 0.068));

    private static double IconRefresh(double x, double y)
    {
        const double cx = 0.50;
        const double cy = 0.50;
        const double r = 0.315;
        const double t = 0.064;
        double tipAngle = -15.0 * Math.PI / 180.0;
        double tailAngle = 60.0 * Math.PI / 180.0;

        double dx = x - cx;
        double dy = y - cy;
        double ang = Math.Atan2(dy, dx);

        double tipX = cx + r * Math.Cos(tipAngle);
        double tipY = cy + r * Math.Sin(tipAngle);
        double tailX = cx + r * Math.Cos(tailAngle);
        double tailY = cy + r * Math.Sin(tailAngle);

        double dArc;
        if (ang <= tipAngle || ang >= tailAngle)
        {
            dArc = Math.Abs(Math.Sqrt(dx * dx + dy * dy) - r) - t;
        }
        else
        {
            dArc = Math.Min(SdCircle(x, y, tipX, tipY, t), SdCircle(x, y, tailX, tailY, t));
        }

        double backAngle = tipAngle - Math.PI / 2.0;
        double barbSpread = 40.0 * Math.PI / 180.0;
        const double barbLen = 0.175;
        double b1x = tipX + barbLen * Math.Cos(backAngle - barbSpread);
        double b1y = tipY + barbLen * Math.Sin(backAngle - barbSpread);
        double b2x = tipX + barbLen * Math.Cos(backAngle + barbSpread);
        double b2y = tipY + barbLen * Math.Sin(backAngle + barbSpread);

        double barb1 = SdSegment(x, y, tipX, tipY, b1x, b1y, 0.056);
        double barb2 = SdSegment(x, y, tipX, tipY, b2x, b2y, 0.056);
        return Math.Min(dArc, Math.Min(barb1, barb2));
    }

    private static double IconSearch(double x, double y)
    {
        double ring = Math.Abs(SdCircle(x, y, 0.43, 0.43, 0.26)) - 0.065;
        double handle = SdSegment(x, y, 0.62, 0.62, 0.84, 0.84, 0.068);
        return Math.Min(ring, handle);
    }

    private static double IconSun(double x, double y)
    {
        double d = SdCircle(x, y, 0.50, 0.50, 0.195);
        for (int i = 0; i < 8; i++)
        {
            double a = i * 45.0 * Math.PI / 180.0;
            double ca = Math.Cos(a);
            double sa = Math.Sin(a);
            d = Math.Min(d, SdSegment(x, y, 0.50 + 0.31 * ca, 0.50 + 0.31 * sa, 0.50 + 0.41 * ca, 0.50 + 0.41 * sa, 0.048));
        }
        return d;
    }

    private static double IconTemp(double x, double y)
    {
        double disc = SdCircle(x, y, 0.50, 0.50, 0.34);
        double ring = Math.Abs(disc) - 0.062;
        double leftHalf = Math.Max(disc, x - 0.50);
        return Math.Min(ring, leftHalf);
    }

    private static double IconStop(double x, double y) =>
        SdRoundBox(x, y, 0.50, 0.50, 0.28, 0.28, 0.08);

    private static double IconDrag(double x, double y)
    {
        double d = double.MaxValue;
        double[] ys = [0.24, 0.50, 0.76];
        double[] xs = [0.35, 0.65];
        foreach (double py in ys)
        {
            foreach (double px in xs)
            {
                d = Math.Min(d, SdCircle(x, y, px, py, 0.075));
            }
        }
        return d;
    }

    private static double Clamp(double v, double lo, double hi) =>
        v < lo ? lo : (v > hi ? hi : v);

    private static double Smoothstep(double e0, double e1, double x)
    {
        double t = Clamp((x - e0) / (e1 - e0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private static double Smin(double a, double b, double k)
    {
        double h = Clamp(0.5 + 0.5 * (b - a) / k, 0.0, 1.0);
        return b * (1.0 - h) + a * h - k * h * (1.0 - h);
    }

    private static double SdCircle(double px, double py, double cx, double cy, double r)
    {
        double dx = px - cx;
        double dy = py - cy;
        return Math.Sqrt(dx * dx + dy * dy) - r;
    }

    private static double SdSegment(double px, double py, double ax, double ay, double bx, double by, double r)
    {
        double pax = px - ax;
        double pay = py - ay;
        double bax = bx - ax;
        double bay = by - ay;
        double lenSq = bax * bax + bay * bay;
        if (lenSq <= 1e-12)
            return SdCircle(px, py, ax, ay, r);

        double h = Clamp((pax * bax + pay * bay) / lenSq, 0.0, 1.0);
        double dx = pax - bax * h;
        double dy = pay - bay * h;
        return Math.Sqrt(dx * dx + dy * dy) - r;
    }

    private static double SdRoundBox(double px, double py, double cx, double cy, double hx, double hy, double r)
    {
        double qx = Math.Abs(px - cx) - (hx - r);
        double qy = Math.Abs(py - cy) - (hy - r);
        double ox = Math.Max(qx, 0.0);
        double oy = Math.Max(qy, 0.0);
        return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0.0) - r;
    }

    private static double SdTriangle(double px, double py, double ax, double ay, double bx, double by, double cx, double cy)
    {
        double e0x = bx - ax, e0y = by - ay;
        double e1x = cx - bx, e1y = cy - by;
        double e2x = ax - cx, e2y = ay - cy;

        double v0x = px - ax, v0y = py - ay;
        double v1x = px - bx, v1y = py - by;
        double v2x = px - cx, v2y = py - cy;

        double t0 = Clamp((v0x * e0x + v0y * e0y) / (e0x * e0x + e0y * e0y), 0.0, 1.0);
        double t1 = Clamp((v1x * e1x + v1y * e1y) / (e1x * e1x + e1y * e1y), 0.0, 1.0);
        double t2 = Clamp((v2x * e2x + v2y * e2y) / (e2x * e2x + e2y * e2y), 0.0, 1.0);

        double pq0x = v0x - e0x * t0, pq0y = v0y - e0y * t0;
        double pq1x = v1x - e1x * t1, pq1y = v1y - e1y * t1;
        double pq2x = v2x - e2x * t2, pq2y = v2y - e2y * t2;

        double s = Math.Sign(e0x * e2y - e0y * e2x);
        double d0Sq = pq0x * pq0x + pq0y * pq0y;
        double d1Sq = pq1x * pq1x + pq1y * pq1y;
        double d2Sq = pq2x * pq2x + pq2y * pq2y;

        double c0 = s * (v0x * e0y - v0y * e0x);
        double c1 = s * (v1x * e1y - v1y * e1x);
        double c2 = s * (v2x * e2y - v2y * e2x);

        double dSq = Math.Min(d0Sq, Math.Min(d1Sq, d2Sq));
        double minCross = Math.Min(c0, Math.Min(c1, c2));
        return -Math.Sqrt(dSq) * Math.Sign(minCross);
    }

    private static double IconAlert(double x, double y)
    {
        double stem = SdSegment(x, y, 0.50, 0.19, 0.50, 0.52, 0.085);
        double dot = SdCircle(x, y, 0.50, 0.79, 0.090);
        return Math.Min(stem, dot);
    }
}
