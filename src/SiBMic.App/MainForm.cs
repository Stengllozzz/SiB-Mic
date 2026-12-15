using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using SiBMic.App.Logging;
using SiBMic.App.UI;
using SiBMic.Core.Audio;
using SiBMic.Core.Engine;
using SiBMic.Core.Logging;
using SiBMic.Core.Networking;
using SiBMic.Core.Settings;

namespace SiBMic.App;

public sealed class MainForm : Form
{
    private const string VbCableUrl = "https://vb-audio.com/Cable/";

    private readonly SettingsStore _settingsStore;
    private readonly LogStore _log;
    private readonly ConcurrentQueue<Action> _uiActions = new();
    private readonly ToolTip _statusToolTip = new();

    private AppSettings _settings;
    private ReceiverEngine? _engine;
    private System.Windows.Forms.Timer? _uiTimer;
    private int _uiTick;
    private int _sessionId;

    private SegmentedControl _transportTabs = null!;
    private CardPanel _wifiCard = null!;
    private CardPanel _usbCard = null!;
    private TableLayoutPanel _ipRow = null!;
    private CheckBox _autoDiscoverBox = null!;
    private TextBox _ipBox = null!;
    private RoundedButton _checkUsbButton = null!;
    private DeviceSelector _deviceBox = null!;
    private RoundedButton _refreshDevicesButton = null!;
    private TableLayoutPanel _buttonRow = null!;
    private RoundedButton _connectButton = null!;
    private RoundedButton _pauseButton = null!;
    private LevelMeterControl _meter = null!;
    private Label _levelLabel = null!;
    private Label _statsLabel = null!;
    private Label _statusLabel = null!;
    private Label _statusDot = null!;
    private Label _statusPill = null!;
    private Label _cableHint = null!;
    private LinkLabel _cableLink = null!;
    private LinkLabel _settingsLink = null!;
    private LogForm? _logForm;

    // USB (ADB)
    private AdbManager? _adb;
    private int? _usbForwardPort;
    private bool _usbBusy;

    // Трей и полное завершение
    private NotifyIcon? _trayIcon;
    private ToolStripMenuItem? _trayAutostartItem;
    private Icon? _trayRed;
    private Icon? _trayGreen;
    private Icon? _appIcon;
    private bool _trayConnected;
    private bool _reallyExit;
    private bool _exitRequested;
    private bool _trayHintShown;
    private bool _updatingAutostart;

    public MainForm()
    {
        _settingsStore = SettingsStore.CreateDefault();
        _log = new LogStore();
        _settings = _settingsStore.Load(_log);

        InitializeUi();
        ApplySettingsToUi();
        RefreshDevices(logWarning: true);
        InitializeTray();

        _uiTimer = new System.Windows.Forms.Timer { Interval = 50 };
        _uiTimer.Tick += (_, _) => OnUiTick();
        _uiTimer.Start();

        _log.Info($"SiB-Mic {Application.ProductVersion} запущен.");
        _log.Info($"Настройки: {_settingsStore.FilePath}");
        if (_log.LogFilePath is not null)
        {
            _log.Info($"Журнал: {_log.LogFilePath}");
        }
    }

