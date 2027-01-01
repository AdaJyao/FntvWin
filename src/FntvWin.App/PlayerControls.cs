using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace FntvWin.App;

/// <summary>播放器进度条：圆角轨道 + 主题色进度 + 悬停/拖动时间气泡；松手时提交 seek。</summary>
public sealed class SeekBar : FrameworkElement
{
    private const double Pad = 7;
    private const double TrackH = 4;

    private double _duration;
    private double _position;
    private bool _hover;
    private bool _dragging;
    private double _dragSeconds;
    private Point _mouse;

    public event Action<double>? SeekRequested;

    public bool IsDragging => _dragging;
    public double DragSeconds => _dragSeconds;

    public void SetState(double position, double duration)
    {
        if (double.IsNaN(duration) || duration < 0) duration = 0;
        if (double.IsNaN(position) || position < 0) position = 0;
        if (_dragging) { _duration = duration; return; }
        bool changed = Math.Abs(_duration - duration) > 0.2 || Math.Abs(_position - position) > 0.1;
        _duration = duration;
        _position = position;
        if (changed) InvalidateVisual();
    }

    private double TrackWidth => Math.Max(1, ActualWidth - Pad * 2);
    private double FracFromX(double x) => _duration <= 0 ? 0 : Math.Clamp((x - Pad) / TrackWidth, 0, 1);
    private double TimeFromX(double x) => FracFromX(x) * _duration;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 1 || h <= 1) return;
        double cy = h - 10;
        double tw = TrackWidth;
        double dur = Math.Max(0.001, _duration);
        double val = _dragging ? _dragSeconds : _position;
        double frac = Math.Clamp(val / dur, 0, 1);
        var accent = (TryFindResource("Accent") as Brush) ?? Brushes.DodgerBlue;

        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF)), null, new Rect(Pad, cy - TrackH / 2, tw, TrackH), 2, 2);

        if (_hover || _dragging)
        {
            double hf = _dragging ? frac : FracFromX(_mouse.X);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), null, new Rect(Pad, cy - TrackH / 2, tw * hf, TrackH), 2, 2);
        }
        if (frac > 0)
            dc.DrawRoundedRectangle(accent, null, new Rect(Pad, cy - TrackH / 2, Math.Max(2, tw * frac), TrackH), 2, 2);

        double tx = Pad + tw * frac;
        double r = (_hover || _dragging) ? 6.5 : 5;
        dc.DrawEllipse(Brushes.White, null, new Point(tx, cy), r, r);

        if ((_hover || _dragging) && _duration > 0)
        {
            double secs = _dragging ? _dragSeconds : FracFromX(_mouse.X) * _duration;
            string text = Format(secs);
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double bw = ft.Width + 14, bh = 20;
            double bx = Math.Clamp(_mouse.X - bw / 2, 0, Math.Max(0, w - bw));
            double by = Math.Max(0, cy - 32);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xE6, 0x10, 0x10, 0x10)), null, new Rect(bx, by, bw, bh), 5, 5);
            dc.DrawText(ft, new Point(bx + 7, by + (bh - ft.Height) / 2));
        }
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        _mouse = e.GetPosition(this);
        Cursor = Cursors.Hand;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _mouse = e.GetPosition(this);
        if (_dragging) _dragSeconds = TimeFromX(_mouse.X);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_duration <= 0) return;
        _mouse = e.GetPosition(this);
        _dragging = true;
        _dragSeconds = TimeFromX(_mouse.X);
        CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        InvalidateVisual();
        SeekRequested?.Invoke(_dragSeconds);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging)
        {
            _dragging = false;
            InvalidateVisual();
        }
    }

    private static string Format(double seconds)
    {
        if (seconds < 0) seconds = 0;
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}

/// <summary>播放器音量条（0..1）。</summary>
public sealed class MiniSlider : FrameworkElement
{
    private double _value = 1.0;
    private bool _dragging;
    private bool _hover;
    private Point _mouse;

    public event Action<double>? ValueChanged;

    public bool IsDragging => _dragging;

    public void SetValue(double v)
    {
        if (_dragging) return;
        v = Math.Clamp(v, 0, 1);
        if (Math.Abs(v - _value) > 0.004)
        {
            _value = v;
            InvalidateVisual();
        }
    }

    private double TrackW => Math.Max(1, ActualWidth - 12);
    private double ValueFromX(double x) => Math.Clamp((x - 6) / TrackW, 0, 1);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 1 || h <= 1) return;
        double cy = h / 2;
        var accent = (TryFindResource("Accent") as Brush) ?? Brushes.DodgerBlue;
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)), null, new Rect(6, cy - 1.5, TrackW, 3), 1.5, 1.5);
        if (_value > 0)
            dc.DrawRoundedRectangle(accent, null, new Rect(6, cy - 1.5, Math.Max(2, TrackW * _value), 3), 1.5, 1.5);
        double tx = 6 + TrackW * _value;
        double r = (_hover || _dragging) ? 6 : 5;
        dc.DrawEllipse(Brushes.White, null, new Point(tx, cy), r, r);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Cursor = Cursors.Hand;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _mouse = e.GetPosition(this);
        if (_dragging)
        {
            _value = ValueFromX(_mouse.X);
            InvalidateVisual();
            ValueChanged?.Invoke(_value);
        }
        else InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _mouse = e.GetPosition(this);
        _dragging = true;
        _value = ValueFromX(_mouse.X);
        CaptureMouse();
        InvalidateVisual();
        ValueChanged?.Invoke(_value);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        InvalidateVisual();
        ValueChanged?.Invoke(_value);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging)
        {
            _dragging = false;
            InvalidateVisual();
        }
    }
}
