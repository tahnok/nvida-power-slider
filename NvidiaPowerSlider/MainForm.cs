namespace NvidiaPowerSlider;

internal sealed class MainForm : Form
{
    private readonly bool _startInTray;
    private readonly Settings _settings;
    private readonly GpuController _gpu = new();

    private bool _firstShow = true;
    private bool _exiting;
    private bool _trayTipShown;

    private readonly Label _gpuNameLabel = new();
    private readonly Label _drawLabel = new();
    private readonly Label _limitLabel = new();
    private readonly Label _rangeLabel = new();
    private readonly TrackBar _slider = new();
    private readonly Button _resetButton = new();
    private readonly CheckBox _startupCheckBox = new();
    private readonly CheckBox _reapplyCheckBox = new();
    private readonly Label _statusLabel = new();

    private readonly NotifyIcon _trayIcon = new();
    private readonly System.Windows.Forms.Timer _pollTimer = new();
    private readonly System.Windows.Forms.Timer _applyDebounce = new();

    public MainForm(bool startInTray)
    {
        _startInTray = startInTray;
        _settings = Settings.Load();

        BuildUi();
        BuildTrayIcon();

        _pollTimer.Interval = 1000;
        _pollTimer.Tick += (_, _) => UpdatePowerDraw();

        _applyDebounce.Interval = 400;
        _applyDebounce.Tick += (_, _) =>
        {
            _applyDebounce.Stop();
            ApplyLimit(_slider.Value);
        };
    }

    private void BuildUi()
    {
        Text = "NVIDIA Power Slider";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(440, 290);
        Font = new Font("Segoe UI", 9.5f);
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // Keep the default icon if extraction fails.
        }

        _gpuNameLabel.Font = new Font("Segoe UI Semibold", 11f);
        _gpuNameLabel.Location = new Point(16, 14);
        _gpuNameLabel.AutoSize = true;
        _gpuNameLabel.Text = "Detecting GPU…";

        _drawLabel.Location = new Point(16, 44);
        _drawLabel.AutoSize = true;
        _drawLabel.Text = "Current draw: — W";

        _limitLabel.Font = new Font("Segoe UI Semibold", 16f);
        _limitLabel.Location = new Point(16, 78);
        _limitLabel.AutoSize = true;
        _limitLabel.Text = "— W";

        _slider.Location = new Point(12, 118);
        _slider.Size = new Size(416, 45);
        _slider.TickFrequency = 10;
        _slider.SmallChange = 5;
        _slider.LargeChange = 10;
        _slider.Enabled = false;
        _slider.Scroll += (_, _) =>
        {
            UpdateLimitLabel(_slider.Value);
            _applyDebounce.Stop();
            _applyDebounce.Start();
        };

        _rangeLabel.Location = new Point(16, 162);
        _rangeLabel.AutoSize = true;
        _rangeLabel.ForeColor = SystemColors.GrayText;
        _rangeLabel.Text = "";

        _resetButton.Text = "Reset to default";
        _resetButton.Location = new Point(310, 158);
        _resetButton.Size = new Size(118, 30);
        _resetButton.Enabled = false;
        _resetButton.Click += (_, _) =>
        {
            _slider.Value = Math.Clamp(_gpu.DefaultLimitWatts, _slider.Minimum, _slider.Maximum);
            ApplyLimit(_slider.Value);
        };

        _startupCheckBox.Text = "Start with Windows (in tray)";
        _startupCheckBox.Location = new Point(16, 198);
        _startupCheckBox.AutoSize = true;
        _startupCheckBox.CheckedChanged += OnStartupCheckedChanged;

        _reapplyCheckBox.Text = "Re-apply saved limit at startup";
        _reapplyCheckBox.Location = new Point(16, 226);
        _reapplyCheckBox.AutoSize = true;
        _reapplyCheckBox.Checked = _settings.ReapplyAtStartup;
        _reapplyCheckBox.CheckedChanged += (_, _) =>
        {
            _settings.ReapplyAtStartup = _reapplyCheckBox.Checked;
            _settings.Save();
        };

        _statusLabel.Location = new Point(16, 260);
        _statusLabel.Size = new Size(412, 20);
        _statusLabel.ForeColor = SystemColors.GrayText;
        _statusLabel.Text = "";

