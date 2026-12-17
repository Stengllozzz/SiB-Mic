using System.ComponentModel;
using System.Drawing.Drawing2D;
using SiBMic.App.Localization;
using SiBMic.Core.Audio;

namespace SiBMic.App.UI;

/// <summary>Карточка тёмной темы: скруглённый фон и сетка внутри.</summary>
public sealed class CardPanel : TableLayoutPanel
{
    private int _cornerRadius = 12;

    public CardPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        BackColor = Theme.Surface;
        Padding = new Padding(14, 12, 14, 12);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = new Padding(0);
    }

    [DefaultValue(12)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            _cornerRadius = Math.Max(0, value);
            Invalidate();
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Background);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new RectangleF(0, 0, Width - 1, Height - 1);
        using GraphicsPath path = CreateRoundedRect(rect, CornerRadius);
        using var fill = new SolidBrush(BackColor);
        e.Graphics.FillPath(fill, path);

        using var border = new Pen(Theme.Border);
        e.Graphics.DrawPath(border, path);
    }

    /// <summary>Скруглённый прямоугольник; используется также кнопками и панелями.</summary>
    public static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();

        if (radius <= 0.5f || rect.Width <= 0 || rect.Height <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        float diameter = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>Вид кнопки: основная, второстепенная или «отключить».</summary>
public enum ButtonKind
{
    Primary,
    Secondary,
    Danger
}

/// <summary>Кнопка со скруглёнными углами и собственной отрисовкой.</summary>
public sealed class RoundedButton : Button
{
    private bool _hover;
    private bool _pressed;
    private int _cornerRadius = 8;

    public RoundedButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        ForeColor = Color.White;
        Cursor = Cursors.Hand;
        Margin = new Padding(0);
    }

    [DefaultValue(ButtonKind.Primary)]
    public ButtonKind Kind { get; set; } = ButtonKind.Primary;

    [DefaultValue(8)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            _cornerRadius = Math.Max(0, value);
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Background);

        Color fill;
        Color text;

        if (!Enabled)
        {
            fill = Theme.SurfaceElevated;
            text = Theme.TextMuted;
        }
        else
        {
            switch (Kind)
            {
                case ButtonKind.Secondary:
                    fill = _pressed ? Theme.Surface : _hover ? Theme.Border : Theme.SurfaceElevated;
                    text = Theme.TextPrimary;
                    break;

                case ButtonKind.Danger:
                    fill = _pressed ? Theme.StopRedPressed : _hover ? Theme.StopRedHover : Theme.StopRed;
                    text = Color.White;
                    break;

                default:
                    fill = _pressed ? Theme.AccentPressed : _hover ? Theme.AccentHover : Theme.Accent;
                    text = Color.White;
                    break;
            }
        }

        var rect = new RectangleF(0, 0, Width - 1, Height - 1);
        using GraphicsPath path = CardPanel.CreateRoundedRect(rect, CornerRadius);
        using var brush = new SolidBrush(fill);
        e.Graphics.FillPath(brush, path);

        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            Rectangle.Round(rect),
            text,
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix);
    }
}

/// <summary>Переключатель «Wi-Fi | USB» в стиле сегментированного контроля.</summary>
public sealed class SegmentedControl : Control
{
    private readonly string[] _items;
    private int _selectedIndex;
    private int _hoverIndex = -1;

    public SegmentedControl(params string[] items)
    {
        _items = items.Length > 0 ? items : throw new ArgumentException("Нужен хотя бы один сегмент.", nameof(items));

        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        Height = 38;
        Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        ForeColor = Theme.TextSecondary;
        BackColor = Theme.Background;
        Cursor = Cursors.Hand;
        TabStop = false;
        Margin = new Padding(0);
    }

    public event EventHandler? SelectedIndexChanged;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = Math.Clamp(value, 0, _items.Length - 1);
            if (_selectedIndex == clamped)
            {
                return;
            }

