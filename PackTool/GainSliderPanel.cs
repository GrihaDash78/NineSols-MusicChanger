using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PackTool;

/// <summary>
/// Hosts the gain TrackBar and overlays a small tick mark at a reference value (0 dB).
/// The tick is positioned from the native trackbar channel/thumb rectangles so it lines up
/// exactly with the thumb centre at that value, at any width and DPI.
/// </summary>
internal sealed class GainSliderPanel : Panel
{
    private const int TbmGetThumbRect = 0x0419;
    private const int TbmGetChannelRect = 0x041A;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref RECT lParam);

    private readonly TrackBar _slider;
    private readonly Panel _tick;
    private readonly double _fraction;
    private readonly int _tickHeight;

    public GainSliderPanel(TrackBar slider, double fraction, Color tickColor)
    {
        _slider = slider;
        _fraction = Math.Max(0.0, Math.Min(1.0, fraction));
        _tickHeight = Math.Max(8, slider.Height / 2);

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        _tick = new Panel
        {
            Size = new Size(2, _tickHeight),
            BackColor = tickColor,
            Visible = false,
            TabStop = false,
            Enabled = false,
        };

        _slider.Dock = DockStyle.Fill;
        _slider.Margin = Padding.Empty;
        Controls.Add(_slider);
        Controls.Add(_tick);

        _slider.HandleCreated += (s, e) => PositionTick();
        _slider.SizeChanged += (s, e) => PositionTick();
        Resize += (s, e) => PositionTick();
    }

    public override Size GetPreferredSize(Size proposedSize) => new Size(200, Math.Max(26, _slider.PreferredSize.Height));

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        PositionTick();
    }

    private void PositionTick()
    {
        if (!_slider.IsHandleCreated || _slider.Width <= 0 || _slider.Height <= 0)
        {
            _tick.Visible = false;
            return;
        }

        var channel = new RECT();
        var thumb = new RECT();
        SendMessage(_slider.Handle, TbmGetChannelRect, IntPtr.Zero, ref channel);
        SendMessage(_slider.Handle, TbmGetThumbRect, IntPtr.Zero, ref thumb);

        int thumbWidth = Math.Max(1, thumb.Right - thumb.Left);
        int travel = channel.Right - channel.Left - thumbWidth;
        if (travel <= 0)
        {
            _tick.Visible = false;
            return;
        }

        double thumbCentre = channel.Left + thumbWidth / 2.0 + travel * _fraction;
        int y = (channel.Top + channel.Bottom) / 2 - _tick.Height / 2;
        int x = (int)Math.Round(thumbCentre - _tick.Width / 2.0);

        _tick.Location = new Point(x, y);
        if (!_tick.Visible)
        {
            _tick.Visible = true;
            _tick.BringToFront();
        }
    }
}
