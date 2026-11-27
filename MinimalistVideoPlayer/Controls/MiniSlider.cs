using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MinimalistVideoPlayer.Controls;

/// <summary>
/// A tiny, fully custom slider (value 0..1) drawn directly: no templates, very cheap to render.
/// Used for the timeline and the volume control.
/// </summary>
public sealed class MiniSlider : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(MiniSlider),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, null,
            (d, v) => Math.Clamp(v is double x && !double.IsNaN(x) ? x : 0.0, 0.0, 1.0)));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(MiniSlider),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillBrushProperty = DependencyProperty.Register(
        nameof(FillBrush), typeof(Brush), typeof(MiniSlider),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThumbBrushProperty = DependencyProperty.Register(
        nameof(ThumbBrush), typeof(Brush), typeof(MiniSlider),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush TrackBrush { get => (Brush)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public Brush FillBrush { get => (Brush)GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }
    public Brush ThumbBrush { get => (Brush)GetValue(ThumbBrushProperty); set => SetValue(ThumbBrushProperty, value); }

    /// <summary>Raised when the user presses the slider (before the value changes).</summary>
    public event Action? DragStarted;
    /// <summary>Raised whenever the user changes the value by mouse (press or drag).</summary>
    public event Action<double>? ValueChangedByUser;
    /// <summary>Raised on release with the final value.</summary>
    public event Action<double>? DragCompleted;
    /// <summary>Raised while hovering: ratio (0..1) and whether the mouse is inside.</summary>
    public event Action<double, bool>? HoverChanged;

    bool _hover, _dragging;

    public MiniSlider()
    {
        Height = 22;
        Focusable = false;
        Cursor = Cursors.Hand;
        SnapsToDevicePixels = true;
        SetResourceReference(TrackBrushProperty, "SliderTrack");
        SetResourceReference(FillBrushProperty, "SliderFill");
        SetResourceReference(ThumbBrushProperty, "SliderThumb");
    }

    double RatioAt(MouseEventArgs e)
    {
        double w = ActualWidth - 12;
        if (w <= 0) return 0;
        return Math.Clamp((e.GetPosition(this).X - 6) / w, 0, 1);
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); _hover = true; InvalidateVisual(); }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false; InvalidateVisual();
        HoverChanged?.Invoke(0, false);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _dragging = true;
        CaptureMouse();
        DragStarted?.Invoke();
        double r = RatioAt(e);
        SetCurrentValue(ValueProperty, r);
        ValueChangedByUser?.Invoke(r);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        double r = RatioAt(e);
        if (_dragging)
        {
            SetCurrentValue(ValueProperty, r);
            ValueChangedByUser?.Invoke(r);
        }
        HoverChanged?.Invoke(r, true);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        double r = RatioAt(e);
        SetCurrentValue(ValueProperty, r);
        DragCompleted?.Invoke(r);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        // invisible hit area so the whole control is clickable
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        bool big = _hover || _dragging;
        double th = big ? 6 : 4;
        double left = 6, usable = Math.Max(0, w - 12);
        double y = (h - th) / 2;
        double fillW = usable * Value;

        dc.DrawRoundedRectangle(TrackBrush, null, new Rect(left, y, usable, th), th / 2, th / 2);
        if (fillW > 0) dc.DrawRoundedRectangle(FillBrush, null, new Rect(left, y, fillW, th), th / 2, th / 2);
        if (big) dc.DrawEllipse(ThumbBrush, null, new Point(left + fillW, h / 2), 6.5, 6.5);
    }
}