            _selectedIndex = clamped;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = HitTest(e.X);
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverIndex = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled)
        {
            int index = HitTest(e.X);
            if (index >= 0)
            {
                SelectedIndex = index;
            }
        }

        base.OnMouseDown(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Background);

        var outer = new RectangleF(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = CardPanel.CreateRoundedRect(outer, 10))
        using (var fill = new SolidBrush(Theme.Surface))
        {
            e.Graphics.FillPath(fill, path);
        }

        using (GraphicsPath path = CardPanel.CreateRoundedRect(outer, 10))
        using (var border = new Pen(Theme.Border))
        {
            e.Graphics.DrawPath(border, path);
        }

        const float inset = 3f;
        float segmentWidth = (Width - inset * 2) / _items.Length;

        for (int i = 0; i < _items.Length; i++)
        {
            var segment = new RectangleF(inset + i * segmentWidth, inset, segmentWidth, Height - inset * 2);
            bool selected = i == _selectedIndex;

            if (selected)
            {
                using GraphicsPath path = CardPanel.CreateRoundedRect(segment, 8);
                using var brush = new SolidBrush(Enabled ? Theme.Accent : Theme.SurfaceElevated);
                e.Graphics.FillPath(brush, path);
            }
            else if (Enabled && i == _hoverIndex)
            {
                using GraphicsPath path = CardPanel.CreateRoundedRect(segment, 8);
                using var brush = new SolidBrush(Theme.SurfaceElevated);
                e.Graphics.FillPath(brush, path);
            }

            Color textColor = !Enabled
                ? Theme.TextMuted
                : selected
                    ? Color.White
                    : Theme.TextSecondary;

            TextRenderer.DrawText(
                e.Graphics,
                _items[i],
                Font,
                Rectangle.Round(segment),
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    private int HitTest(int x)
    {
        if (_items.Length == 0 || Width <= 0 || x < 0 || x >= Width)
        {
            return -1;
        }

        const float inset = 3f;
        float segmentWidth = Math.Max(1f, (Width - inset * 2) / _items.Length);
        int index = (int)((x - inset) / segmentWidth);
        return Math.Clamp(index, 0, _items.Length - 1);
    }
}

/// <summary>Выпадающий список с тёмными пунктами.</summary>
public sealed class DarkComboBox : ComboBox
{
    public DarkComboBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.SurfaceElevated;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9F);
        ItemHeight = 22;
        DropDownWidth = 420;
        Margin = new Padding(0);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count)
        {
            return;
        }

        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color background = selected ? Theme.Accent : Theme.SurfaceElevated;
        Color foreground = selected ? Color.White : Theme.TextPrimary;

        using (var brush = new SolidBrush(background))
        {
            e.Graphics.FillRectangle(brush, e.Bounds);
        }

        string text = GetItemText(Items[e.Index]) ?? string.Empty;
        var textBounds = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            text,
            Font,
            textBounds,
            foreground,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Флажок в тёмной теме: собственная отрисовка, чтобы не зависеть от системных цветов.</summary>
