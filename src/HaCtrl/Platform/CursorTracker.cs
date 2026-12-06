namespace HaCtrl.Platform;

public readonly record struct ScreenPoint(int X, int Y);

/// <summary>
/// Samples cursor positions every 40ms so delayed clicks forwarded by menu-bar tools
/// such as MyDockFinder can still resolve back to the stationary dwell cluster where the click happened.
/// </summary>
public sealed class CursorTracker : IDisposable
{
    public const int SampleIntervalMs = 40;
    public const long HistoryMs = 1000;
    public const long DwellWindowMs = 240;
    public const int DwellRadiusPx = 6;

    private readonly object _lock = new();
    private readonly List<(long TimestampMs, ScreenPoint Point)> _samples = [];
    private readonly Func<long> _clockMs;
    private readonly Func<ScreenPoint> _cursorReader;
    private Timer? _timer;

    public CursorTracker(Func<long>? clockMs = null, Func<ScreenPoint>? cursorReader = null)
    {
        _clockMs = clockMs ?? (() => Environment.TickCount64);
        _cursorReader = cursorReader ?? ReadSystemCursor;
    }

    public void Start()
    {
        if (_timer is not null) return;
        lock (_lock) _samples.Clear();
        _timer = new Timer(_ => RecordSample(_clockMs(), _cursorReader()), null, 0, SampleIntervalMs);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        lock (_lock) _samples.Clear();
    }

    public void RecordSample(long timestampMs, ScreenPoint point)
    {
        lock (_lock)
        {
            _samples.Add((timestampMs, point));
            while (_samples.Count > 0 && timestampMs - _samples[0].TimestampMs > HistoryMs)
            {
                _samples.RemoveAt(0);
            }
        }
    }

    public ScreenPoint LastClickPoint()
    {
        long now = _clockMs();
        ScreenPoint fallback = _cursorReader();

        lock (_lock)
        {
            if (_samples.Count == 0)
                return fallback;

            var newest = _samples[^1];

            for (int i = _samples.Count - 1; i >= 0; i--)
            {
                var sample = _samples[i];
                if (now - sample.TimestampMs > HistoryMs)
                    break;

                for (int j = i - 1; j >= 0; j--)
                {
                    var previous = _samples[j];
                    if (sample.TimestampMs - previous.TimestampMs > DwellWindowMs)
                        break;

                    if (Math.Abs(sample.Point.X - previous.Point.X) <= DwellRadiusPx &&
                        Math.Abs(sample.Point.Y - previous.Point.Y) <= DwellRadiusPx)
                    {
                        return sample.Point;
                    }
                }
            }

            return newest.Point;
        }
    }

    public static ScreenPoint ReadSystemCursor()
    {
        return NativeMethods.GetCursorPos(out var pt)
            ? new ScreenPoint(pt.X, pt.Y)
            : new ScreenPoint(0, 0);
    }

    public void Dispose()
    {
        Stop();
    }
}
