using System.ComponentModel;
using HaCtrl.UI.Themes;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class CapsuleSlider : UserControl, IDetachableControl
{
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(CapsuleSlider), new PropertyMetadata(0.0, OnLayoutPropChanged));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(CapsuleSlider), new PropertyMetadata(100.0, OnLayoutPropChanged));

    public static readonly DependencyProperty StepProperty = DependencyProperty.Register(
        nameof(Step), typeof(double), typeof(CapsuleSlider), new PropertyMetadata(1.0));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(CapsuleSlider), new PropertyMetadata(0.0, OnLayoutPropChanged));

    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(CapsuleSlider), new PropertyMetadata("%", OnLayoutPropChanged));

    public static readonly DependencyProperty IsTemperatureGradientProperty = DependencyProperty.Register(
        nameof(IsTemperatureGradient), typeof(bool), typeof(CapsuleSlider), new PropertyMetadata(false, OnLayoutPropChanged));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(CapsuleSlider), new PropertyMetadata(null, OnLayoutPropChanged));

    private static readonly SolidColorBrush GradientTextBrush = new(Color.FromArgb(0xDC, 0x1C, 0x1E, 0x24));

    private bool _dragging;
    private uint? _capturedPointerId;
    private bool _paletteSubscribed;
    private bool _detached;

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<double>? ValueScrubbed;

    public CapsuleSlider()
    {
        InitializeComponent();
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_detached) return;
        if (!_paletteSubscribed)
        {
            Palette.PropertyChanged += OnPalettePropertyChanged;
            _paletteSubscribed = true;
        }
        UpdateVisuals();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_paletteSubscribed)
        {
            Palette.PropertyChanged -= OnPalettePropertyChanged;
            _paletteSubscribed = false;
        }
    }

    public void Detach()
    {
        if (_detached) return;
        _detached = true;
        if (_paletteSubscribed)
        {
            Palette.PropertyChanged -= OnPalettePropertyChanged;
            _paletteSubscribed = false;
        }
        Bindings.StopTracking();
    }

    private void OnPalettePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_detached) UpdateVisuals();
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Step
    {
        get => (double)GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public bool IsTemperatureGradient
    {
        get => (bool)GetValue(IsTemperatureGradientProperty);
        set => SetValue(IsTemperatureGradientProperty, value);
    }

    public Brush? AccentBrush
    {
        get => (Brush?)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    private static void OnLayoutPropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CapsuleSlider slider) slider.UpdateVisuals();
    }

    private void OnTrackSizeChanged(object sender, SizeChangedEventArgs e) => UpdateVisuals();

    private void UpdateVisuals()
    {
        double width = TrackGrid.ActualWidth;
        if (width <= 0) return;

        double min = Minimum;
        double max = Math.Max(min + 0.0001, Maximum);
        double clamped = Math.Clamp(Value, min, max);
        double ratio = (clamped - min) / (max - min);

        const double thumbSize = 22.0;
        const double pad = 3.0;
        double travel = Math.Max(0, width - thumbSize - pad * 2);
        double thumbX = pad + ratio * travel;

        ThumbTransform.X = thumbX;

        if (IsTemperatureGradient)
        {
            TempGradientFill.Visibility = Visibility.Visible;
            SolidFill.Visibility = Visibility.Collapsed;
            ValueLabel.Foreground = GradientTextBrush;
            if (thumbX < 62)
            {
                ValueLabel.HorizontalAlignment = HorizontalAlignment.Right;
                ValueLabel.Margin = new Thickness(0, 0, 12, 0);
            }
            else
            {
                ValueLabel.HorizontalAlignment = HorizontalAlignment.Left;
                ValueLabel.Margin = new Thickness(12, 0, 0, 0);
            }
        }
        else
        {
            TempGradientFill.Visibility = Visibility.Collapsed;
            SolidFill.Visibility = Visibility.Visible;
            SolidFill.Background = AccentBrush ?? Palette.SliderFillBackground;
            double fillW = clamped <= min ? 0 : Math.Min(width, thumbX + thumbSize + pad);
            SolidFill.Width = fillW;

            if (thumbX >= 52)
            {
                ValueLabel.HorizontalAlignment = HorizontalAlignment.Left;
                ValueLabel.Margin = new Thickness(12, 0, 0, 0);
                ValueLabel.Foreground = Palette.SliderTextOnFill;
            }
            else
            {
                ValueLabel.HorizontalAlignment = HorizontalAlignment.Right;
                ValueLabel.Margin = new Thickness(0, 0, 12, 0);
                ValueLabel.Foreground = Palette.SliderTextOnTrack;
            }
        }

        double rounded = Math.Round(clamped * 10) / 10;
        ValueLabel.Text = $"{rounded}{Unit}";
    }

    private void ApplyPointerPosition(double x)
    {
        double width = TrackGrid.ActualWidth;
        if (width <= 28) return;

        const double pad = 14.0;
        double usable = Math.Max(1.0, width - pad * 2);
        double ratio = Math.Clamp((x - pad) / usable, 0.0, 1.0);

        double min = Minimum;
        double max = Math.Max(min, Maximum);
        double step = Step > 0 ? Step : 1.0;

        double raw = min + ratio * (max - min);
        double snapped = min + Math.Round((raw - min) / step) * step;
        double clamped = Math.Clamp(Math.Round(snapped * 100) / 100, min, max);

        Value = clamped;
        UpdateVisuals();
        ValueScrubbed?.Invoke(clamped);
    }

    private void OnTrackPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _dragging = true;
        _capturedPointerId = e.Pointer.PointerId;
        TrackGrid.CapturePointer(e.Pointer);
        ApplyPointerPosition(e.GetCurrentPoint(TrackGrid).Position.X);
        e.Handled = true;
    }

    private void OnTrackPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging || _capturedPointerId != e.Pointer.PointerId) return;
        ApplyPointerPosition(e.GetCurrentPoint(TrackGrid).Position.X);
        e.Handled = true;
    }

    private void OnTrackPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        EndDrag(e);
    }

    private void OnTrackPointerCanceled(object sender, PointerRoutedEventArgs e)
    {
        EndDrag(e);
    }

    private void OnTrackPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _dragging = false;
        _capturedPointerId = null;
    }

    private void EndDrag(PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        _capturedPointerId = null;
        try { TrackGrid.ReleasePointerCapture(e.Pointer); } catch { /* ignore */ }
        e.Handled = true;
    }

    private void OnTrackPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        int delta = e.GetCurrentPoint(TrackGrid).Properties.MouseWheelDelta;
        if (delta == 0) return;
        double step = Step > 0 ? Step : 1.0;
        double next = Math.Clamp(Value + (delta > 0 ? step : -step), Minimum, Maximum);
        Value = next;
        UpdateVisuals();
        ValueScrubbed?.Invoke(next);
        e.Handled = true;
    }
}