public sealed class DarkCheckBox : CheckBox
{
    public DarkCheckBox()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        AutoSize = true;
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9.5F);
        Cursor = Cursors.Hand;
        Margin = new Padding(0);

        CheckedChanged += (_, _) => Invalidate();
        EnabledChanged += (_, _) => Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Size textSize = TextRenderer.MeasureText(Text, Font);
        return new Size(Text.Length == 0 ? 18 : 18 + 8 + textSize.Width + 2, Math.Max(22, textSize.Height));
    }

    protected override bool ShowFocusCues => false;

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Background);

        const int boxSize = 16;
        int boxY = Math.Max(0, (Height - boxSize) / 2);
        var box = new Rectangle(1, boxY, boxSize, boxSize);

        using (GraphicsPath path = CardPanel.CreateRoundedRect(box, 4))
        using (var fill = new SolidBrush(
            Checked
                ? (Enabled ? Theme.Accent : Theme.SurfaceElevated)
                : Theme.SurfaceElevated))
        {
            g.FillPath(fill, path);
        }

        if (!Checked)
        {
            using GraphicsPath path = CardPanel.CreateRoundedRect(box, 4);
            using var border = new Pen(Theme.Border, 1.2f);
            g.DrawPath(border, path);
        }

        if (Checked)
        {
            using var pen = new Pen(Enabled ? Color.White : Theme.TextMuted, 1.8f)
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round,
                LineJoin = System.Drawing.Drawing2D.LineJoin.Round
            };
            g.DrawLines(pen, new[]
            {
                new PointF(box.Left + 3.6f, box.Top + 8.2f),
                new PointF(box.Left + 6.8f, box.Top + 11.4f),
                new PointF(box.Left + 12.4f, box.Top + 4.8f)
            });
        }

        if (Text.Length > 0)
        {
            var textBounds = new Rectangle(box.Right + 8, 0, Math.Max(0, Width - box.Right - 8), Height);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textBounds,
                Enabled ? Theme.TextPrimary : Theme.TextMuted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>
/// Тёмный выбор устройства вывода: кнопка с текущим названием и собственное меню
/// со списком устройств (вместо системного ComboBox со светлой стрелкой).
/// </summary>
public sealed class DeviceSelector : Control
{
    private readonly List<AudioDeviceInfo> _devices = new();
    private int _selectedIndex = -1;
    private bool _hover;
    private bool _pressed;

    public DeviceSelector()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        Height = 30;
        BackColor = Theme.SurfaceElevated;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9F);
        Cursor = Cursors.Hand;
        TabStop = true;
        Margin = new Padding(0);
    }

    public event EventHandler? SelectedIndexChanged;

    public AudioDeviceInfo? SelectedDevice =>
        _selectedIndex >= 0 && _selectedIndex < _devices.Count ? _devices[_selectedIndex] : null;

    /// <summary>Заполняет список и выбирает нужное устройство: сохранённое, VB-CABLE или первое.</summary>
    public void SetDevices(IReadOnlyList<AudioDeviceInfo> devices, string? preferredId)
    {
        _devices.Clear();
        _devices.AddRange(devices);

        int index = -1;
        if (!string.IsNullOrWhiteSpace(preferredId))
        {
            index = _devices.FindIndex(d => string.Equals(d.Id, preferredId, StringComparison.Ordinal));
        }

        if (index < 0)
        {
            index = _devices.FindIndex(d => d.IsVirtualCable);
        }

        if (index < 0 && _devices.Count > 0)
        {
            index = 0;
        }

        _selectedIndex = index;
        Invalidate();
        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled)
        {
            _pressed = true;
            Invalidate();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool wasPressed = _pressed;
        _pressed = false;
        Invalidate();

        if (wasPressed && Enabled && e.Button == MouseButtons.Left)
        {
            ShowMenu();
        }

        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down))
        {
            e.Handled = true;
            ShowMenu();
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);

        var rect = new RectangleF(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = CardPanel.CreateRoundedRect(rect, 8))
        using (var fill = new SolidBrush(!Enabled ? Theme.Surface : _pressed ? Theme.Surface : _hover ? Theme.Border : Theme.SurfaceElevated))
        {
            g.FillPath(fill, path);
        }

        if (Focused && Enabled)
        {
            using GraphicsPath path = CardPanel.CreateRoundedRect(rect, 8);
            using var pen = new Pen(Theme.Accent, 1.4f);
            g.DrawPath(pen, path);
        }

        string text = SelectedDevice?.Name ?? L.Get("Ui.NoPlaybackDevices");
        Color textColor = Enabled ? (SelectedDevice is null ? Theme.TextMuted : Theme.TextPrimary) : Theme.TextMuted;

        var chevronBounds = new Rectangle(Width - 26, 0, 20, Height);
        TextRenderer.DrawText(
            g,
            "▾",
            Font,
            chevronBounds,
            Enabled ? Theme.TextSecondary : Theme.TextMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var textBounds = new Rectangle(10, 0, Math.Max(0, Width - 38), Height);
        TextRenderer.DrawText(
            g,
            text,
            Font,
            textBounds,
            textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void ShowMenu()
    {
        if (_devices.Count == 0)
        {
            return;
        }

        ContextMenuStrip menu = Theme.CreateDarkMenu();
        menu.MaximumSize = new Size(Math.Max(420, Width), 480);

        for (int i = 0; i < _devices.Count; i++)
        {
            int index = i;
            ToolStripMenuItem item = Theme.CreateMenuItem(_devices[i].Name, (_, _) => SelectIndex(index));
            item.Checked = index == _selectedIndex;
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(this, new Point(0, Height + 2));
    }

    private void SelectIndex(int index)
    {
        if (index < 0 || index >= _devices.Count || index == _selectedIndex)
        {
            return;
        }

        _selectedIndex = index;
        Invalidate();
        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }
}
