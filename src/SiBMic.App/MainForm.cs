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
    private static readonly Color StatusGray = Color.FromArgb(90, 99, 112);
    private static readonly Color StatusGreen = Color.FromArgb(30, 132, 73);
    private static readonly Color StatusOrange = Color.FromArgb(185, 119, 14);
    private static readonly Color StatusRed = Color.FromArgb(192, 57, 43);
    private const string VbCableUrl = "https://vb-audio.com/Cable/";

    private readonly SettingsStore _settingsStore;
    private readonly LogStore _log;
    private readonly ConcurrentQueue<Action> _uiActions = new();

    private AppSettings _settings;
    private ReceiverEngine? _engine;
    private System.Windows.Forms.Timer? _uiTimer;
    private int _uiTick;
    private int _sessionId;

    private TextBox _ipBox = null!;
    private Label _ipLabel = null!;
    private Label _usbInfoLabel = null!;
    private Button _checkUsbButton = null!;
    private CheckBox _autoDiscoverBox = null!;
    private CheckBox _autostartCheck = null!;
    private ComboBox _transportBox = null!;
    private NumericUpDown _portBox = null!;
    private ComboBox _rateBox = null!;
    private NumericUpDown _bufferBox = null!;
    private ComboBox _deviceBox = null!;
    private Button _refreshDevicesButton = null!;
    private Button _connectButton = null!;
    private Button _startStopButton = null!;
    private LevelMeterControl _meter = null!;
    private Label _levelLabel = null!;
    private Label _statsLabel = null!;
    private Label _statusLabel = null!;
    private Label _cableHint = null!;
    private LinkLabel _cableLink = null!;
    private Label _transportHint = null!;
    private RichTextBox _logBox = null!;
    private Label _logPathLabel = null!;

    // USB (ADB)
    private AdbManager? _adb;
    private int? _usbForwardPort;
    private bool _usbBusy;

    // Трей и полное завершение
    private NotifyIcon? _trayIcon;
    private ToolStripMenuItem? _trayAutostartItem;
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

        _log.Info($"SiB Mic {Application.ProductVersion} запущен.");
        _log.Info($"Настройки: {_settingsStore.FilePath}");
        if (_log.LogFilePath is not null)
        {
            _log.Info($"Журнал: {_log.LogFilePath}");
        }
    }

    private void InitializeUi()
    {
        SuspendLayout();

        Text = $"SiB Mic — микрофон для ПК ({Application.ProductVersion})";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1020, 800);
        MinimumSize = new Size(960, 720);
        BackColor = Color.FromArgb(244, 246, 249);
        Font = new Font("Segoe UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(10, 8, 10, 8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(BuildConnectionGroup(), 0, 0);
        root.Controls.Add(BuildAudioGroup(), 0, 1);
        root.Controls.Add(BuildReceiverGroup(), 0, 2);
        root.Controls.Add(BuildLogGroup(), 0, 3);
        root.Controls.Add(BuildBottomBar(), 0, 4);

        Controls.Add(root);
        ResumeLayout(performLayout: true);
    }

    private GroupBox BuildConnectionGroup()
    {
        var grid = NewGrid(
            (SizeType.AutoSize, 0f),
            (SizeType.Percent, 100f),
            (SizeType.AutoSize, 0f),
            (SizeType.Absolute, 130f),
            (SizeType.AutoSize, 0f),
            (SizeType.Absolute, 90f),
            (SizeType.Absolute, 158f),
            (SizeType.Absolute, 120f));
        grid.RowCount = 3;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _ipLabel = MakeLabel("IP телефона:");

        _ipBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(4, 7, 10, 5),
            PlaceholderText = "192.168.1.100"
        };
        _ipBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _engine is null)
            {
                e.SuppressKeyPress = true;
                Connect();
            }
        };

        _usbInfoLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Text = "USB (ADB). Включите «Отладка по USB» и подключите кабель. IP не нужен.",
            ForeColor = Color.FromArgb(70, 80, 95),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(6, 4, 6, 4),
            Visible = false
        };

        _autoDiscoverBox = new CheckBox
        {
            Text = "Автопоиск телефона по Wi-Fi — IP вводить не нужно",
            AutoSize = true,
            Checked = true,
            Margin = new Padding(6, 2, 6, 4)
        };
        _autoDiscoverBox.CheckedChanged += (_, _) => UpdateAutoDiscoverUi();

        _transportBox = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(4, 6, 10, 4)
        };
        _transportBox.Items.AddRange(new object[] { "Wi-Fi", "USB (ADB)" });
        _transportBox.SelectedIndexChanged += (_, _) =>
        {
            UpdateTransportHint();
            UpdateTransportUi();
        };

        _portBox = new NumericUpDown
        {
            Minimum = 1024,
            Maximum = 65535,
            Value = 5000,
            Dock = DockStyle.Fill,
            TextAlign = HorizontalAlignment.Right,
            Margin = new Padding(4, 6, 10, 4)
        };

        _connectButton = new Button
        {
            Text = "Подключиться",
            Dock = DockStyle.Fill,
            Height = 30,
            Margin = new Padding(4, 4, 4, 4)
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

        _checkUsbButton = new Button
        {
            Text = "Проверить USB",
            Dock = DockStyle.Fill,
            Height = 30,
            Margin = new Padding(4, 4, 4, 4),
            Visible = false
        };
        _checkUsbButton.Click += (_, _) => CheckUsb();

        Add(grid, _ipLabel, 0, 0);
        Add(grid, _ipBox, 1, 0);
        Add(grid, _usbInfoLabel, 1, 0, 3);
        Add(grid, MakeLabel("Транспорт:"), 2, 0);
        Add(grid, _transportBox, 3, 0);
        Add(grid, MakeLabel("Порт:"), 4, 0);
        Add(grid, _portBox, 5, 0);
        Add(grid, _connectButton, 6, 0);
        Add(grid, _checkUsbButton, 7, 0);

        _transportHint = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 34,
            ForeColor = Color.FromArgb(96, 105, 118),
            Margin = new Padding(6, 4, 6, 2),
            TextAlign = ContentAlignment.MiddleLeft
        };
        Add(grid, _transportHint, 0, 1, 8);
        Add(grid, _autoDiscoverBox, 0, 2, 8);

        return NewGroup("1. Подключение", grid);
    }

    /// <summary>Нижняя строка окна: автозапуск в правом углу.</summary>
    private Control BuildBottomBar()
    {
        _autostartCheck = new CheckBox
        {
            Text = "Автозапуск при входе в Windows",
            AutoSize = true,
            Margin = new Padding(6, 5, 6, 3)
        };
        _autostartCheck.Checked = AutoStart.IsEnabled();
        _autostartCheck.CheckedChanged += (_, _) =>
        {
            if (_updatingAutostart)
            {
                return;
            }

            ApplyAutostart(_autostartCheck.Checked);
        };

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 0)
        };
        bar.Controls.Add(_autostartCheck);
        return bar;
    }

    private GroupBox BuildAudioGroup()
    {
        var grid = NewGrid(
            (SizeType.AutoSize, 0f),
            (SizeType.Percent, 100f),
            (SizeType.AutoSize, 0f),
            (SizeType.Absolute, 100f),
            (SizeType.AutoSize, 0f),
            (SizeType.Absolute, 150f));
        grid.RowCount = 3;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _deviceBox = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(4, 6, 10, 4),
            DropDownWidth = 520
        };
        _deviceBox.SelectedIndexChanged += (_, _) => DeviceSelectionChanged();

        _refreshDevicesButton = new Button
        {
            Text = "Обновить список",
            Dock = DockStyle.Fill,
            Height = 30,
            Margin = new Padding(4, 4, 4, 4)
        };
        _refreshDevicesButton.Click += (_, _) => RefreshDevices(logWarning: true);

        _rateBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 120,
            Margin = new Padding(4, 6, 10, 4)
        };
        _rateBox.Items.AddRange(new object[] { "48000", "44100", "16000" });

        _bufferBox = new NumericUpDown
        {
            Minimum = 20,
            Maximum = 1000,
            Increment = 10,
            Value = 120,
            Width = 90,
            TextAlign = HorizontalAlignment.Right,
            Margin = new Padding(4, 6, 10, 4)
        };

        _cableHint = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 32,
            ForeColor = Color.FromArgb(96, 105, 118),
            Margin = new Padding(6, 4, 6, 2),
            TextAlign = ContentAlignment.MiddleLeft
        };

        _cableLink = new LinkLabel
        {
            Text = "VB-CABLE",
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Margin = new Padding(6, 6, 6, 2)
        };
        _cableLink.LinkClicked += (_, _) => OpenUrl(VbCableUrl);

        Add(grid, MakeLabel("Устройство вывода:"), 0, 0);
        Add(grid, _deviceBox, 1, 0, 4);
        Add(grid, _refreshDevicesButton, 5, 0);
        Add(grid, MakeLabel("Частота, Гц:"), 0, 1);
        Add(grid, _rateBox, 1, 1);
        Add(grid, MakeLabel("Буфер, мс:"), 2, 1);
        Add(grid, _bufferBox, 3, 1);
        Add(grid, _cableHint, 0, 2, 5);
        Add(grid, _cableLink, 5, 2);

        return NewGroup("2. Аудиовыход (для виртуального микрофона выберите CABLE Input)", grid);
    }

    private GroupBox BuildReceiverGroup()
    {
        var grid = NewGrid(
            (SizeType.Absolute, 165f),
            (SizeType.Percent, 100f),
            (SizeType.Absolute, 80f));
        grid.RowCount = 3;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _startStopButton = new Button
        {
            Text = "Старт",
            Dock = DockStyle.Fill,
            Height = 44,
            Margin = new Padding(4, 4, 8, 4),
            Font = new Font("Segoe UI", 10F, FontStyle.Bold)
        };
        _startStopButton.Click += (_, _) => ToggleAudio();

        _meter = new LevelMeterControl { Dock = DockStyle.Fill };

        _levelLabel = new Label
        {
            Dock = DockStyle.Fill,
            Text = "—",
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = Color.FromArgb(64, 72, 84),
            Margin = new Padding(4, 6, 4, 4)
        };

        _statsLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 22,
            Text = "Пакеты: 0   Потери: 0   Буфер: 0 мс",
            ForeColor = Color.FromArgb(96, 105, 118),
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(6, 2, 6, 2)
        };

        _statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 26,
            Text = "Отключено. Нажмите «Подключиться» — телефон найдётся автоматически.",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = StatusGray,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(6, 2, 6, 4)
        };

        Add(grid, _startStopButton, 0, 0);
        Add(grid, _meter, 1, 0);
        Add(grid, _levelLabel, 2, 0);
        Add(grid, _statsLabel, 0, 1, 3);
        Add(grid, _statusLabel, 0, 2, 3);

        return NewGroup("3. Приём аудио", grid);
    }

    private GroupBox BuildLogGroup()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(2)
        };
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _logBox = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 9F),
            BackColor = Color.White,
            ForeColor = Color.FromArgb(40, 45, 52),
            WordWrap = false,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            DetectUrls = false,
            HideSelection = false,
            Margin = new Padding(2, 2, 2, 4)
        };

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            AutoSize = true
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140f));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110f));

        _logPathLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(120, 128, 140),
            Margin = new Padding(6, 2, 6, 2)
        };

        var saveButton = new Button
        {
            Text = "Сохранить логи",
            Dock = DockStyle.Fill,
            Height = 28,
            Margin = new Padding(4, 2, 4, 2)
        };
        saveButton.Click += (_, _) => SaveLogs();

        var clearButton = new Button
        {
            Text = "Очистить",
            Dock = DockStyle.Fill,
            Height = 28,
            Margin = new Padding(4, 2, 4, 2)
        };
        clearButton.Click += (_, _) => _logBox.Clear();

        bottom.Controls.Add(_logPathLabel, 0, 0);
        bottom.Controls.Add(saveButton, 1, 0);
        bottom.Controls.Add(clearButton, 2, 0);

        grid.Controls.Add(_logBox, 0, 0);
        grid.Controls.Add(bottom, 0, 1);

        var group = new GroupBox
        {
            Text = "4. Журнал",
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 6, 8, 6),
            Margin = new Padding(0, 0, 0, 2)
        };
        group.Controls.Add(grid);
        _logPathLabel.Text = _log.LogFilePath is null
            ? "Файловый журнал недоступен"
            : "Журнал: " + _log.LogFilePath;
        return group;
    }

    private void ApplySettingsToUi()
    {
        _ipBox.Text = _settings.PhoneIp;
        _autoDiscoverBox.Checked = _settings.AutoDiscover;
        _transportBox.SelectedIndex = _settings.Transport == TransportKind.Usb ? 1 : 0;
        _portBox.Value = Math.Clamp(_settings.Port, (int)_portBox.Minimum, (int)_portBox.Maximum);
        _rateBox.SelectedItem = _settings.SampleRate.ToString();
        if (_rateBox.SelectedIndex < 0)
        {
            _rateBox.SelectedIndex = 0;
        }

        _bufferBox.Value = Math.Clamp(
            _settings.BufferMilliseconds,
            (int)_bufferBox.Minimum,
            (int)_bufferBox.Maximum);

        UpdateAutoDiscoverUi();
        UpdateTransportHint();
        UpdateTransportUi();
    }

    /// <summary>Автопоиск включён — поле IP не нужно и блокируется.</summary>
    private void UpdateAutoDiscoverUi()
    {
        bool connected = _engine is not null;
        bool automatic = _autoDiscoverBox.Checked;

        _ipBox.Enabled = !connected && !automatic;
        _ipBox.PlaceholderText = automatic
            ? "не требуется — найдём автоматически"
            : "192.168.1.100";
    }

    /// <summary>Wi-Fi показывает IP, USB (ADB) — подсказку и кнопку проверки.</summary>
    private void UpdateTransportUi()
    {
        bool usb = _transportBox.SelectedIndex == 1;
        bool connected = _engine is not null;

        _ipLabel.Visible = !usb;
        _ipBox.Visible = !usb;
        _usbInfoLabel.Visible = usb;
        _autoDiscoverBox.Visible = !usb;
        _checkUsbButton.Visible = usb;
        _checkUsbButton.Enabled = usb && !connected && !_usbBusy;

        if (usb)
        {
            _ipBox.Enabled = false;
        }
        else
        {
            UpdateAutoDiscoverUi();
        }
    }

    private void UpdateTransportHint()
    {
        if (_transportBox.SelectedIndex == 1)
        {
            _transportHint.Text =
                "USB (ADB): включите на телефоне «Отладка по USB», подключите кабель и нажмите «Старт» " +
                "в приложении. IP, USB-модем и ipconfig не нужны — ПК создаст проброс через adb.";
        }
        else
        {
            _transportHint.Text =
                "Wi-Fi: ПК и телефон должны быть в одной сети. IP вводить не нужно — телефон найдётся " +
                "автоматически. Если сеть блокирует broadcast, снимите «Автопоиск» и введите IP вручную.";
        }
    }

    private void RefreshDevices(bool logWarning)
    {
        string? preferredId = (_deviceBox.SelectedItem as AudioDeviceInfo)?.Id ?? _settings.OutputDeviceId;
        IReadOnlyList<AudioDeviceInfo> devices = AudioDeviceEnumerator.GetRenderDevices(_log);

        _deviceBox.BeginUpdate();
        _deviceBox.Items.Clear();
        foreach (AudioDeviceInfo device in devices)
        {
            _deviceBox.Items.Add(device);
        }
        _deviceBox.EndUpdate();

        AudioDeviceInfo? toSelect = null;
        if (!string.IsNullOrWhiteSpace(preferredId))
        {
            toSelect = devices.FirstOrDefault(d => string.Equals(d.Id, preferredId, StringComparison.Ordinal));
        }

        toSelect ??= devices.FirstOrDefault(d => d.IsVirtualCable);
        if (toSelect is not null)
        {
            _deviceBox.SelectedItem = toSelect;
        }
        else if (devices.Count > 0)
        {
            _deviceBox.SelectedIndex = 0;
        }

        bool hasCable = devices.Any(d => d.IsVirtualCable);
        if (hasCable)
        {
            _cableHint.Text =
                "VB-CABLE найден. В Discord/Zoom/OBS выберите микрофон «CABLE Output (VB-Audio Virtual Cable)».";
            _cableHint.ForeColor = Color.FromArgb(35, 110, 60);
            _cableLink.Text = "Инструкция";
        }
        else
        {
            _cableHint.Text =
                "VB-CABLE не найден: звук пойдёт в выбранные динамики, а не в микрофон. Установите VB-CABLE.";
            _cableHint.ForeColor = Color.FromArgb(180, 95, 20);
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
        if (_deviceBox.SelectedItem is AudioDeviceInfo device)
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

        if (_transportBox.SelectedIndex == 1)
        {
            _ = ConnectUsbAsync();
            return;
        }

        if (!TryBuildOptions(out ReceiverOptions? options, out string error))
        {
            _log.Warn(error);
            MessageBox.Show(this, error, "SiB Mic", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                "SiB Mic — ошибка подключения",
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
        SetStatusText("USB: запуск ADB…", StatusOrange);

        try
        {
            _adb ??= new AdbManager(_log);

            if (_adb.FindAdb() is null)
            {
                const string text =
                    "ADB не найден. Положите platform-tools\\adb.exe рядом с программой. " +
                    "Скачать: developer.android.com/tools/releases/platform-tools";
                _log.Error(text);
                MessageBox.Show(this, text, "SiB Mic — USB", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                SetStatusText("USB: ADB не найден.", StatusRed);
                return;
            }

            if (!await Task.Run(_adb.StartServer))
            {
                SetStatusText("USB: не удалось запустить ADB-сервер. Смотрите журнал.", StatusRed);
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

                SetStatusText(
                    unauthorized
                        ? "USB: подтвердите RSA-ключ на телефоне (диалог на экране телефона)."
                        : "USB: устройство не найдено. Включите «Отладка по USB» и подключите кабель.",
                    StatusOrange);

                await Task.Delay(2000);
            }

            List<AdbDevice> readyDevices = await Task.Run(_adb.ListDeviceStates);
            AdbDevice readyDevice = readyDevices.FirstOrDefault(d =>
                string.Equals(d.State, "device", StringComparison.OrdinalIgnoreCase));

            if (!string.Equals(readyDevice.State, "device", StringComparison.OrdinalIgnoreCase))
            {
                SetStatusText("USB: телефон не найден или доступ не подтверждён.", StatusRed);
                return;
            }

            _adb.Serial = readyDevice.Serial;

            int port = (int)_portBox.Value;
            if (!await Task.Run(() => _adb.Forward(port)))
            {
                SetStatusText("USB: не удалось создать проброс порта. Смотрите журнал.", StatusRed);
                return;
            }

            _usbForwardPort = port;

            if (_deviceBox.SelectedItem is not AudioDeviceInfo device)
            {
                MessageBox.Show(this, "Выберите устройство вывода.", "SiB Mic",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                RemoveUsbForward();
                return;
            }

            if (!device.IsVirtualCable)
            {
                _log.Warn("Выбрано обычное устройство воспроизведения: звук будет слышен в динамиках, а не в микрофоне.");
            }

            if (!int.TryParse(_rateBox.Text, out int sampleRate))
            {
                sampleRate = 48000;
            }

            var options = new ReceiverOptions
            {
                Port = port,
                UseTcp = true,
                ExpectedSourceIp = null,
                SampleRate = sampleRate,
                BufferMilliseconds = (int)_bufferBox.Value,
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

    /// <summary>Кнопка «Проверить USB»: запускает adb и печатает список устройств в журнал.</summary>
    private void CheckUsb()
    {
        _adb ??= new AdbManager(_log);
        SetStatusText("USB: проверка ADB…", StatusOrange);

        _ = Task.Run(() =>
        {
            if (_adb.FindAdb() is null)
            {
                _uiActions.Enqueue(() => SetStatusText("USB: ADB не найден.", StatusRed));
                return;
            }

            _adb.StartServer();
            _adb.ListDevices();
            _uiActions.Enqueue(() => SetStatusText("USB: проверка выполнена, результат в журнале.", StatusOrange));
        });
    }

    private void SetStatusText(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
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
                        "Либо включите «Автопоиск телефона», чтобы не вводить IP вручную.";
                return false;
            }
        }

        if (_deviceBox.SelectedItem is not AudioDeviceInfo device)
        {
            error = "Выберите устройство вывода. Для виртуального микрофона это «CABLE Input (VB-Audio Virtual Cable)».";
            return false;
        }

        if (!device.IsVirtualCable)
        {
            _log.Warn("Выбрано обычное устройство воспроизведения: звук будет слышен в динамиках, а не в микрофоне.");
        }

        if (!int.TryParse(_rateBox.Text, out int sampleRate))
        {
            sampleRate = 48000;
        }

        options = new ReceiverOptions
        {
            Port = (int)_portBox.Value,
            ExpectedSourceIp = autoDiscover || string.IsNullOrWhiteSpace(ip) || ip == "*" ? null : ip,
            AutoDiscover = autoDiscover,
            SampleRate = sampleRate,
            BufferMilliseconds = (int)_bufferBox.Value,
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
            _startStopButton.Text = _engine.IsAudioActive ? "Стоп" : "Старт";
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
        _transportBox.Enabled = !connected;
        _portBox.Enabled = !connected;
        _rateBox.Enabled = !connected;
        _bufferBox.Enabled = !connected;
        _deviceBox.Enabled = !connected;
        _refreshDevicesButton.Enabled = !connected;

        UpdateTransportUi();
        UpdateAutoDiscoverUi();

        _connectButton.Text = connected ? "Отключиться" : "Подключиться";
        _startStopButton.Text = connected ? "Стоп" : "Старт";
        _statusLabel.ForeColor = StatusGray;

        if (!connected)
        {
            _statusLabel.Text = "Отключено. Нажмите «Подключиться» — телефон найдётся автоматически.";
            _statsLabel.Text = "Пакеты: 0   Потери: 0   Буфер: 0 мс";
            _meter.SetLevel(0f);
            _levelLabel.Text = "—";
        }
    }

    private void OnEngineStatus(EngineStatus status)
    {
        _uiActions.Enqueue(() => ApplyEngineStatus(status));
    }

    private void ApplyEngineStatus(EngineStatus status)
    {
        _statusLabel.Text = status.Message;
        _statusLabel.ForeColor = status.State switch
        {
            EngineState.Receiving => StatusGreen,
            EngineState.Listening => StatusOrange,
            EngineState.NoSignal => StatusRed,
            EngineState.Paused => StatusGray,
            EngineState.Faulted => StatusRed,
            _ => StatusGray
        };

        if (_engine is not null)
        {
            _startStopButton.Text = _engine.IsAudioActive ? "Стоп" : "Старт";
        }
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

        AppendLogEntries();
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

    private void AppendLogEntries()
    {
        List<LogEntry> entries = _log.Drain();
        if (entries.Count == 0)
        {
            return;
        }

        _logBox.SuspendLayout();
        foreach (LogEntry entry in entries)
        {
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.SelectionLength = 0;
            _logBox.SelectionColor = entry.Level switch
            {
                LogLevel.Error => Color.FromArgb(192, 57, 43),
                LogLevel.Warning => Color.FromArgb(181, 118, 20),
                LogLevel.Debug => Color.FromArgb(130, 138, 150),
                _ => Color.FromArgb(40, 45, 52)
            };

            string prefix = entry.Level switch
            {
                LogLevel.Error => "ОШИБКА",
                LogLevel.Warning => "ВНИМАНИЕ",
                LogLevel.Debug => "DEBUG",
                _ => "ИНФО"
            };

            _logBox.AppendText(
                $"{entry.TimestampUtc.ToLocalTime():HH:mm:ss}  {prefix,-8}  {entry.Message}{Environment.NewLine}");
        }

        if (_logBox.TextLength > 300_000)
        {
            _logBox.Clear();
            _logBox.AppendText("... журнал обрезан, полная история — в файле ..." + Environment.NewLine);
        }

        _logBox.SelectionStart = _logBox.TextLength;
        _logBox.ScrollToCaret();
        _logBox.ResumeLayout();
    }

    private void UpdateStats(ReceiverSnapshot snapshot)
    {
        _statsLabel.Text =
            $"Пакеты: {snapshot.PacketsReceived:N0} ({snapshot.PacketsPerSecond}/с)   " +
            $"Потери: {snapshot.LostPackets}   Дубли: {snapshot.DuplicatePackets}   " +
            $"Опоздавшие: {snapshot.LatePackets}   Чужие IP: {snapshot.ForeignPackets}   " +
            $"Битые: {snapshot.MalformedPackets}   Буфер: {snapshot.BufferedMilliseconds} мс";
    }

    private void SaveSettingsFromUi()
    {
        _settings.PhoneIp = _ipBox.Text.Trim();
        _settings.AutoDiscover = _autoDiscoverBox.Checked;
        _settings.Transport = _transportBox.SelectedIndex == 1 ? TransportKind.Usb : TransportKind.WiFi;
        _settings.Port = (int)_portBox.Value;
        _settings.SampleRate = int.TryParse(_rateBox.Text, out int rate) ? rate : 48000;
        _settings.BufferMilliseconds = (int)_bufferBox.Value;

        if (_deviceBox.SelectedItem is AudioDeviceInfo device)
        {
            _settings.OutputDeviceId = device.Id;
            _settings.OutputDeviceName = device.Name;
        }

        _settingsStore.Save(_settings, _log);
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
            _log.Warn("Не удалось сохранить журнал: " + dialog.FileName);
            MessageBox.Show(this, "Не удалось сохранить журнал.", "SiB Mic",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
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
            _autostartCheck.Checked = enabled;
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
        Icon icon;
        try
        {
            icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
        }
        catch
        {
            icon = SystemIcons.Application;
        }

        _trayIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "SiB Mic — микрофон для ПК",
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Показать SiB Mic", null, (_, _) => ShowFromTray()));
        menu.Items.Add(new ToolStripSeparator());

        _trayAutostartItem = new ToolStripMenuItem("Автозапуск")
        {
            CheckOnClick = true,
            Checked = AutoStart.IsEnabled()
        };
        _trayAutostartItem.Click += (_, _) => ApplyAutostart(_trayAutostartItem.Checked);
        menu.Items.Add(_trayAutostartItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Выход", null, (_, _) => ExitApplication()));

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

    private void ShowFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        TopMost = true;
        TopMost = false;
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

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);

        // Сворачивание — в трей, приём звука продолжается.
        if (WindowState == FormWindowState.Minimized)
        {
            Hide();
        }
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
        // не отключить микрофон во время звонка. Alt+F4 и «Выход» в трее — полное завершение.
        if (!_reallyExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();

            if (!_trayHintShown && _trayIcon is not null)
            {
                _trayHintShown = true;
                try
                {
                    _trayIcon.ShowBalloonTip(
                        4000,
                        "SiB Mic",
                        "SiB Mic свёрнут в трей. Микрофон продолжает работать.",
                        ToolTipIcon.Info);
                }
                catch
                {
                    // Всплывающая подсказка не критична.
                }
            }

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
    }

    private static TableLayoutPanel NewGrid(params (SizeType Type, float Width)[] columns)
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = columns.Length,
            RowCount = 1,
            Padding = new Padding(2, 2, 2, 2)
        };

        grid.ColumnStyles.Clear();
        foreach ((SizeType type, float width) in columns)
        {
            grid.ColumnStyles.Add(new ColumnStyle(type, width));
        }

        return grid;
    }

    private static Label MakeLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(6, 8, 6, 6)
    };

    private static void Add(TableLayoutPanel grid, Control control, int column, int row, int columnSpan = 1)
    {
        grid.Controls.Add(control, column, row);
        if (columnSpan > 1)
        {
            grid.SetColumnSpan(control, columnSpan);
        }
    }

    private static GroupBox NewGroup(string title, Control content)
    {
        var group = new GroupBox
        {
            Text = title,
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 8),
            Margin = new Padding(0, 0, 0, 8)
        };

        content.Dock = DockStyle.Fill;
        group.Controls.Add(content);
        return group;
    }
}
