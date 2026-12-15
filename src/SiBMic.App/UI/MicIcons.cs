using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SiBMic.App.UI;

/// <summary>
/// Рисует иконки SiB Mic в памяти: серый микрофон для окна и красный/зелёный
/// микрофон для трея. Отдельные файлы и ресурсы не нужны.
/// </summary>
internal static class MicIcons
{
    private const int BackgroundSize = 64;

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public static Bitmap CreateAppBitmap(int size) =>
        Draw(size, Color.FromArgb(0xCC, 0xCC, 0xCC), withBackground: true, strokeWeight: 1f);

    public static Icon CreateAppIcon(int size = BackgroundSize) =>
        ToIcon(CreateAppBitmap(size));

    /// <summary>Значок трея: только микрофон нужного цвета, без фона.</summary>
    public static Icon CreateTrayIcon(Color color) =>
        ToIcon(Draw(32, color, withBackground: false, strokeWeight: 1.15f));

    private static Icon ToIcon(Bitmap bitmap)
    {
        using (bitmap)
        {
            IntPtr handle = bitmap.GetHicon();
            try
            {
                using Icon temporary = Icon.FromHandle(handle);
                return (Icon)temporary.Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }
    }

    private static Bitmap Draw(int size, Color color, bool withBackground, float strokeWeight)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.Clear(Color.Transparent);

        float s = size;

        if (withBackground)
        {
            var backgroundRect = new RectangleF(0.5f, 0.5f, s - 1f, s - 1f);
            using (GraphicsPath background = CardPanel.CreateRoundedRect(backgroundRect, 0.22f * s))
            using (var brush = new SolidBrush(Theme.Surface))
            {
                graphics.FillPath(brush, background);
            }

            if (size >= 24)
            {
                using GraphicsPath background = CardPanel.CreateRoundedRect(backgroundRect, 0.22f * s);
                using var border = new Pen(Theme.Border, Math.Max(1f, 0.012f * s));
                graphics.DrawPath(border, background);
            }
        }

        var capsuleRect = new RectangleF(0.355f * s, 0.195f * s, 0.29f * s, 0.40f * s);
        using (GraphicsPath capsule = CardPanel.CreateRoundedRect(capsuleRect, 0.145f * s))
        using (var brush = new SolidBrush(color))
        {
            graphics.FillPath(brush, capsule);
        }

        using var pen = new Pen(color, Math.Max(1.5f, 0.072f * s * strokeWeight))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        graphics.DrawArc(pen, 0.265f * s, 0.335f * s, 0.47f * s, 0.36f * s, 0f, 180f);
        graphics.DrawLine(pen, 0.5f * s, 0.685f * s, 0.5f * s, 0.795f * s);
        graphics.DrawLine(pen, 0.385f * s, 0.80f * s, 0.615f * s, 0.80f * s);

        return bitmap;
    }
}
