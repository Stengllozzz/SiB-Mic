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

        BackColor = Color.FromArgb(22, 25, 31);
        ForeColor = Color.FromArgb(200, 205, 214);
        MinimumSize = new Size(120, 36);
        Margin = new Padding(8, 6, 8, 6);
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

        var bar = new Rectangle(6, 4, Math.Max(10, Width - 12), Math.Max(8, Height - 20));

        using (var background = new SolidBrush(Color.FromArgb(12, 14, 18)))
        {
            g.FillRectangle(background, bar);
        }

        // Затемнённые зоны шкалы.
        using (var dim = new LinearGradientBrush(bar, Color.FromArgb(18, 34, 24), Color.FromArgb(34, 20, 20), 0f))
        {
            g.FillRectangle(dim, bar);
        }

        float levelDb = ToDb(_level);
        float levelPosition = ToPosition(levelDb);
        int litWidth = (int)Math.Round(bar.Width * levelPosition);

        if (litWidth > 0)
        {
            var lit = new Rectangle(bar.X, bar.Y, litWidth, bar.Height);
            using var gradient = new LinearGradientBrush(bar, Color.Empty, Color.Empty, 0f)
            {
                InterpolationColors = new ColorBlend
                {
                    Colors = new[]
                    {
                        Color.FromArgb(46, 204, 113),
                        Color.FromArgb(46, 204, 113),
                        Color.FromArgb(241, 196, 15),
                        Color.FromArgb(231, 76, 60)
                    },
                    Positions = new[] { 0f, 0.62f, 0.84f, 1f }
                }
            };
            g.FillRectangle(gradient, lit);
        }

        if (_peak > 0.0005f)
        {
            int peakX = bar.X + (int)Math.Round(bar.Width * ToPosition(ToDb(_peak)));
            peakX = Math.Clamp(peakX, bar.Left, bar.Right - 2);
            using var peakPen = new Pen(Color.FromArgb(240, 240, 240), 2f);
            g.DrawLine(peakPen, peakX, bar.Top, peakX, bar.Bottom);
        }

        using (var border = new Pen(Color.FromArgb(58, 64, 74)))
        {
            g.DrawRectangle(border, bar);
        }

        using var font = new Font("Segoe UI", 6.5f, FontStyle.Regular, GraphicsUnit.Point);
        using var labelBrush = new SolidBrush(Color.FromArgb(150, 158, 170));
        foreach (int db in new[] { -60, -40, -20, -12, -6, 0 })
        {
            int x = bar.X + (int)Math.Round(bar.Width * ToPosition(db));
            int labelWidth = 22;
            x = Math.Clamp(x - labelWidth / 2, 0, Math.Max(0, Width - labelWidth));
            g.DrawString(db == 0 ? "0" : db.ToString(), font, labelBrush, x, bar.Bottom + 2);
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
