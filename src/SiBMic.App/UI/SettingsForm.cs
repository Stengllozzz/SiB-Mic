namespace SiBMic.App.UI;

/// <summary>Небольшое окно дополнительных параметров: порт, частота и буфер.</summary>
public sealed class SettingsForm : Form
{
    private readonly NumericUpDown _portBox;
    private readonly DarkComboBox _rateBox;
    private readonly NumericUpDown _bufferBox;

    public SettingsForm(int port, int sampleRate, int bufferMilliseconds)
    {
        Text = "Настройки";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(390, 306);
        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Icon = MicIcons.CreateAppIcon(32);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(18, 16, 18, 14),
            BackColor = Theme.Background
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 3,
            Margin = new Padding(0),
            BackColor = Theme.Background
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize, 0f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _portBox = Theme.MakeNumericUpDown(1024, 65535, Math.Clamp(port, 1024, 65535));
        _portBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _portBox.Height = 28;

        _rateBox = new DarkComboBox
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right
        };
        _rateBox.Items.AddRange(new object[] { "48000", "44100", "16000" });
        _rateBox.SelectedItem = sampleRate.ToString();
        if (_rateBox.SelectedIndex < 0)
        {
            _rateBox.SelectedIndex = 0;
        }

        _bufferBox = Theme.MakeNumericUpDown(20, 1000, Math.Clamp(bufferMilliseconds, 20, 1000), 10);
        _bufferBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _bufferBox.Height = 28;

        AddRow(grid, 0, "Порт UDP/TCP:", _portBox);
        AddRow(grid, 1, "Частота, Гц:", _rateBox);
        AddRow(grid, 2, "Буфер, мс:", _bufferBox);

        var hint = new Label
        {
            Text = "Буфер больше — стабильнее звук, но выше задержка.\n" +
                   "Порт должен совпадать с портом в приложении на телефоне.",
            AutoSize = true,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.Background,
            Font = new Font("Segoe UI", 8.5F),
            Margin = new Padding(0, 10, 0, 0)
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            Margin = new Padding(0, 12, 0, 0),
            BackColor = Theme.Background
        };

        var save = new RoundedButton
        {
            Text = "Сохранить",
            Kind = ButtonKind.Primary,
            Width = 118,
            Height = 34,
            DialogResult = DialogResult.OK,
            Margin = new Padding(8, 0, 0, 0)
        };

        var cancel = new RoundedButton
        {
            Text = "Отмена",
            Kind = ButtonKind.Secondary,
            Width = 96,
            Height = 34,
            DialogResult = DialogResult.Cancel
        };

        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);

        root.Controls.Add(grid, 0, 0);
        root.Controls.Add(hint, 0, 1);
        root.Controls.Add(new Panel { BackColor = Theme.Background, Dock = DockStyle.Fill }, 0, 2);
        root.Controls.Add(buttons, 0, 3);

        Controls.Add(root);

        AcceptButton = save;
        CancelButton = cancel;
    }

    public int Port => (int)_portBox.Value;

    public int SampleRate => int.TryParse(_rateBox.Text, out int rate) ? rate : 48000;

    public int BufferMilliseconds => (int)_bufferBox.Value;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Theme.ApplyDarkTitleBar(this);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyDarkTitleBar(this);
    }

    private static void AddRow(TableLayoutPanel grid, int row, string label, Control control)
    {
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var text = Theme.MakeLabel(label, Theme.TextSecondary, 9.5F);
        text.Anchor = AnchorStyles.Left;
        text.Margin = new Padding(0, 0, 14, 8);

        control.Margin = new Padding(0, 0, 0, 8);

        grid.Controls.Add(text, 0, row);
        grid.Controls.Add(control, 1, row);
    }
}
