using SiBMic.App.Logging;
using SiBMic.Core.Logging;

namespace SiBMic.App.UI;

/// <summary>Отдельное окно журнала: не занимает место в главном окне.</summary>
public sealed class LogForm : Form
{
    private readonly LogStore _log;
    private readonly RichTextBox _box;

    public LogForm(LogStore log)
    {
        _log = log;

        Text = "Журнал SiB Mic";
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(780, 470);
        MinimumSize = new Size(560, 320);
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
            RowCount = 2,
            Padding = new Padding(14, 14, 14, 12),
            BackColor = Theme.Background
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var frame = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(1),
            BackColor = Theme.Border,
            Margin = new Padding(0, 0, 0, 10)
        };

        _box = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Surface,
            ForeColor = Theme.TextPrimary,
            Font = new Font("Consolas", 9F),
            WordWrap = false,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            DetectUrls = false,
            HideSelection = false,
            Margin = new Padding(0)
        };
        frame.Controls.Add(_box);

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0),
            BackColor = Theme.Background
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148f));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104f));

        var pathLabel = new Label
        {
            Text = _log.LogFilePath is null ? "Файловый журнал недоступен" : _log.LogFilePath,
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Background,
            Font = new Font("Segoe UI", 8.5F),
            Margin = new Padding(0, 0, 10, 0)
        };

        var save = new RoundedButton
        {
            Text = "Сохранить",
            Kind = ButtonKind.Secondary,
            Height = 30,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 8, 0)
        };
        save.Click += (_, _) => SaveLogs();

        var clear = new RoundedButton
        {
            Text = "Очистить",
            Kind = ButtonKind.Secondary,
            Height = 30,
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };
        clear.Click += (_, _) => _box.Clear();

        bottom.Controls.Add(pathLabel, 0, 0);
        bottom.Controls.Add(save, 1, 0);
        bottom.Controls.Add(clear, 2, 0);

        root.Controls.Add(frame, 0, 0);
        root.Controls.Add(bottom, 0, 1);
        Controls.Add(root);

        foreach (LogEntry entry in _log.GetHistory())
        {
            AppendEntry(entry);
        }
    }

    /// <summary>Добавляет новые строки журнала (вызывается главным окном).</summary>
    public void Append(IEnumerable<LogEntry> entries)
    {
        bool appended = false;
        foreach (LogEntry entry in entries)
        {
            AppendEntry(entry);
            appended = true;
        }

        if (appended)
        {
            _box.SelectionStart = _box.TextLength;
            _box.ScrollToCaret();
        }
    }

    private void AppendEntry(LogEntry entry)
    {
        _box.SelectionStart = _box.TextLength;
        _box.SelectionLength = 0;
        _box.SelectionColor = entry.Level switch
        {
            LogLevel.Error => Theme.Red,
            LogLevel.Warning => Theme.Yellow,
            LogLevel.Debug => Theme.TextMuted,
            _ => Theme.TextPrimary
        };

        string prefix = entry.Level switch
        {
            LogLevel.Error => "ОШИБКА",
            LogLevel.Warning => "ВНИМАНИЕ",
            LogLevel.Debug => "DEBUG",
            _ => "ИНФО"
        };

        _box.AppendText(
            $"{entry.TimestampUtc.ToLocalTime():HH:mm:ss}  {prefix,-8}  {entry.Message}{Environment.NewLine}");
    }

    private void SaveLogs()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Сохранить журнал SiB Mic",
            Filter = "Текстовый файл (*.txt)|*.txt|Все файлы (*.*)|*.*",
            FileName = $"sibmic-log-{DateTime.Now:yyyyMMdd-HHmm}.txt"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (_log.SaveHistory(dialog.FileName))
        {
            _log.Info("Журнал сохранён: " + dialog.FileName);
        }
        else
        {
            MessageBox.Show(this, "Не удалось сохранить журнал.", "SiB Mic",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
}
