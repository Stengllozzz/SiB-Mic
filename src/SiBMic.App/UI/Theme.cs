using System.Runtime.InteropServices;

namespace SiBMic.App.UI;

/// <summary>Тёмная палитра приложения (как в Android-версии) и общие помощники оформления.</summary>
internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(0x1E, 0x1E, 0x1E);
    public static readonly Color Surface = Color.FromArgb(0x2D, 0x2D, 0x2D);
    public static readonly Color SurfaceElevated = Color.FromArgb(0x3A, 0x3A, 0x3A);
    public static readonly Color Border = Color.FromArgb(0x3D, 0x3D, 0x3D);
    public static readonly Color TextPrimary = Color.FromArgb(0xCC, 0xCC, 0xCC);
    public static readonly Color TextSecondary = Color.FromArgb(0x8F, 0x8F, 0x8F);
    public static readonly Color TextMuted = Color.FromArgb(0x6B, 0x6B, 0x6B);

    public static readonly Color Accent = Color.FromArgb(0x4A, 0x6A, 0x8A);
    public static readonly Color AccentHover = Color.FromArgb(0x5A, 0x7C, 0x9E);
    public static readonly Color AccentPressed = Color.FromArgb(0x3D, 0x5A, 0x76);
    public static readonly Color AccentText = Color.FromArgb(0x6E, 0x8F, 0xAE);

    public static readonly Color StopRed = Color.FromArgb(0x7A, 0x4A, 0x4A);
    public static readonly Color StopRedHover = Color.FromArgb(0x8C, 0x57, 0x57);
    public static readonly Color StopRedPressed = Color.FromArgb(0x69, 0x40, 0x40);

    public static readonly Color Green = Color.FromArgb(0x6F, 0xBF, 0x73);
    public static readonly Color Yellow = Color.FromArgb(0xC9, 0xA2, 0x27);
    public static readonly Color Red = Color.FromArgb(0xCF, 0x6B, 0x6B);
    public static readonly Color TrayRed = Color.FromArgb(0xE7, 0x4C, 0x4C);
    public static readonly Color TrayGreen = Color.FromArgb(0x4C, 0xD9, 0x64);

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Включает тёмную строку заголовка окна в Windows 10/11.</summary>
    public static void ApplyDarkTitleBar(Form form)
    {
        try
        {
            int enabled = 1;
            DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
            DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkModeBefore20H1, ref enabled, sizeof(int));
        }
        catch
        {
            // На старых системах просто останется светлый заголовок.
        }
    }

    /// <summary>Тёмное меню трея со светлым текстом и акцентной галочкой.</summary>
    public static ContextMenuStrip CreateDarkMenu()
    {
        return new ContextMenuStrip
        {
            BackColor = Surface,
            ForeColor = TextPrimary,
            Renderer = new DarkMenuRenderer(),
            ShowCheckMargin = true,
            ShowImageMargin = false
        };
    }

    public static ToolStripMenuItem CreateMenuItem(string text, EventHandler? onClick = null)
    {
        var item = new ToolStripMenuItem(text)
        {
            ForeColor = TextPrimary,
            BackColor = Surface
        };
        if (onClick is not null)
        {
            item.Click += onClick;
        }

        return item;
    }

    public static Label MakeLabel(string text, Color color, float size = 9F, bool bold = false)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = color,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            Margin = new Padding(0)
        };
    }

    public static TextBox MakeTextBox()
    {
        return new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = SurfaceElevated,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 9.5F),
            Margin = new Padding(0)
        };
    }

    public static NumericUpDown MakeNumericUpDown(decimal minimum, decimal maximum, decimal value, decimal increment = 1)
    {
        return new NumericUpDown
        {
            Minimum = minimum,
            Maximum = maximum,
            Value = value,
            Increment = increment,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = SurfaceElevated,
            ForeColor = TextPrimary,
            TextAlign = HorizontalAlignment.Right,
            Margin = new Padding(0)
        };
    }

    public static CheckBox MakeCheckBox(string text)
    {
        return new DarkCheckBox
        {
            Text = text
        };
    }

    public static LinkLabel MakeLink(string text, LinkLabelLinkClickedEventHandler onClick)
    {
        var link = new LinkLabel
        {
            Text = text,
            AutoSize = true,
            BackColor = Color.Transparent,
            LinkColor = AccentText,
            ActiveLinkColor = TextPrimary,
            VisitedLinkColor = AccentText,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Font = new Font("Segoe UI", 9F),
            Margin = new Padding(0)
        };
        link.LinkClicked += onClick;
        return link;
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer()
            : base(new DarkMenuColorTable())
        {
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle bounds = e.ImageRectangle;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                bounds = new Rectangle(3, 2, 16, 16);
            }

            using var brush = new SolidBrush(Accent);
            e.Graphics.FillRectangle(brush, bounds);

            using var font = new Font("Segoe UI Symbol", 8.5F, FontStyle.Bold);
            TextRenderer.DrawText(
                e.Graphics,
                "✓",
                font,
                bounds,
                Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    private sealed class DarkMenuColorTable : ProfessionalColorTable
    {
        public override Color MenuBorder => Border;
        public override Color ToolStripDropDownBackground => Surface;
        public override Color ToolStripBorder => Border;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color MenuItemBorder => SurfaceElevated;
        public override Color MenuItemSelected => SurfaceElevated;
        public override Color MenuItemSelectedGradientBegin => SurfaceElevated;
        public override Color MenuItemSelectedGradientEnd => SurfaceElevated;
        public override Color MenuItemPressedGradientBegin => SurfaceElevated;
        public override Color MenuItemPressedGradientMiddle => SurfaceElevated;
        public override Color MenuItemPressedGradientEnd => SurfaceElevated;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Border;
        public override Color CheckBackground => Surface;
        public override Color CheckSelectedBackground => SurfaceElevated;
        public override Color CheckPressedBackground => SurfaceElevated;
    }
}
