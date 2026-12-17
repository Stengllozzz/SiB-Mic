using System.Diagnostics;
using SiBMic.App.Localization;

namespace SiBMic.App.UI;

/// <summary>Окно параметров: язык, порт, частота, буфер и ссылка на автора.</summary>
public sealed class SettingsForm : Form
{
    private const string RepositoryUrl = "https://github.com/Stengllozzz/SiB-Mic";

    private readonly NumericUpDown _portBox;
    private readonly DarkComboBox _rateBox;
    private readonly NumericUpDown _bufferBox;
    private readonly DarkComboBox _languageBox;
    private readonly Label _hint;
    private readonly LinkLabel _authorLink;
    private readonly bool _networkLocked;

    public SettingsForm(
        int port,
        int sampleRate,
        int bufferMilliseconds,
        string language,
        bool networkLocked)
    {
        _networkLocked = networkLocked;

        Text = L.Get("Settings.Title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(430, 404);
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
            RowCount = 5,
            Padding = new Padding(18, 16, 18, 14),
            BackColor = Theme.Background
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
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
            RowCount = 4,
            Margin = new Padding(0),
            BackColor = Theme.Background
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize, 0f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _portBox = Theme.MakeNumericUpDown(1024, 65535, Math.Clamp(port, 1024, 65535));
        _portBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _portBox.Height = 28;
        _portBox.Enabled = !_networkLocked;

        _rateBox = new DarkComboBox
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Enabled = !_networkLocked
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
        _bufferBox.Enabled = !_networkLocked;

        _languageBox = new DarkComboBox
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            DropDownWidth = 180
        };
        _languageBox.Items.AddRange(new object[] { "Русский", "English" });
        _languageBox.SelectedIndex = string.Equals(language, "ru", StringComparison.OrdinalIgnoreCase) ? 0 : 1;

        AddRow(grid, 0, "Settings.Port", _portBox);
        AddRow(grid, 1, "Settings.Rate", _rateBox);
        AddRow(grid, 2, "Settings.Buffer", _bufferBox);
        AddRow(grid, 3, "Settings.Language", _languageBox);

        _hint = new Label
        {
            Text = _networkLocked ? L.Get("Settings.LockedHint") : L.Get("Settings.Hint"),
            AutoSize = true,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.Background,
            Font = new Font("Segoe UI", 8.5F),
            Margin = new Padding(0, 10, 0, 0)
        };

        _authorLink = Theme.MakeLink(L.Get("About.Author"), (_, _) => OpenRepository());
        _authorLink.Tag = "About.Author";
        _authorLink.Margin = new Padding(0, 12, 0, 0);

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
            Text = L.Get("Settings.Save"),
            Tag = "Settings.Save",
            Kind = ButtonKind.Primary,
            Width = 118,
            Height = 34,
            DialogResult = DialogResult.OK,
            Margin = new Padding(8, 0, 0, 0)
        };

        var cancel = new RoundedButton
        {
            Text = L.Get("Settings.Cancel"),
            Tag = "Settings.Cancel",
            Kind = ButtonKind.Secondary,
            Width = 96,
            Height = 34,
            DialogResult = DialogResult.Cancel
        };

        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);

        root.Controls.Add(grid, 0, 0);
        root.Controls.Add(_hint, 0, 1);
        root.Controls.Add(_authorLink, 0, 2);
        root.Controls.Add(new Panel { BackColor = Theme.Background, Dock = DockStyle.Fill }, 0, 3);
        root.Controls.Add(buttons, 0, 4);

        Controls.Add(root);

        AcceptButton = save;
        CancelButton = cancel;

        // Подписываемся после выбора текущего языка, чтобы не вызвать событие при открытии.
        _languageBox.SelectedIndexChanged += (_, _) =>
        {
            L.SetLanguage(Language);
            ApplyLocalization();
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public int Port => (int)_portBox.Value;

    public int SampleRate => int.TryParse(_rateBox.Text, out int rate) ? rate : 48000;

    public int BufferMilliseconds => (int)_bufferBox.Value;

    public string Language => _languageBox.SelectedIndex == 0 ? "ru" : "en";

    public event EventHandler? LanguageChanged;

    /// <summary>Обновляет тексты открытого окна после смены языка.</summary>
    private void ApplyLocalization()
    {
        Text = L.Get("Settings.Title");
        L.Apply(this);
        _hint.Text = _networkLocked ? L.Get("Settings.LockedHint") : L.Get("Settings.Hint");
    }

    private static void OpenRepository()
    {
        try
        {
            Process.Start(new ProcessStartInfo(RepositoryUrl) { UseShellExecute = true });
        }
        catch
        {
            // Если браузер не открылся, диалог просто остаётся на экране.
        }
    }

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

    private static void AddRow(TableLayoutPanel grid, int row, string labelKey, Control control)
    {
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var text = Theme.MakeLabel(L.Get(labelKey), Theme.TextSecondary, 9.5F);
        text.Tag = labelKey;
        text.Anchor = AnchorStyles.Left;
        text.Margin = new Padding(0, 0, 14, 8);

        control.Margin = new Padding(0, 0, 0, 8);

        grid.Controls.Add(text, 0, row);
        grid.Controls.Add(control, 1, row);
    }
}
