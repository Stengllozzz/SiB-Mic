using System.Drawing.Drawing2D;

namespace SiBMic.App.UI;

/// <summary>Простой VU-метр с логарифмической шкалой и удержанием пика.</summary>
public sealed class LevelMeterControl : Control
{
    private const float MinDb = -60f;
    private const float MaxDb = 0f;

    private float _level;
    private float _peak;
    private int _peakHoldTicks;

    public LevelMeterControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        BackColor = Theme.Background;
        ForeColor = Theme.TextSecondary;
        MinimumSize = new Size(120, 12);
        Margin = new Padding(0);
    }

    /// <summary>Линейный пик 0..1 за последний интервал опроса.</summary>
    public void SetLevel(float peak)
    {
        float target = Math.Clamp(peak, 0f, 1f);

        _level = target >= _level ? target : _level * 0.78f + target * 0.22f;

        if (target >= _peak)
        {
            _peak = target;
            _peakHoldTicks = 30;
        }
        else if (_peakHoldTicks > 0)
        {
            _peakHoldTicks--;
        }
        else
        {
            _peak *= 0.985f;
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        const int barHeight = 10;
        const int peakWidth = 2;
        var bar = new Rectangle(0, Math.Max(0, (Height - barHeight) / 2), Math.Max(12, Width), barHeight);
        float radius = barHeight / 2f;

        using (GraphicsPath track = CardPanel.CreateRoundedRect(bar, radius))
        using (var background = new SolidBrush(Theme.SurfaceElevated))
        {
            g.FillPath(background, track);
        }

        float levelPosition = ToPosition(ToDb(_level));
        int litWidth = (int)Math.Round(bar.Width * levelPosition);

        if (litWidth > peakWidth)
        {
            using GraphicsPath clip = CardPanel.CreateRoundedRect(bar, radius);
            g.SetClip(clip);
            var lit = new Rectangle(bar.X, bar.Y, litWidth, bar.Height);
            using var gradient = new LinearGradientBrush(bar, Color.Empty, Color.Empty, 0f)
            {
                InterpolationColors = new ColorBlend
                {
                    Colors = new[]
                    {
                        Theme.Green,
                        Theme.Green,
                        Theme.Yellow,
                        Theme.Red
                    },
                    Positions = new[] { 0f, 0.62f, 0.84f, 1f }
                }
            };
            g.FillRectangle(gradient, lit);
            g.ResetClip();
        }

        if (_peak > 0.0005f)
        {
            int peakX = bar.X + (int)Math.Round(bar.Width * ToPosition(ToDb(_peak)));
            peakX = Math.Clamp(peakX, bar.Left, bar.Right - peakWidth);
            using var peakBrush = new SolidBrush(Theme.TextPrimary);
            g.FillRectangle(peakBrush, peakX, bar.Y, peakWidth, bar.Height);
        }
    }

    private static float ToDb(float linear)
    {
        if (linear <= 0.000001f)
        {
            return MinDb;
        }

        return Math.Clamp(20f * MathF.Log10(linear), MinDb, MaxDb);
    }

    private static float ToPosition(float db) => Math.Clamp((db - MinDb) / (MaxDb - MinDb), 0f, 1f);
}
