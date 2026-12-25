using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace PackTool;

/// <summary>
/// Seek bar with an optional waveform overview, playback-segment shading, loop-region highlight
/// and a draggable playhead. All ranges are absolute seconds in the audio file.
/// Supports horizontal zoom: mouse wheel zooms around the cursor, Shift+wheel, middle-button
/// drag or right-button drag pans the visible window.
/// </summary>
internal sealed class SeekBar : Control
{
    public const double MaxZoom = 32.0;

    private float[] _peaks;
    private double _duration;
    private double _position;
    private double _segStart;
    private double _segEnd;
    private double _loopStart;
    private double _loopEnd;
    private bool _region;
    private bool _dragging;

    // Zoom state: the visible window is [viewStart, viewStart + duration / zoom].
    private double _zoom = 1.0;
    private double _viewStart;
    private bool _panning;
    private int _panStartX;
    private double _panStartView;

    public event Action<double> SeekRequested;
    public event Action ZoomChanged;

    public SeekBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = false;
        Cursor = Cursors.Hand;
    }

    public bool IsDragging => _dragging;
    public double Zoom => _zoom;
    public bool IsZoomed => _zoom > 1.0001;

    private double ViewSpan => _duration > 0 ? _duration / _zoom : 0;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Duration
    {
        get => _duration;
        set
        {
            double d = double.IsNaN(value) || double.IsInfinity(value) || value < 0 ? 0 : value;
            if (Math.Abs(d - _duration) > 1e-9)
            {
                _duration = d;
                _zoom = 1.0;
                _viewStart = 0;
                _panning = false;
                ZoomChanged?.Invoke();
            }
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Position
    {
        get => _position;
        set
        {
            if (_dragging) return;
            double v = double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Max(0, Math.Min(_duration > 0 ? _duration : value, value));
            if (Math.Abs(v - _position) < 0.0005) return;
            _position = v;
            FollowPosition();
            Invalidate();
        }
    }

    public void SetPeaks(float[] peaks)
    {
        _peaks = peaks;
        Invalidate();
    }

    public void SetRanges(double segStart, double segEnd, bool region, double loopStart, double loopEnd)
    {
        _segStart = segStart;
        _segEnd = segEnd;
        _region = region;
        _loopStart = loopStart;
        _loopEnd = loopEnd;
        Invalidate();
    }

    /// <summary>Forces the displayed playhead even while dragging or when the value is unchanged.</summary>
    public void SetPositionImmediate(double seconds)
    {
        _position = double.IsNaN(seconds) || double.IsInfinity(seconds) ? 0 : Math.Max(0, seconds);
        if (_duration > 0) _position = Math.Min(_position, _duration);
        FollowPosition();
        Invalidate();
    }

    // ================================================================ zoom

    /// <summary>Zooms in (factor &gt; 1) or out (factor &lt; 1) keeping the playhead (or the view centre) fixed.</summary>
    public void ZoomBy(double factor)
    {
        if (_duration <= 0 || factor <= 0) return;
        double span = ViewSpan;
        double anchor = (_position >= _viewStart && _position <= _viewStart + span)
            ? _position
            : _viewStart + span * 0.5;
        ZoomAround(anchor, factor);
    }

    public void FitAll()
    {
        if (_zoom <= 1.0001 && _viewStart == 0) return;
        _zoom = 1.0;
        _viewStart = 0;
        Invalidate();
        ZoomChanged?.Invoke();
    }

    public void PanBy(double seconds)
    {
        if (_duration <= 0 || !IsZoomed) return;
        double v = ClampViewStart(_viewStart + seconds);
        if (Math.Abs(v - _viewStart) < 1e-9) return;
        _viewStart = v;
        Invalidate();
    }

    private void ZoomAround(double anchorTime, double factor)
    {
        if (_duration <= 0) return;
        double oldSpan = ViewSpan;
        double newZoom = Math.Max(1.0, Math.Min(MaxZoom, _zoom * factor));
        if (Math.Abs(newZoom - _zoom) < 1e-9) return;

        double frac = oldSpan > 0 ? (anchorTime - _viewStart) / oldSpan : 0.5;
        frac = Math.Max(0, Math.Min(1, frac));
        double newSpan = _duration / newZoom;
        _zoom = newZoom;
        _viewStart = ClampViewStart(anchorTime - frac * newSpan);
        Invalidate();
        ZoomChanged?.Invoke();
    }

    private double ClampViewStart(double value)
    {
        double span = ViewSpan;
        if (span <= 0) return 0;
        double max = Math.Max(0, _duration - span);
        return Math.Max(0, Math.Min(max, value));
    }

    private void FollowPosition()
    {
        if (!IsZoomed || _duration <= 0) return;
        double span = ViewSpan;
        if (_position < _viewStart || _position > _viewStart + span)
        {
            double v = ClampViewStart(_position - span * 0.5);
            if (Math.Abs(v - _viewStart) > 1e-9) _viewStart = v;
        }
    }

    private double TimeAtX(int x, int width)
    {
        if (_duration <= 0 || width <= 0) return 0;
        double t = _viewStart + (double)x / width * ViewSpan;
        return Math.Max(0, Math.Min(_duration, t));
    }

    // ================================================================ painting

    private int XOf(double seconds, int width)
    {
        double span = ViewSpan;
        if (_duration <= 0 || span <= 0 || width <= 0) return 0;
        return (int)Math.Round((seconds - _viewStart) / span * width);
    }

    private static int ClampInt(int v, int min, int max) => v < min ? min : (v > max ? max : v);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int w = ClientSize.Width;
        int h = ClientSize.Height;
        if (w <= 0 || h <= 0) return;

        using (var bg = new SolidBrush(Color.FromArgb(24, 27, 34)))
            g.FillRectangle(bg, 0, 0, w, h);

        if (_duration <= 0)
        {
            using var b = new SolidBrush(Color.FromArgb(120, 128, 142));
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Loc.S.NoAudioBar, Font, b, new RectangleF(0, 0, w, h), sf);
            using var pen0 = new Pen(Color.FromArgb(70, 78, 92));
            g.DrawRectangle(pen0, 0, 0, w - 1, h - 1);
            return;
        }

        int mid = h / 2;
        int half = Math.Max(4, mid - 4);
        double span = ViewSpan;

        // Waveform for the visible window.
        if (_peaks != null && _peaks.Length > 0)
        {
            using var wfBrush = new SolidBrush(Color.FromArgb(104, 132, 168));
            int n = _peaks.Length;
            for (int x = 0; x < w; x++)
            {
                double t0 = _viewStart + (double)x / w * span;
                double t1 = _viewStart + (double)(x + 1) / w * span;
                double fb0 = t0 / _duration * n;
                double fb1 = t1 / _duration * n;
                int b0 = ClampInt((int)Math.Floor(fb0), 0, n - 1);
                int b1 = ClampInt((int)Math.Floor(fb1), 0, n - 1);
                float p;
                if (b1 > b0)
                {
                    // Several peak buckets fall inside one pixel: show the loudest.
                    float max = 0f;
                    for (int b = b0; b <= b1; b++)
                        if (_peaks[b] > max) max = _peaks[b];
                    p = max;
                }
                else
                {
                    // Zoomed in: interpolate between neighbouring buckets for a smooth curve.
                    double center = (fb0 + fb1) * 0.5 - 0.5;
                    int i0 = ClampInt((int)Math.Floor(center), 0, n - 1);
                    int i1 = Math.Min(n - 1, i0 + 1);
                    float frac = (float)Math.Max(0, Math.Min(1, center - i0));
                    p = _peaks[i0] + (_peaks[i1] - _peaks[i0]) * frac;
                }
                if (p < 0f) p = 0f; else if (p > 1f) p = 1f;
                int hh = (int)Math.Round(p * half);
                if (hh < 1) hh = 1;
                g.FillRectangle(wfBrush, x, mid - hh, 1, hh * 2);
            }
        }
        else
        {
            using var line = new Pen(Color.FromArgb(70, 80, 96));
            g.DrawLine(line, 0, mid, w, mid);
        }

        int xSeg0 = ClampInt(XOf(_segStart, w), 0, w);
        int xSeg1 = ClampInt(XOf(_segEnd, w), 0, w);

        // Dim the parts outside the playback segment.
        using (var dim = new SolidBrush(Color.FromArgb(125, 10, 12, 16)))
        {
            if (xSeg0 > 0) g.FillRectangle(dim, 0, 0, Math.Min(xSeg0, w), h);
            if (xSeg1 < w) g.FillRectangle(dim, Math.Max(xSeg1, 0), 0, w - Math.Max(xSeg1, 0), h);
        }

        if (_region && _loopEnd > _loopStart)
        {
            int xa = XOf(_loopStart, w);
            int xb = XOf(_loopEnd, w);
            int fa = ClampInt(xa, 0, w);
            int fb = ClampInt(xb, 0, w);
            if (fb > fa)
            {
                using var fill = new SolidBrush(Color.FromArgb(56, 76, 141, 255));
                g.FillRectangle(fill, fa, 0, Math.Max(1, fb - fa), h);
            }
            using (var pen = new Pen(Color.FromArgb(120, 176, 255), 2f))
            {
                if (xa >= 0 && xa <= w) g.DrawLine(pen, xa, 0, xa, h);
                if (xb >= 0 && xb <= w) g.DrawLine(pen, xb, 0, xb, h);
            }
            if (_segStart > 0.0005 && _segStart < _loopEnd)
            {
                using var sp = new Pen(Color.FromArgb(255, 190, 60), 2f);
                int xs = XOf(_segStart, w);
                if (xs >= 0 && xs <= w) g.DrawLine(sp, xs, 0, xs, h);
            }
        }
        else if (!_region)
        {
            using var pen = new Pen(Color.FromArgb(255, 190, 60), 2f);
            if (_segStart > 0.0005)
            {
                int xs = XOf(_segStart, w);
                if (xs >= 0 && xs <= w) g.DrawLine(pen, xs, 0, xs, h);
            }
            if (_segEnd < _duration - 0.0005)
            {
                int xe = XOf(_segEnd, w);
                if (xe >= 0 && xe <= w) g.DrawLine(pen, xe, 0, xe, h);
            }
        }

        // Playhead.
        if (_position >= _viewStart - 0.001 && _position <= _viewStart + span + 0.001)
        {
            int xp = ClampInt(XOf(_position, w), 0, w - 1);
            using (var ph = new Pen(Color.FromArgb(255, 92, 92), 2f))
                g.DrawLine(ph, xp, 0, xp, h);
        }

        // When zoomed in, show a thin overview strip with the visible window highlighted.
        if (IsZoomed)
        {
            int vx0 = ClampInt((int)Math.Round(_viewStart / _duration * w), 0, w);
            int vx1 = ClampInt((int)Math.Round((_viewStart + span) / _duration * w), 0, w);
            using (var track = new SolidBrush(Color.FromArgb(90, 12, 14, 18)))
                g.FillRectangle(track, 0, 0, w, 5);
            using (var window = new SolidBrush(Color.FromArgb(220, 255, 190, 60)))
                g.FillRectangle(window, vx0, 0, Math.Max(2, vx1 - vx0), 5);
        }

        using (var border = new Pen(Color.FromArgb(70, 78, 92)))
            g.DrawRectangle(border, 0, 0, w - 1, h - 1);
    }

    // ================================================================ mouse input

    private void SeekAtX(int x)
    {
        if (_duration <= 0 || ClientSize.Width <= 0) return;
        double t = TimeAtX(x, ClientSize.Width);
        t = Math.Round(t, 3);
        _position = t;
        Invalidate();
        SeekRequested?.Invoke(t);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if ((e.Button == MouseButtons.Middle || e.Button == MouseButtons.Right) && _duration > 0 && IsZoomed)
        {
            Focus();
            _panning = true;
            _panStartX = e.X;
            _panStartView = _viewStart;
            Capture = true;
            Cursor = Cursors.SizeWE;
            return;
        }
        if (e.Button != MouseButtons.Left || _duration <= 0) return;
        Focus();
        _dragging = true;
        Capture = true;
        SeekAtX(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_panning)
        {
            int dx = e.X - _panStartX;
            double span = ViewSpan;
            if (ClientSize.Width > 0 && span > 0)
            {
                _viewStart = ClampViewStart(_panStartView - (double)dx / ClientSize.Width * span);
                Invalidate();
            }
            return;
        }
        if (_dragging) SeekAtX(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_panning)
        {
            if (e.Button == MouseButtons.Middle || e.Button == MouseButtons.Right)
            {
                _panning = false;
                Capture = false;
                Cursor = Cursors.Hand;
            }
            return;
        }
        if (!_dragging) return;
        SeekAtX(e.X);
        _dragging = false;
        Capture = false;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _dragging = false;
            _panning = false;
            Cursor = Cursors.Hand;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_duration <= 0) return;
        if ((ModifierKeys & Keys.Shift) == Keys.Shift)
        {
            PanBy(-e.Delta / 120.0 * ViewSpan * 0.15);
        }
        else
        {
            double factor = Math.Pow(1.25, e.Delta / 120.0);
            ZoomAround(TimeAtX(e.X, ClientSize.Width), factor);
        }
        if (e is HandledMouseEventArgs h) h.Handled = true;
    }
}

