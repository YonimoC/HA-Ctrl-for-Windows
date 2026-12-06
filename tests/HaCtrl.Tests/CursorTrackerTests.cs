using HaCtrl.Platform;
using Xunit;

namespace HaCtrl.Tests;

public sealed class CursorTrackerTests
{
    [Fact]
    public void LastClickPoint_FindsDwellClusterBeforePointerMovedAway()
    {
        long now = 1000;
        var currentCursor = new ScreenPoint(1200, 500);
        using var tracker = new CursorTracker(() => now, () => currentCursor);

        // User hovered & clicked on MyDockFinder top bar at ~(720, 16)
        tracker.RecordSample(500, new ScreenPoint(718, 16));
        tracker.RecordSample(540, new ScreenPoint(720, 16));
        tracker.RecordSample(580, new ScreenPoint(721, 17));
        tracker.RecordSample(620, new ScreenPoint(720, 16));
        // Then user moved pointer rapidly down/right before delayed click event arrived
        tracker.RecordSample(700, new ScreenPoint(840, 120));
        tracker.RecordSample(850, new ScreenPoint(1000, 320));
        tracker.RecordSample(960, new ScreenPoint(1200, 500));

        var resolved = tracker.LastClickPoint();

        Assert.InRange(resolved.X, 714, 726);
        Assert.InRange(resolved.Y, 10, 22);
    }

    [Fact]
    public void LastClickPoint_ReturnsLiveCursorWhenNoSamplesExist()
    {
        using var tracker = new CursorTracker(() => 500, () => new ScreenPoint(300, 20));
        Assert.Equal(new ScreenPoint(300, 20), tracker.LastClickPoint());
    }
}