        Controls.AddRange(new Control[]
        {
            _gpuNameLabel, _drawLabel, _limitLabel, _slider, _rangeLabel,
            _resetButton, _startupCheckBox, _reapplyCheckBox, _statusLabel
        });
    }

    private void BuildTrayIcon()
    {
        try
        {
            _trayIcon.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            _trayIcon.Icon = SystemIcons.Application;
        }
        _trayIcon.Text = "NVIDIA Power Slider";
        _trayIcon.Visible = true;
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => RestoreFromTray());
        menu.Items.Add("Reset to default", null, (_, _) =>
        {
            if (_slider.Enabled)
            {
                _slider.Value = Math.Clamp(_gpu.DefaultLimitWatts, _slider.Minimum, _slider.Maximum);
                ApplyLimit(_slider.Value);
            }
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            _exiting = true;
            Close();
        });
        _trayIcon.ContextMenuStrip = menu;
    }

    protected override void SetVisibleCore(bool value)
    {
        // Start hidden in the tray when launched with --tray (e.g. at logon).
        if (_firstShow && _startInTray)
        {
            _firstShow = false;
            CreateHandle();
            base.SetVisibleCore(false);
            InitializeGpu();
            return;
        }
        _firstShow = false;
        base.SetVisibleCore(value);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        InitializeGpu();
    }

    private bool _gpuInitialized;

    private void InitializeGpu()
    {
        if (_gpuInitialized)
            return;
        _gpuInitialized = true;

        try
        {
            _gpu.Initialize();
        }
        catch (GpuException ex)
        {
            _gpuNameLabel.Text = "No NVIDIA GPU available";
            _statusLabel.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "NVIDIA Power Slider",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _gpuNameLabel.Text = _gpu.Name;
        _rangeLabel.Text = $"Range: {_gpu.MinLimitWatts}–{_gpu.MaxLimitWatts} W   Default: {_gpu.DefaultLimitWatts} W";

        _slider.Minimum = _gpu.MinLimitWatts;
        _slider.Maximum = _gpu.MaxLimitWatts;
        _slider.Enabled = true;
        _resetButton.Enabled = true;

        _startupCheckBox.CheckedChanged -= OnStartupCheckedChanged;
        _startupCheckBox.Checked = StartupManager.IsEnabled();
        _startupCheckBox.CheckedChanged += OnStartupCheckedChanged;

        int currentLimit;
        try
        {
            currentLimit = _gpu.GetCurrentLimitWatts();
        }
        catch (GpuException)
        {
            currentLimit = _gpu.DefaultLimitWatts;
        }

        if (_settings.ReapplyAtStartup && _settings.LimitWatts is int saved &&
            saved >= _gpu.MinLimitWatts && saved <= _gpu.MaxLimitWatts)
        {
            _slider.Value = saved;
            ApplyLimit(saved);
        }
        else
        {
            _slider.Value = Math.Clamp(currentLimit, _slider.Minimum, _slider.Maximum);
            UpdateLimitLabel(_slider.Value);
        }

        _pollTimer.Start();
        UpdatePowerDraw();
    }

    private void OnStartupCheckedChanged(object? sender, EventArgs e)
    {
        bool ok = _startupCheckBox.Checked ? StartupManager.Enable() : StartupManager.Disable();
        if (!ok)
        {
            _statusLabel.Text = "Could not update the startup task.";
            _startupCheckBox.CheckedChanged -= OnStartupCheckedChanged;
            _startupCheckBox.Checked = !_startupCheckBox.Checked;
            _startupCheckBox.CheckedChanged += OnStartupCheckedChanged;
        }
        else
        {
            _statusLabel.Text = _startupCheckBox.Checked
                ? "Startup task created. The app will start in the tray at logon."
                : "Startup task removed.";
        }
    }

    private void ApplyLimit(int watts)
    {
        try
        {
            _gpu.SetLimitWatts(watts);
            _settings.LimitWatts = watts;
            _settings.Save();
            UpdateLimitLabel(watts);
            _statusLabel.Text = $"Power limit set to {watts} W.";
            _trayIcon.Text = $"NVIDIA Power Slider — {watts} W";
        }
        catch (GpuException ex)
        {
            _statusLabel.Text = ex.Message;
        }
    }

    private void UpdateLimitLabel(int watts)
    {
        var percent = _gpu.DefaultLimitWatts > 0
            ? $" ({watts * 100 / _gpu.DefaultLimitWatts}% of default)"
            : "";
        _limitLabel.Text = $"{watts} W{percent}";
    }

    private void UpdatePowerDraw()
    {
        var draw = _gpu.GetPowerUsageWatts();
        _drawLabel.Text = draw is int watts
            ? $"Current draw: {watts} W"
            : "Current draw: — W";
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Closing the window hides to the tray; use the tray menu's Exit to quit.
        if (!_exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!_trayTipShown)
            {
                _trayTipShown = true;
                _trayIcon.BalloonTipTitle = "NVIDIA Power Slider";
                _trayIcon.BalloonTipText = "Still running in the tray. Right-click the icon to exit.";
                _trayIcon.ShowBalloonTip(3000);
            }
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _trayIcon.Dispose();
            _pollTimer.Dispose();
            _applyDebounce.Dispose();
            _gpu.Dispose();
        }
        base.Dispose(disposing);
    }
}