    private void InitializeUi()
    {
        SuspendLayout();

        Text = "SiB-Mic";
        Icon = _appIcon = MicIcons.CreateAppIcon(64);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = true;
        ClientSize = new Size(500, 470);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Location = new Point(0, 0),
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(16, 14, 16, 12),
            Margin = new Padding(0),
            BackColor = Theme.Background
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 468f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // заголовок
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52f));     // Wi-Fi / USB
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 88f));     // карточка подключения
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // аудиовыход
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // кнопки и уровень
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // нижние ссылки

        root.Controls.Add(BuildHeader(), 0, 0);
        root.Controls.Add(BuildTransportTabs(), 0, 1);
        root.Controls.Add(BuildTransportHost(), 0, 2);
        root.Controls.Add(BuildAudioCard(), 0, 3);
        root.Controls.Add(BuildActionArea(), 0, 4);
        root.Controls.Add(BuildFooter(), 0, 5);

        Controls.Add(root);
        ResumeLayout(performLayout: true);
    }

    private Control BuildHeader()
    {
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 2),
            BackColor = Theme.Background
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var left = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0),
            BackColor = Theme.Background
        };

        var iconBox = new PictureBox
        {
            Image = MicIcons.CreateAppBitmap(40),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(38, 38),
            Margin = new Padding(0, 0, 11, 0),
            BackColor = Theme.Background
        };

        var titles = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            BackColor = Theme.Background
        };

        var title = Theme.MakeLabel("SiB-Mic", Theme.TextPrimary, 14F, bold: true);
        title.Margin = new Padding(0, 0, 0, 1);

        var subtitle = Theme.MakeLabel("Микрофон для ПК", Theme.TextSecondary, 8.5F);
        subtitle.Margin = new Padding(0, 0, 0, 0);

        titles.Controls.Add(title, 0, 0);
        titles.Controls.Add(subtitle, 0, 1);
        left.Controls.Add(iconBox);
        left.Controls.Add(titles);

        var status = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0),
            BackColor = Theme.Background
        };

        _statusDot = new Label
        {
            Text = "●",
            AutoSize = true,
            Font = new Font("Segoe UI", 12F),
            ForeColor = Theme.Red,
            BackColor = Theme.Background,
            Margin = new Padding(0, 0, 4, 0)
        };

        _statusPill = new Label
        {
            Text = "Отключено",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Theme.Red,
            BackColor = Theme.Background,
            Margin = new Padding(0, 6, 0, 0)
        };

        status.Controls.Add(_statusDot);
        status.Controls.Add(_statusPill);

        header.Controls.Add(left, 0, 0);
        header.Controls.Add(status, 1, 0);
        return header;
    }

    private Control BuildTransportTabs()
    {
        _transportTabs = new SegmentedControl("Wi-Fi", "USB")
        {
            Dock = DockStyle.Fill,
            Height = 34,
            Margin = new Padding(0, 10, 0, 8)
        };
        _transportTabs.SelectedIndexChanged += (_, _) => UpdateTransportUi();
        return _transportTabs;
    }

    private Control BuildTransportHost()
    {
        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            Margin = new Padding(0),
            BackColor = Theme.Background
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _wifiCard = BuildWifiCard();
        _usbCard = BuildUsbCard();
        host.Controls.Add(_wifiCard, 0, 0);
        host.Controls.Add(_usbCard, 0, 0);
        return host;
    }

    private CardPanel BuildWifiCard()
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            ColumnCount = 2,
            RowCount = 3
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _autoDiscoverBox = Theme.MakeCheckBox("Найти телефон автоматически");
        _autoDiscoverBox.Checked = true;
        _autoDiscoverBox.Margin = new Padding(0, 0, 0, 2);
        _autoDiscoverBox.CheckedChanged += (_, _) => UpdateAutoDiscoverUi();
        card.Controls.Add(_autoDiscoverBox, 0, 0);
        card.SetColumnSpan(_autoDiscoverBox, 2);

        _ipRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 8, 0, 0),
            BackColor = Theme.Surface
        };
        _ipRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _ipRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var ipLabel = Theme.MakeLabel("IP телефона:", Theme.TextSecondary);
        ipLabel.Anchor = AnchorStyles.Left;
        ipLabel.Margin = new Padding(0, 0, 10, 0);

        _ipBox = Theme.MakeTextBox();
        _ipBox.Dock = DockStyle.Fill;
        _ipBox.Height = 28;
        _ipBox.PlaceholderText = "192.168.1.100";
        _ipBox.Margin = new Padding(0);
        _ipBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _engine is null && !_usbBusy)
            {
                e.SuppressKeyPress = true;
                Connect();
            }
        };

        _ipRow.Controls.Add(ipLabel, 0, 0);
        _ipRow.Controls.Add(_ipBox, 1, 0);
        card.Controls.Add(_ipRow, 0, 1);
        card.SetColumnSpan(_ipRow, 2);

        var hint = Theme.MakeLabel("ПК и телефон должны быть в одной сети Wi-Fi.", Theme.TextSecondary, 8.5F);
        hint.Margin = new Padding(0, 8, 0, 0);
        card.Controls.Add(hint, 0, 2);
        card.SetColumnSpan(hint, 2);

        return card;
    }

    private CardPanel BuildUsbCard()
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            ColumnCount = 2,
            RowCount = 2
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var hint = Theme.MakeLabel("Включите «Отладка по USB» на телефоне и подключите кабель.", Theme.TextSecondary, 9F);
        card.Controls.Add(hint, 0, 0);
        card.SetColumnSpan(hint, 2);

        var note = Theme.MakeLabel("IP и Wi-Fi не нужны — проброс порта сделает ADB.", Theme.TextMuted, 8.5F);
        note.Anchor = AnchorStyles.Left;
        note.Margin = new Padding(0, 10, 10, 0);

        _checkUsbButton = new RoundedButton
        {
            Text = "Проверить ADB",
            Kind = ButtonKind.Secondary,
            Height = 30,
            Width = 132,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 8, 0, 0)
        };
        _checkUsbButton.Click += (_, _) => CheckUsb();

        card.Controls.Add(note, 0, 1);
        card.Controls.Add(_checkUsbButton, 1, 1);
        return card;
    }

    private CardPanel BuildAudioCard()
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 3,
            Margin = new Padding(0, 10, 0, 0)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var label = Theme.MakeLabel("Устройство вывода", Theme.TextSecondary, 8.5F);
        card.Controls.Add(label, 0, 0);
        card.SetColumnSpan(label, 2);

        _deviceBox = new DeviceSelector
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 8, 0)
        };
        _deviceBox.SelectedIndexChanged += (_, _) => DeviceSelectionChanged();

        _refreshDevicesButton = new RoundedButton
        {
            Text = "↻",
            Kind = ButtonKind.Secondary,
            Width = 38,
            Height = 28,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 6, 0, 0),
            Font = new Font("Segoe UI", 11F, FontStyle.Bold)
        };
        _refreshDevicesButton.Click += (_, _) => RefreshDevices(logWarning: true);

        _cableHint = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 20,
            AutoEllipsis = true,
            ForeColor = Theme.TextSecondary,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8.5F),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 8, 10, 0)
        };

        _cableLink = Theme.MakeLink("Скачать", (_, _) => OpenUrl(VbCableUrl));
        _cableLink.Anchor = AnchorStyles.Right;
        _cableLink.Margin = new Padding(0, 8, 0, 0);

        card.Controls.Add(_deviceBox, 0, 1);
        card.Controls.Add(_refreshDevicesButton, 1, 1);
        card.Controls.Add(_cableHint, 0, 2);
        card.Controls.Add(_cableLink, 1, 2);
        return card;
    }

    private Control BuildActionArea()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 4,
            Margin = new Padding(0, 12, 0, 0),
            BackColor = Theme.Background
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 18f));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

        _buttonRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            BackColor = Theme.Background
        };
        _buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        _buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        _pauseButton = new RoundedButton
        {
            Text = "Пауза",
            Kind = ButtonKind.Secondary,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 6, 0),
            Font = new Font("Segoe UI", 9.5F),
            Visible = false
        };
        _pauseButton.Click += (_, _) => ToggleAudio();

        _connectButton = new RoundedButton
        {
            Text = "Подключиться",
            Kind = ButtonKind.Primary,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold)
        };
        _connectButton.Click += (_, _) =>
        {
            if (_engine is null)
            {
                Connect();
            }
            else
            {
                Disconnect();
            }
        };

        _buttonRow.Controls.Add(_pauseButton, 0, 0);
        _buttonRow.Controls.Add(_connectButton, 1, 0);
        _buttonRow.SetColumnSpan(_connectButton, 2);

        var meterRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 6, 0, 0),
            BackColor = Theme.Background
        };
        meterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        meterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58f));

        _meter = new LevelMeterControl
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 10, 0)
        };

        _levelLabel = new Label
        {
            Text = "—",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.Background,
            Margin = new Padding(0)
        };

        meterRow.Controls.Add(_meter, 0, 0);
        meterRow.Controls.Add(_levelLabel, 1, 0);

        _statsLabel = new Label
        {
            Text = "Пакеты: 0   Потери: 0   Буфер: 0 мс",
            Dock = DockStyle.Fill,
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Background,
            Font = new Font("Segoe UI", 8.5F),
            Margin = new Padding(0, 4, 0, 0)
        };

        _statusLabel = new Label
        {
            Text = "Отключено. Нажмите «Подключиться».",
            Dock = DockStyle.Fill,
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.TopLeft,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.Background,
            Font = new Font("Segoe UI", 8.5F),
            Margin = new Padding(0, 4, 0, 0)
        };

        panel.Controls.Add(_buttonRow, 0, 0);
        panel.Controls.Add(meterRow, 0, 1);
        panel.Controls.Add(_statsLabel, 0, 2);
        panel.Controls.Add(_statusLabel, 0, 3);
        return panel;
    }

    private Control BuildFooter()
    {
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 8, 0, 0),
            BackColor = Theme.Background
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _settingsLink = Theme.MakeLink("Настройки", (_, _) => OpenSettings());

        var logLink = Theme.MakeLink("Журнал", (_, _) => OpenLog());
        logLink.Margin = new Padding(18, 0, 0, 0);

        var hideLink = Theme.MakeLink("Свернуть в трей", (_, _) => HideToTray());
        hideLink.Anchor = AnchorStyles.Right;

        footer.Controls.Add(_settingsLink, 0, 0);
        footer.Controls.Add(logLink, 1, 0);
        footer.Controls.Add(hideLink, 3, 0);
        return footer;
    }

    private void ApplySettingsToUi()
    {
        _ipBox.Text = _settings.PhoneIp;
        _autoDiscoverBox.Checked = _settings.AutoDiscover;
        _transportTabs.SelectedIndex = _settings.Transport == TransportKind.Usb ? 1 : 0;

        UpdateAutoDiscoverUi();
        UpdateTransportUi();
    }

    /// <summary>Автопоиск включён — поле IP не нужно и скрыто.</summary>
    private void UpdateAutoDiscoverUi()
    {
        bool connected = _engine is not null;
        bool usb = _transportTabs.SelectedIndex == 1;
        bool automatic = _autoDiscoverBox.Checked;

        _ipRow.Visible = !usb && !automatic;
        _ipBox.Enabled = !connected && !usb && !automatic;
        _ipBox.PlaceholderText = automatic ? "не требуется" : "192.168.1.100";
    }

    /// <summary>Wi-Fi показывает автопоиск и IP, USB (ADB) — подсказку и проверку.</summary>
    private void UpdateTransportUi()
    {
        bool usb = _transportTabs.SelectedIndex == 1;
        bool connected = _engine is not null;

        _wifiCard.Visible = !usb;
        _usbCard.Visible = usb;
        _transportTabs.Enabled = !connected;
        _checkUsbButton.Enabled = usb && !connected && !_usbBusy;

        UpdateAutoDiscoverUi();

        if (!connected && !_usbBusy)
        {
            SetStatus(
                usb
                    ? "USB: включите «Отладка по USB» и нажмите «Подключиться»."
                    : "Нажмите «Подключиться» — телефон найдётся автоматически.",
                "Отключено",
                Theme.Red,
                Theme.TextSecondary);
        }
    }

    private void RefreshDevices(bool logWarning)
    {
        string? preferredId = _deviceBox.SelectedDevice?.Id ?? _settings.OutputDeviceId;
        IReadOnlyList<AudioDeviceInfo> devices = AudioDeviceEnumerator.GetRenderDevices(_log);

        _deviceBox.SetDevices(devices, preferredId);

        bool hasCable = devices.Any(d => d.IsVirtualCable);
        if (hasCable)
        {
            _cableHint.Text = "VB-CABLE найден — выберите «CABLE Output» в программе.";
            _cableHint.ForeColor = Theme.Green;
            _cableLink.Text = "Справка";
        }
        else
        {
            _cableHint.Text = "VB-CABLE не найден — звук пойдёт в динамики.";
            _cableHint.ForeColor = Theme.Yellow;
            _cableLink.Text = "Скачать";
        }

        _connectButton.Enabled = devices.Count > 0;
        if (devices.Count == 0)
        {
            _log.Error("Не найдено ни одного устройства воспроизведения Windows.");
        }
        else if (!hasCable && logWarning)
        {
            _log.Warn("VB-CABLE не обнаружен. Для виртуального микрофона установите VB-CABLE и перезагрузите ПК.");
        }
    }

    private void DeviceSelectionChanged()
    {
        if (_deviceBox.SelectedDevice is AudioDeviceInfo device)
        {
            _settings.OutputDeviceId = device.Id;
            _settings.OutputDeviceName = device.Name;
        }
    }

    private void Connect()
    {
        if (_engine is not null || _usbBusy)
        {
            return;
        }

        if (_transportTabs.SelectedIndex == 1)
        {
            _ = ConnectUsbAsync();
            return;
        }

        if (!TryBuildOptions(out ReceiverOptions? options, out string error))
        {
            _log.Warn(error);
            MessageBox.Show(this, error, "SiB-Mic", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SaveSettingsFromUi();
        BeginEngine(options!);
    }

    /// <summary>Запуск приёма и аудиовыхода. Общий путь для Wi-Fi и USB (ADB).</summary>
    private void BeginEngine(ReceiverOptions options)
    {
        try
        {
            var engine = new ReceiverEngine(_log);
            int session = ++_sessionId;
            engine.StatusChanged += status => _uiActions.Enqueue(() =>
            {
                if (session == _sessionId)
                {
                    ApplyEngineStatus(status);
                }
            });
            engine.Start(options);
            _engine = engine;

            SetConnectedUi(true);
            _log.Info(
                $"Приём: {DescribeTarget(options)}:{options.Port}, " +
                $"{options.SampleRate} Гц, буфер {options.BufferMilliseconds} мс.");
            UpdateTransportUi();
        }
        catch (Exception ex)
        {
            _log.Error("Не удалось начать приём: " + DescribeException(ex));
            MessageBox.Show(
                this,
                DescribeException(ex),
                "SiB-Mic — ошибка подключения",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private static string DescribeTarget(ReceiverOptions options)
    {
        if (options.UseTcp)
        {
            return "USB (ADB) 127.0.0.1";
        }

        return options.AutoDiscover ? "автопоиск" : options.ExpectedSourceIp ?? "любой IP";
    }

    /// <summary>
    /// USB-режим: adb forward tcp:порт → tcp:порт, затем TCP к 127.0.0.1:порт.
    /// USB-тетеринг и ipconfig не нужны.
    /// </summary>
    private async Task ConnectUsbAsync()
    {
        if (_usbBusy || _engine is not null)
        {
            return;
        }

        _usbBusy = true;
        _connectButton.Enabled = false;
        _connectButton.Text = "Поиск…";
        SetStatus("USB: запуск ADB…", "Поиск", Theme.Yellow);

        try
        {
            _adb ??= new AdbManager(_log);

            if (_adb.FindAdb() is null)
            {
                const string text =
                    "ADB не найден. Переустановите SiB-Mic (ADB входит в установщик) " +
                    "или положите platform-tools\\adb.exe рядом с программой.";
                _log.Error(text);
                MessageBox.Show(this, text, "SiB-Mic — USB", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                SetStatus("USB: ADB не найден.", "Ошибка", Theme.Red);
                return;
            }

            if (!await Task.Run(_adb.StartServer))
            {
                SetStatus("USB: не удалось запустить ADB-сервер. Смотрите журнал.", "Ошибка", Theme.Red);
                return;
            }

            DateTime deadline = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < deadline)
            {
                List<AdbDevice> devices = await Task.Run(_adb.ListDeviceStates);
                if (devices.Any(d => string.Equals(d.State, "device", StringComparison.OrdinalIgnoreCase)))
                {
                    break;
                }

                bool unauthorized = devices.Any(d =>
                    string.Equals(d.State, "unauthorized", StringComparison.OrdinalIgnoreCase));

                SetStatus(
                    unauthorized
                        ? "USB: подтвердите RSA-ключ в диалоге на телефоне."
                        : "USB: телефон не найден. Включите «Отладка по USB» и подключите кабель.",
                    "Ожидание",
                    Theme.Yellow);

                await Task.Delay(2000);
            }

            List<AdbDevice> readyDevices = await Task.Run(_adb.ListDeviceStates);
            AdbDevice readyDevice = readyDevices.FirstOrDefault(d =>
                string.Equals(d.State, "device", StringComparison.OrdinalIgnoreCase));

            if (!string.Equals(readyDevice.State, "device", StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("USB: телефон не найден или доступ не подтверждён.", "Ошибка", Theme.Red);
                return;
            }

            _adb.Serial = readyDevice.Serial;

            int port = _settings.Port;
            if (!await Task.Run(() => _adb.Forward(port)))
            {
                SetStatus("USB: не удалось создать проброс порта. Смотрите журнал.", "Ошибка", Theme.Red);
                return;
            }

            _usbForwardPort = port;

            if (_deviceBox.SelectedDevice is not AudioDeviceInfo device)
            {
                MessageBox.Show(this, "Выберите устройство вывода.", "SiB-Mic",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                RemoveUsbForward();
                return;
            }

            if (!device.IsVirtualCable)
            {
                _log.Warn("Выбрано обычное устройство воспроизведения: звук будет слышен в динамиках, а не в микрофоне.");
            }

            var options = new ReceiverOptions
            {
                Port = port,
                UseTcp = true,
                ExpectedSourceIp = null,
                SampleRate = _settings.SampleRate,
                BufferMilliseconds = _settings.BufferMilliseconds,
                OutputDeviceId = device.Id
            };

            SaveSettingsFromUi();
            BeginEngine(options);
        }
        finally
        {
            _usbBusy = false;
            _connectButton.Enabled = true;
            if (_engine is null)
            {
                _connectButton.Text = "Подключиться";
            }

            UpdateTransportUi();
        }
    }

    /// <summary>Кнопка «Проверить ADB»: запускает adb и печатает список устройств в журнал.</summary>
    private void CheckUsb()
    {
        _adb ??= new AdbManager(_log);
        SetStatus("USB: проверка ADB…", "Проверка", Theme.Yellow);

        _ = Task.Run(() =>
        {
            if (_adb.FindAdb() is null)
            {
                _uiActions.Enqueue(() => SetStatus("USB: ADB не найден.", "Ошибка", Theme.Red));
                return;
            }

            _adb.StartServer();
            _adb.ListDevices();
            _uiActions.Enqueue(() => SetStatus(
                "USB: проверка выполнена, результат в журнале.",
                "Готово",
                Theme.TextSecondary));
        });
    }

    private void SetStatus(string text, string pill, Color color, Color? textColor = null)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = textColor ?? (color == Theme.TextSecondary ? Theme.TextSecondary : color);
        _statusToolTip.SetToolTip(_statusLabel, text);

        _statusDot.ForeColor = color;
        _statusPill.Text = pill;
        _statusPill.ForeColor = color;
    }

    private void RemoveUsbForward()
    {
        if (_usbForwardPort is not int port)
        {
            return;
        }

        _usbForwardPort = null;
        try
        {
            _adb?.RemoveForward(port);
        }
        catch (Exception ex)
        {
            _log.Debug("ADB: ошибка снятия проброса: " + ex.Message);
        }
    }

    private bool TryBuildOptions(out ReceiverOptions? options, out string error)
    {
        options = null;
        error = string.Empty;

        string ip = _ipBox.Text.Trim();
        bool autoDiscover = _autoDiscoverBox.Checked;
        if (!autoDiscover && ip.Length > 0 && ip != "*")
        {
            if (!IPAddress.TryParse(ip, out IPAddress? parsed) ||
                parsed.AddressFamily != AddressFamily.InterNetwork)
            {
                error = "Введите корректный IPv4-адрес телефона, например 192.168.1.50.\n" +
                        "Либо включите «Найти телефон автоматически».";
                return false;
            }
        }

        if (_deviceBox.SelectedDevice is not AudioDeviceInfo device)
        {
            error = "Выберите устройство вывода. Для виртуального микрофона это «CABLE Input (VB-Audio Virtual Cable)».";
            return false;
        }

        if (!device.IsVirtualCable)
        {
            _log.Warn("Выбрано обычное устройство воспроизведения: звук будет слышен в динамиках, а не в микрофоне.");
        }

        options = new ReceiverOptions
        {
            Port = _settings.Port,
            ExpectedSourceIp = autoDiscover || string.IsNullOrWhiteSpace(ip) || ip == "*" ? null : ip,
            AutoDiscover = autoDiscover,
            SampleRate = _settings.SampleRate,
            BufferMilliseconds = _settings.BufferMilliseconds,
            OutputDeviceId = device.Id
        };

        return true;
    }

    private void ToggleAudio()
    {
        if (_engine is null)
        {
            Connect();
            return;
        }

        try
        {
            _engine.SetAudioActive(!_engine.IsAudioActive);
            _pauseButton.Text = _engine.IsAudioActive ? "Пауза" : "Продолжить";
            if (!_engine.IsAudioActive)
            {
                _meter.SetLevel(0f);
                _levelLabel.Text = "—";
            }
        }
        catch (Exception ex)
        {
            _log.Error("Ошибка переключения звука: " + DescribeException(ex));
        }
    }

    private void Disconnect()
    {
        _sessionId++;
        ReceiverEngine? engine = _engine;
        _engine = null;

        if (engine is not null)
        {
            try
            {
                engine.Dispose();
            }
            catch (Exception ex)
            {
                _log.Debug("Ошибка остановки движка: " + ex.Message);
            }
        }

        RemoveUsbForward();
        SetConnectedUi(false);
        _log.Info("Отключено.");
        SaveSettingsFromUi();
    }

    private void SetConnectedUi(bool connected)
    {
        _autoDiscoverBox.Enabled = !connected;
        _deviceBox.Enabled = !connected;
        _refreshDevicesButton.Enabled = !connected;
        _settingsLink.Enabled = !connected;

        _connectButton.Kind = connected ? ButtonKind.Danger : ButtonKind.Primary;
        _connectButton.Text = connected ? "Отключиться" : "Подключиться";
        _connectButton.Invalidate();

        _pauseButton.Visible = connected;
        _pauseButton.Text = connected && _engine?.IsAudioActive == false ? "Продолжить" : "Пауза";
        _buttonRow.SetColumnSpan(_connectButton, connected ? 1 : 2);

        UpdateTransportUi();

        if (!connected)
        {
            _meter.SetLevel(0f);
            _levelLabel.Text = "—";
            _statsLabel.Text = "Пакеты: 0   Потери: 0   Буфер: 0 мс";
            SetStatus(
                "Отключено. Нажмите «Подключиться».",
                "Отключено",
                Theme.Red,
                Theme.TextSecondary);
            UpdateTrayConnected(false);
        }
    }

    private void ApplyEngineStatus(EngineStatus status)
    {
        string pill = status.State switch
        {
            EngineState.Receiving => "Подключено",
            EngineState.Listening => "Ожидание",
            EngineState.NoSignal => "Нет связи",
            EngineState.Paused => "Пауза",
            EngineState.Faulted => "Ошибка",
            _ => "Отключено"
        };

        Color color = status.State switch
        {
            EngineState.Receiving => Theme.Green,
            EngineState.Listening => Theme.Yellow,
            EngineState.Paused => Theme.TextSecondary,
            EngineState.NoSignal => Theme.Red,
            EngineState.Faulted => Theme.Red,
            _ => Theme.Red
        };

        SetStatus(status.Message, pill, color);

        if (_engine is not null)
        {
            _pauseButton.Text = _engine.IsAudioActive ? "Пауза" : "Продолжить";
        }

        UpdateTrayConnected(status.State == EngineState.Receiving);
    }

    private void OnUiTick()
    {
        int processed = 0;
        while (processed++ < 200 && _uiActions.TryDequeue(out Action? action))
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                _log.Error("Ошибка UI: " + ex.Message);
            }
        }

        List<LogEntry> entries = _log.Drain();
        if (entries.Count > 0)
        {
            _logForm?.Append(entries);
        }

        _uiTick++;

        if (_engine is { } engine)
        {
            float level = engine.ReadLevel();
            _meter.SetLevel(level);
            _levelLabel.Text = level > 0.0005f ? $"{20 * Math.Log10(level):0} дБ" : "—";

            if (_uiTick % 2 == 0)
            {
                UpdateStats(engine.CurrentSnapshot);
            }
        }
        else
        {
            _meter.SetLevel(0f);
            _levelLabel.Text = "—";
        }
    }

    private void UpdateStats(ReceiverSnapshot snapshot)
    {
        _statsLabel.Text =
            $"{snapshot.PacketsPerSecond} пак/с   Пакеты: {snapshot.PacketsReceived:N0}   " +
            $"Потери: {snapshot.LostPackets}   Буфер: {snapshot.BufferedMilliseconds} мс";
    }

    private void SaveSettingsFromUi()
    {
        _settings.PhoneIp = _ipBox.Text.Trim();
        _settings.AutoDiscover = _autoDiscoverBox.Checked;
        _settings.Transport = _transportTabs.SelectedIndex == 1 ? TransportKind.Usb : TransportKind.WiFi;

        if (_deviceBox.SelectedDevice is AudioDeviceInfo device)
        {
            _settings.OutputDeviceId = device.Id;
            _settings.OutputDeviceName = device.Name;
        }

        _settingsStore.Save(_settings, _log);
    }

    private void OpenSettings()
    {
        if (_engine is not null)
        {
            return;
        }

        using var dialog = new SettingsForm(
            _settings.Port,
            _settings.SampleRate,
            _settings.BufferMilliseconds);

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _settings.Port = dialog.Port;
        _settings.SampleRate = dialog.SampleRate;
        _settings.BufferMilliseconds = dialog.BufferMilliseconds;
        SaveSettingsFromUi();
        _log.Info(
            $"Настройки: порт {_settings.Port}, {_settings.SampleRate} Гц, " +
            $"буфер {_settings.BufferMilliseconds} мс.");
    }

    private void OpenLog()
    {
        using var form = new LogForm(_log);
        _logForm = form;
        try
        {
            form.ShowDialog(this);
        }
        finally
        {
            _logForm = null;
        }
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _log.Warn("Не удалось открыть ссылку: " + ex.Message);
        }
    }

    private static string DescribeException(Exception ex)
    {
        return ex switch
        {
            SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse } =>
                "UDP-порт уже занят другой программой. Выберите другой порт в настройках.",
            SocketException { SocketErrorCode: SocketError.AccessDenied } =>
                "Нет доступа к порту. Попробуйте другой порт или запустите программу от имени администратора.",
            SocketException socket => $"Сетевая ошибка: {socket.SocketErrorCode} ({socket.Message})",
            COMException => "Не удалось открыть аудиоустройство. Проверьте, что выбрано «CABLE Input» " +
                            "и что VB-CABLE установлен корректно.\n\n" + ex.Message,
            UnauthorizedAccessException => "Нет доступа к файлу настроек или журнала.\n\n" + ex.Message,
            _ => ex.Message
        };
    }

    private void ApplyAutostart(bool enabled)
    {
        bool ok = AutoStart.SetEnabled(enabled);
        if (ok)
        {
            _log.Info(enabled ? "Автозапуск включён." : "Автозапуск выключен.");
        }
        else
        {
            _log.Warn("Не удалось изменить автозапуск в реестре.");
        }

        _updatingAutostart = true;
        try
        {
            if (_trayAutostartItem is not null)
            {
                _trayAutostartItem.Checked = enabled;
            }
        }
        finally
        {
            _updatingAutostart = false;
        }
    }

    /// <summary>Иконка в системном трее и её меню.</summary>
    private void InitializeTray()
    {
        _trayRed ??= MicIcons.CreateTrayIcon(Theme.TrayRed);
        _trayGreen ??= MicIcons.CreateTrayIcon(Theme.TrayGreen);

        _trayIcon = new NotifyIcon
        {
            Icon = _trayRed,
            Text = "SiB-Mic — нет подключения",
            Visible = true
        };

        ContextMenuStrip menu = Theme.CreateDarkMenu();
        menu.Items.Add(Theme.CreateMenuItem("Показать SiB-Mic", (_, _) => ShowFromTray()));
        menu.Items.Add(new ToolStripSeparator());

        _trayAutostartItem = Theme.CreateMenuItem("Автозапуск при входе в Windows");
        _trayAutostartItem.CheckOnClick = true;
        _trayAutostartItem.Checked = AutoStart.IsEnabled();
        _trayAutostartItem.Click += (_, _) =>
        {
            if (!_updatingAutostart)
            {
                ApplyAutostart(_trayAutostartItem.Checked);
            }
        };
        menu.Items.Add(_trayAutostartItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Theme.CreateMenuItem("Выход", (_, _) => ExitApplication()));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowFromTray();
            }
        };
        _trayIcon.DoubleClick += (_, _) => ShowFromTray();
        _trayIcon.BalloonTipClicked += (_, _) => ShowFromTray();
    }

    private void UpdateTrayConnected(bool connected)
    {
        if (_trayIcon is null || _trayRed is null || _trayGreen is null)
        {
            return;
        }

        if (_trayConnected == connected)
        {
            return;
        }

        _trayConnected = connected;
        _trayIcon.Icon = connected ? _trayGreen : _trayRed;
        _trayIcon.Text = connected ? "SiB-Mic — подключено" : "SiB-Mic — нет подключения";
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        TopMost = true;
        TopMost = false;
    }

    private void HideToTray()
    {
        Hide();
        ShowTrayHint();
    }

    private void ShowTrayHint()
    {
        if (_trayHintShown || _trayIcon is null)
        {
            return;
        }

        _trayHintShown = true;
        try
        {
            _trayIcon.ShowBalloonTip(
                4000,
                "SiB-Mic",
                "Программа свёрнута в трей. Микрофон продолжает работать.",
                ToolTipIcon.Info);
        }
        catch
        {
            // Всплывающая подсказка не критична.
        }
    }

    /// <summary>
    /// Полное завершение: останавливает приём, снимает adb forward и закрывает программу.
    /// </summary>
    private void ExitApplication()
    {
        if (_exitRequested)
        {
            return;
        }

        _exitRequested = true;
        _reallyExit = true;

        try
        {
            Disconnect();
        }
        catch
        {
            // Завершение не должно падать.
        }

        Close();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // На некоторых сборках Windows атрибут, выставленный при создании окна,
        // сбрасывается при первом показе — применяем ещё раз после появления.
        Theme.ApplyDarkTitleBar(this);
        BeginInvoke(new Action(() => Theme.ApplyDarkTitleBar(this)));
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Theme.ApplyDarkTitleBar(this);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyDarkTitleBar(this);
    }

    protected override void WndProc(ref Message m)
    {
        // Alt+F4 приходит как системная команда закрытия. Крестик мыши тоже,
        // поэтому проверяем зажатый Alt: только он означает полный выход.
        const int WM_SYSCOMMAND = 0x0112;
        const int SC_CLOSE = 0xF060;

        if (m.Msg == WM_SYSCOMMAND &&
            (m.WParam.ToInt32() & 0xFFF0) == SC_CLOSE &&
            (ModifierKeys & Keys.Alt) == Keys.Alt)
        {
            ExitApplication();
            return;
        }

        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Осознанное решение: крестик только сворачивает в трей, чтобы случайно
        // не отключить микрофон во время звонка. Alt+F4 и «Выход» в трее — полный выход.
        if (!_reallyExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _uiTimer?.Stop();
        _sessionId++;

        if (_engine is not null)
        {
            try { _engine.Dispose(); } catch { /* ignore */ }
            _engine = null;
        }

        RemoveUsbForward();

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        try
        {
            SaveSettingsFromUi();
        }
        catch
        {
            // Закрытие не должно падать из-за сохранения настроек.
        }

        _uiTimer?.Dispose();
        _uiTimer = null;
        _log.Dispose();

        base.OnFormClosing(e);

        Icon = null;
        _appIcon?.Dispose();
        _appIcon = null;
        _trayRed?.Dispose();
        _trayRed = null;
        _trayGreen?.Dispose();
        _trayGreen = null;
    }
}