/// <summary>Builds a compact peak overview of an audio file for the seek bar (runs on a worker thread).</summary>
internal static class Waveform
{
    // High enough to stay smooth when zoomed in (32x on a ~700 px wide bar needs ~10-20 buckets/s).
    public const int Buckets = 12000;

    public static float[] Compute(string path, CancellationToken token)
    {
        var audio = NineSolsMusicReplacer.PcmDecoder.Decode(path);
        token.ThrowIfCancellationRequested();

        int frames = audio.Frames;
        int ch = audio.Channels;
        if (frames <= 0 || ch <= 0) return null;

        int buckets = Math.Min(Buckets, frames);
        var peaks = new float[buckets];
        float[] s = audio.Samples;
        float globalMax = 0f;

        for (int b = 0; b < buckets; b++)
        {
            if ((b & 255) == 0) token.ThrowIfCancellationRequested();
            int f0 = (int)((long)b * frames / buckets);
            int f1 = (int)((long)(b + 1) * frames / buckets);
            if (f1 <= f0) f1 = f0 + 1;
            if (f1 > frames) f1 = frames;

            float max = 0f;
            for (int f = f0; f < f1; f++)
            {
                int baseIdx = f * ch;
                for (int c = 0; c < ch; c++)
                {
                    float a = Math.Abs(s[baseIdx + c]);
                    if (a > max) max = a;
                }
            }
            peaks[b] = max;
            if (max > globalMax) globalMax = max;
        }

        if (globalMax > 0.0001f)
        {
            float inv = 1f / globalMax;
            for (int b = 0; b < buckets; b++) peaks[b] *= inv;
        }
        return peaks;
    }
}
