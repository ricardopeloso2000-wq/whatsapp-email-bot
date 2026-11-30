using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace WhatsAppEmailBot;

public sealed class MainForm : Form
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunRegistryName = "WhatsAppEmailBot";

    private readonly NodeBridge _bridge;
    private readonly bool _startMinimized;
    private readonly string _prefsPath;

    private BotConfig _config = new();
    private BotStatus _status = new();
    private UiPreferences _prefs = new();
    private bool _isExiting;
    private bool _trayHintShown;
    private bool _suppressStartupToggle;

    // Header controls
    private readonly Label _lblStatusDot = new();
    private readonly Label _lblStatusText = new();
    private readonly Label _lblMetaText = new();
    private readonly Button _btnStartStop = new();
    private readonly Button _btnCheckNow = new();
    private readonly Button _btnHideTray = new();

    // Dashboard controls
    private readonly Panel _qrPanel = new();
    private readonly PictureBox _picQr = new();
    private readonly ListView _lvEmails = new();
    private readonly RichTextBox _rtbLog = new();

    // Accounts controls
    private readonly ListView _lvAccounts = new();

    // Settings controls
    private readonly TextBox _txtNumber = new();
    private readonly ComboBox _cmbGroup = new();
    private readonly Button _btnLoadGroups = new();
    private readonly NumericUpDown _numPollSeconds = new();
    private readonly NumericUpDown _numMaxEmails = new();
    private readonly Label _lblSaveStatus = new();
    private readonly CheckBox _chkMinimizeToTray = new();
    private readonly CheckBox _chkRunAtStartup = new();

    // Tray controls
    private readonly NotifyIcon _trayIcon = new();
    private readonly ToolStripMenuItem _trayToggleItem = new();
    private readonly ToolStripMenuItem _trayCheckItem = new();

    public MainForm(NodeBridge bridge, bool startMinimized)
    {
        _bridge = bridge;
        _startMinimized = startMinimized;
        _prefsPath = Path.Combine(_bridge.ProjectRoot, "ui-prefs.json");
        _prefs = LoadUiPreferences();

        Text = "WhatsApp Email Bot";
        Size = new Size(1000, 680);
        MinimumSize = new Size(860, 580);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5F);
        BackColor = Color.FromArgb(245, 247, 250);

        Icon = LoadAppIcon();

        BuildUi();
        SetupTray();
        WireBridgeEvents();

        Shown += (_, _) =>
        {
            if (_startMinimized)
            {
                Hide();
                ShowInTaskbar = false;
            }
            _bridge.SendCommand("init", new { autoStart = _startMinimized });
        };

        FormClosing += OnMainFormClosing;
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            if (!string.IsNullOrEmpty(Environment.ProcessPath) && File.Exists(Environment.ProcessPath))
            {
                var extracted = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
                if (extracted != null) return extracted;
            }
        }
        catch
        {
            // Fall back to default icon
        }
        return SystemIcons.Application;
    }

    private UiPreferences LoadUiPreferences()
    {
        try
        {
            if (File.Exists(_prefsPath))
            {
                var loaded = JsonSerializer.Deserialize<UiPreferences>(File.ReadAllText(_prefsPath), JsonDefaults.Options);
                if (loaded != null) return loaded;
            }
        }
        catch
        {
            // Use default prefs
        }
        return new UiPreferences();
    }

    private void SaveUiPreferences()
    {
        try
        {
            File.WriteAllText(_prefsPath, JsonSerializer.Serialize(_prefs, JsonDefaults.Options));
        }
        catch (Exception ex)
        {
            AppendLog("warn", $"Could not save UI preferences: {ex.Message}");
        }
    }

    private void BuildUi()
    {
        // Header bar
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 72,
            BackColor = Color.White,
            Padding = new Padding(18, 12, 18, 12)
        };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(224, 228, 234));
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };

        var titleLbl = new Label
        {
            Text = "WhatsApp Email Bot",
            Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            ForeColor = Color.FromArgb(20, 35, 45),
            AutoSize = true,
            Location = new Point(18, 10)
        };

        _lblStatusDot.Text = "●";
        _lblStatusDot.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        _lblStatusDot.ForeColor = Color.Gray;
        _lblStatusDot.AutoSize = true;
        _lblStatusDot.Location = new Point(18, 39);

        _lblStatusText.Text = "Stopped";
        _lblStatusText.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        _lblStatusText.ForeColor = Color.FromArgb(80, 90, 100);
        _lblStatusText.AutoSize = true;
        _lblStatusText.Location = new Point(38, 41);

        _lblMetaText.Text = "Waiting for initialization...";
        _lblMetaText.Font = new Font("Segoe UI", 9F);
        _lblMetaText.ForeColor = Color.FromArgb(110, 120, 130);
        _lblMetaText.AutoSize = true;
        _lblMetaText.Location = new Point(220, 42);

        var headerButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 6, 0, 0)
        };

        _btnStartStop.Text = "▶ Start Bot";
        _btnStartStop.Width = 122;
        _btnStartStop.Height = 36;
        _btnStartStop.BackColor = Color.FromArgb(18, 140, 126);
        _btnStartStop.ForeColor = Color.White;
        _btnStartStop.FlatStyle = FlatStyle.Flat;
        _btnStartStop.FlatAppearance.BorderSize = 0;
        _btnStartStop.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        _btnStartStop.Cursor = Cursors.Hand;
        _btnStartStop.Click += (_, _) => ToggleBot();

        _btnCheckNow.Text = "🔄 Check Now";
        _btnCheckNow.Width = 115;
        _btnCheckNow.Height = 36;
        _btnCheckNow.Enabled = false;
        _btnCheckNow.FlatStyle = FlatStyle.Flat;
        _btnCheckNow.BackColor = Color.FromArgb(240, 243, 247);
        _btnCheckNow.ForeColor = Color.FromArgb(30, 40, 50);
        _btnCheckNow.FlatAppearance.BorderColor = Color.FromArgb(210, 216, 224);
        _btnCheckNow.Cursor = Cursors.Hand;
        _btnCheckNow.Margin = new Padding(8, 3, 0, 0);
        _btnCheckNow.Click += (_, _) => _bridge.SendCommand("poll_now");

        _btnHideTray.Text = "Hide to Tray";
        _btnHideTray.Width = 105;
        _btnHideTray.Height = 36;
        _btnHideTray.FlatStyle = FlatStyle.Flat;
        _btnHideTray.BackColor = Color.FromArgb(240, 243, 247);
        _btnHideTray.ForeColor = Color.FromArgb(30, 40, 50);
        _btnHideTray.FlatAppearance.BorderColor = Color.FromArgb(210, 216, 224);
        _btnHideTray.Cursor = Cursors.Hand;
        _btnHideTray.Margin = new Padding(8, 3, 0, 0);
        _btnHideTray.Click += (_, _) => HideToTray(showTip: true);

        headerButtons.Controls.Add(_btnStartStop);
        headerButtons.Controls.Add(_btnCheckNow);
        headerButtons.Controls.Add(_btnHideTray);

        header.Controls.Add(titleLbl);
        header.Controls.Add(_lblStatusDot);
        header.Controls.Add(_lblStatusText);
        header.Controls.Add(_lblMetaText);
        header.Controls.Add(headerButtons);

        // Tabs
        var tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new Point(16, 8)
        };

        tabs.TabPages.Add(BuildDashboardTab());
        tabs.TabPages.Add(BuildAccountsTab());
        tabs.TabPages.Add(BuildSettingsTab());

        Controls.Add(tabs);
        Controls.Add(header);
    }

    private TabPage BuildDashboardTab()
    {
        var page = new TabPage("Dashboard")
        {
            BackColor = Color.FromArgb(245, 247, 250),
            Padding = new Padding(12)
        };

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // QR Code Panel (visible only during QR pairing)
        _qrPanel.Width = 290;
        _qrPanel.Dock = DockStyle.Fill;
        _qrPanel.BackColor = Color.White;
        _qrPanel.Padding = new Padding(14);
        _qrPanel.Margin = new Padding(0, 0, 12, 0);
        _qrPanel.BorderStyle = BorderStyle.FixedSingle;
        _qrPanel.Visible = false;

        var qrTitle = new Label
        {
            Text = "Link WhatsApp",
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = Color.FromArgb(18, 140, 126),
            Dock = DockStyle.Top,
            Height = 28
        };

        _picQr.Size = new Size(256, 256);
        _picQr.SizeMode = PictureBoxSizeMode.Zoom;
        _picQr.BackColor = Color.White;
        _picQr.Dock = DockStyle.Top;

        var qrHelp = new Label
        {
            Text = "1. Open WhatsApp on your phone\n2. Tap Menu (⋮) → Linked Devices\n3. Tap Link a Device and scan this code",
            Dock = DockStyle.Top,
            Height = 76,
            Padding = new Padding(0, 10, 0, 0),
            ForeColor = Color.FromArgb(70, 80, 90)
        };

        _qrPanel.Controls.Add(qrHelp);
        _qrPanel.Controls.Add(_picQr);
        _qrPanel.Controls.Add(qrTitle);

        // Right split: Recent forwarded emails + Live log
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterDistance = 230,
            Panel1MinSize = 140,
            Panel2MinSize = 140
        };

        // Top: Forwarded Emails
        var emailsCard = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(12),
            BorderStyle = BorderStyle.FixedSingle
        };
        var emailsHeader = new Label
        {
            Text = "Recent Forwarded Emails",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Dock = DockStyle.Top,
            Height = 26
        };
        _lvEmails.Dock = DockStyle.Fill;
        _lvEmails.View = View.Details;
        _lvEmails.FullRowSelect = true;
        _lvEmails.GridLines = true;
        _lvEmails.Columns.Add("Time", 80);
        _lvEmails.Columns.Add("Account", 140);
        _lvEmails.Columns.Add("From", 220);
        _lvEmails.Columns.Add("Subject", 380);
        emailsCard.Controls.Add(_lvEmails);
        emailsCard.Controls.Add(emailsHeader);
        split.Panel1.Controls.Add(emailsCard);

        // Bottom: Live Activity Log
        var logCard = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(12),
            BorderStyle = BorderStyle.FixedSingle
        };
        var logTop = new Panel { Dock = DockStyle.Top, Height = 30 };
        var logHeader = new Label
        {
            Text = "Live Activity Log",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(0, 4)
        };
        var btnClearLog = new Button
        {
            Text = "Clear Log",
            Dock = DockStyle.Right,
            Width = 85,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(240, 243, 247)
        };
        btnClearLog.Click += (_, _) => _rtbLog.Clear();
        logTop.Controls.Add(logHeader);
        logTop.Controls.Add(btnClearLog);

        _rtbLog.Dock = DockStyle.Fill;
        _rtbLog.ReadOnly = true;
        _rtbLog.BackColor = Color.FromArgb(28, 30, 38);
        _rtbLog.ForeColor = Color.FromArgb(228, 232, 240);
        _rtbLog.Font = new Font("Consolas", 9.5F);
        _rtbLog.BorderStyle = BorderStyle.None;
        _rtbLog.WordWrap = true;

        logCard.Controls.Add(_rtbLog);
        logCard.Controls.Add(logTop);
        split.Panel2.Controls.Add(logCard);

        rootLayout.Controls.Add(_qrPanel, 0, 0);
        rootLayout.Controls.Add(split, 1, 0);
        page.Controls.Add(rootLayout);
        return page;
    }

    private TabPage BuildAccountsTab()
    {
        var page = new TabPage("Email Accounts")
        {
            BackColor = Color.FromArgb(245, 247, 250),
            Padding = new Padding(14)
        };

        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(16),
            BorderStyle = BorderStyle.FixedSingle
        };

        var infoLbl = new Label
        {
            Text = "Manage the email accounts monitored by the bot. For Gmail with 2-Step Verification, use a 16-character App Password.",
            Dock = DockStyle.Top,
            Height = 28,
            ForeColor = Color.FromArgb(90, 100, 110)
        };

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(0, 4, 0, 6)
        };

        var btnAdd = MakeActionButton("➕ Add Account", Color.FromArgb(18, 140, 126), Color.White, 130);
        var btnEdit = MakeActionButton("✏️ Edit Selected", Color.FromArgb(240, 243, 247), Color.FromArgb(30, 40, 50), 130);
        var btnRemove = MakeActionButton("🗑️ Remove Selected", Color.FromArgb(253, 237, 237), Color.FromArgb(180, 40, 40), 145);

        btnAdd.Click += (_, _) => AddAccount();
        btnEdit.Click += (_, _) => EditSelectedAccount();
        btnRemove.Click += (_, _) => RemoveSelectedAccount();

        toolbar.Controls.Add(btnAdd);
        toolbar.Controls.Add(btnEdit);
        toolbar.Controls.Add(btnRemove);

        _lvAccounts.Dock = DockStyle.Fill;
        _lvAccounts.View = View.Details;
        _lvAccounts.FullRowSelect = true;
        _lvAccounts.GridLines = true;
        _lvAccounts.Columns.Add("Label", 180);
        _lvAccounts.Columns.Add("Email Address", 280);
        _lvAccounts.Columns.Add("IMAP Server", 220);
        _lvAccounts.Columns.Add("Password", 140);
        _lvAccounts.DoubleClick += (_, _) => EditSelectedAccount();

        card.Controls.Add(_lvAccounts);
        card.Controls.Add(toolbar);
        card.Controls.Add(infoLbl);
        page.Controls.Add(card);
        return page;
    }

    private TabPage BuildSettingsTab()
    {
        var page = new TabPage("Settings & Background")
        {
            BackColor = Color.FromArgb(245, 247, 250),
            Padding = new Padding(14),
            AutoScroll = true
        };

        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true
        };

        // Section 1: WhatsApp Delivery & Polling
        var grpDelivery = new GroupBox
        {
            Text = "WhatsApp Delivery & Polling",
            Width = 860,
            Height = 250,
            Padding = new Padding(14),
            BackColor = Color.White
        };

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 5
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        tbl.Controls.Add(MakeSettingLabel("WhatsApp Phone Number:"), 0, 0);
        _txtNumber.Dock = DockStyle.Fill;
        _txtNumber.PlaceholderText = "5511999998888 (country code + number)";
        tbl.Controls.Add(_txtNumber, 1, 0);
        tbl.Controls.Add(MakeHintLabel("Fallback target if no Group Name is set"), 2, 0);

        tbl.Controls.Add(MakeSettingLabel("WhatsApp Group Name:"), 0, 1);
        _cmbGroup.Dock = DockStyle.Fill;
        _cmbGroup.DropDownStyle = ComboBoxStyle.DropDown;
        tbl.Controls.Add(_cmbGroup, 1, 1);

        _btnLoadGroups.Text = "🔄 Load My Groups";
        _btnLoadGroups.Width = 145;
        _btnLoadGroups.Height = 28;
        _btnLoadGroups.FlatStyle = FlatStyle.Flat;
        _btnLoadGroups.BackColor = Color.FromArgb(240, 243, 247);
        _btnLoadGroups.Click += (_, _) => _bridge.SendCommand("list_groups");
        tbl.Controls.Add(_btnLoadGroups, 2, 1);

        tbl.Controls.Add(MakeSettingLabel("Check Interval (seconds):"), 0, 2);
        _numPollSeconds.Minimum = 15;
        _numPollSeconds.Maximum = 86400;
        _numPollSeconds.Value = 120;
        _numPollSeconds.Width = 120;
        tbl.Controls.Add(_numPollSeconds, 1, 2);
        tbl.Controls.Add(MakeHintLabel("Minimum 15 seconds (recommended: 60–120s)"), 2, 2);

        tbl.Controls.Add(MakeSettingLabel("Max Emails per Check:"), 0, 3);
        _numMaxEmails.Minimum = 1;
        _numMaxEmails.Maximum = 50;
        _numMaxEmails.Value = 5;
        _numMaxEmails.Width = 120;
        tbl.Controls.Add(_numMaxEmails, 1, 3);
        tbl.Controls.Add(MakeHintLabel("Limits flood if inbox has many unread emails"), 2, 3);

        var btnSave = MakeActionButton("💾 Save Settings", Color.FromArgb(18, 140, 126), Color.White, 145);
        btnSave.Click += (_, _) => SaveSettingsFromForm();
        _lblSaveStatus.AutoSize = true;
        _lblSaveStatus.ForeColor = Color.FromArgb(18, 140, 126);
        _lblSaveStatus.Padding = new Padding(0, 6, 0, 0);
        tbl.Controls.Add(btnSave, 1, 4);
        tbl.Controls.Add(_lblSaveStatus, 2, 4);

        for (int i = 0; i < 5; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        grpDelivery.Controls.Add(tbl);

        // Section 2: Background & Windows Startup
        var grpBackground = new GroupBox
        {
            Text = "Background & Windows Startup",
            Width = 860,
            Height = 145,
            Padding = new Padding(14),
            Margin = new Padding(0, 12, 0, 0),
            BackColor = Color.White
        };

        var bgLayout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false
        };

        _chkMinimizeToTray.Text = "Keep running in System Tray when closing window (X)";
        _chkMinimizeToTray.AutoSize = true;
        _chkMinimizeToTray.Checked = _prefs.MinimizeToTrayOnClose;
        _chkMinimizeToTray.CheckedChanged += (_, _) =>
        {
            _prefs.MinimizeToTrayOnClose = _chkMinimizeToTray.Checked;
            SaveUiPreferences();
        };

        _chkRunAtStartup.Text = "Run automatically in background when Windows starts";
        _chkRunAtStartup.AutoSize = true;
        _chkRunAtStartup.Margin = new Padding(3, 8, 3, 10);
        _suppressStartupToggle = true;
        _chkRunAtStartup.Checked = IsStartupEnabled();
        _suppressStartupToggle = false;
        _chkRunAtStartup.CheckedChanged += (_, _) =>
        {
            if (_suppressStartupToggle) return;
            SetStartupEnabled(_chkRunAtStartup.Checked);
        };

        var btnShortcut = MakeActionButton("📌 Create Desktop Shortcut", Color.FromArgb(240, 243, 247), Color.FromArgb(30, 40, 50), 210);
        btnShortcut.Click += (_, _) => CreateDesktopShortcut();

        bgLayout.Controls.Add(_chkMinimizeToTray);
        bgLayout.Controls.Add(_chkRunAtStartup);
        bgLayout.Controls.Add(btnShortcut);
        grpBackground.Controls.Add(bgLayout);

        // Section 3: Session Maintenance
        var grpSession = new GroupBox
        {
            Text = "WhatsApp Session & History",
            Width = 860,
            Height = 90,
            Padding = new Padding(14),
            Margin = new Padding(0, 12, 0, 0),
            BackColor = Color.White
        };

        var sessionFlow = new FlowLayoutPanel { Dock = DockStyle.Fill };
        var btnUnlink = MakeActionButton("🔗 Unlink / Change WhatsApp Phone", Color.FromArgb(253, 237, 237), Color.FromArgb(180, 40, 40), 255);
        var btnResetUid = MakeActionButton("🔁 Reset Seen-Emails History", Color.FromArgb(240, 243, 247), Color.FromArgb(30, 40, 50), 220);

        btnUnlink.Click += (_, _) =>
        {
            if (MessageBox.Show(this,
                "Disconnect and remove the saved WhatsApp login? You will need to scan a new QR code on next start.",
                "Unlink WhatsApp",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _bridge.SendCommand("reset_whatsapp");
            }
        };

        btnResetUid.Click += (_, _) =>
        {
            if (MessageBox.Show(this,
                "Reset state.json? On the next poll, up to 'Max Emails per Check' recent unread emails per account will be forwarded again.",
                "Reset Seen-Emails History",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _bridge.SendCommand("reset_uid_state");
            }
        };

        sessionFlow.Controls.Add(btnUnlink);
        sessionFlow.Controls.Add(btnResetUid);
        grpSession.Controls.Add(sessionFlow);

        stack.Controls.Add(grpDelivery);
        stack.Controls.Add(grpBackground);
        stack.Controls.Add(grpSession);
        page.Controls.Add(stack);
        return page;
    }

    private void SetupTray()
    {
        var menu = new ContextMenuStrip();
        var openItem = new ToolStripMenuItem("Open Dashboard");
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);
        openItem.Click += (_, _) => RestoreFromTray();

        _trayToggleItem.Text = "Start Bot";
        _trayToggleItem.Click += (_, _) => ToggleBot();

        _trayCheckItem.Text = "Check Emails Now";
        _trayCheckItem.Enabled = false;
        _trayCheckItem.Click += (_, _) => _bridge.SendCommand("poll_now");

        var exitItem = new ToolStripMenuItem("Exit Completely");
        exitItem.Click += (_, _) => ExitApplication();

        menu.Items.Add(openItem);
        menu.Items.Add(_trayToggleItem);
        menu.Items.Add(_trayCheckItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _trayIcon.Icon = Icon;
        _trayIcon.Text = "WhatsApp Email Bot (Stopped)";
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.Visible = true;
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
    }

    private void WireBridgeEvents()
    {
        _bridge.OnConfigReceived += cfg =>
        {
            RunOnUi(() =>
            {
                _config = cfg;
                RefreshAccountsList();
                _txtNumber.Text = cfg.MyNumber;
                _cmbGroup.Text = cfg.GroupName;
                _numPollSeconds.Value = Math.Clamp(cfg.PollIntervalMs / 1000, 15, 86400);
                _numMaxEmails.Value = Math.Clamp(cfg.MaxEmailsPerPoll, 1, 50);
            });
        };

        _bridge.OnStatusChanged += status =>
        {
            RunOnUi(() =>
            {
                _status = status;
                ApplyStatusToUi(status);
            });
        };

        _bridge.OnQrReceived += matrix =>
        {
            RunOnUi(() =>
            {
                var old = _picQr.Image;
                _picQr.Image = RenderQrBitmap(matrix);
                old?.Dispose();
                _qrPanel.Visible = true;
            });
        };

        _bridge.OnLogReceived += (level, message) =>
        {
            RunOnUi(() => AppendLog(level, message));
        };

        _bridge.OnEmailForwarded += item =>
        {
            RunOnUi(() =>
            {
                var lvi = new ListViewItem(item.Time);
                lvi.SubItems.Add(item.AccountLabel);
                lvi.SubItems.Add(item.From);
                lvi.SubItems.Add(item.Subject);
                _lvEmails.Items.Insert(0, lvi);
                while (_lvEmails.Items.Count > 100)
                {
                    _lvEmails.Items.RemoveAt(_lvEmails.Items.Count - 1);
                }
            });
        };

        _bridge.OnGroupsReceived += groups =>
        {
            RunOnUi(() =>
            {
                var current = _cmbGroup.Text;
                _cmbGroup.Items.Clear();
                foreach (var g in groups)
                {
                    _cmbGroup.Items.Add(g.Subject);
                }
                _cmbGroup.Text = current;
                _cmbGroup.DroppedDown = groups.Count > 0;
                AppendLog("info", $"Loaded {groups.Count} WhatsApp group(s).");
            });
        };

        _bridge.OnErrorNotice += msg =>
        {
            RunOnUi(() =>
            {
                AppendLog("error", msg);
                if (Visible)
                {
                    MessageBox.Show(this, msg, "WhatsApp Email Bot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            });
        };

        _bridge.OnProcessExited += code =>
        {
            RunOnUi(() =>
            {
                if (!_isExiting)
                {
                    AppendLog("error", $"Background Node process exited unexpectedly (code {code}).");
                    ApplyStatusToUi(new BotStatus { BotRunning = false, WaState = "stopped" });
                }
            });
        };
    }

    private void ApplyStatusToUi(BotStatus s)
    {
        var (dotColor, statusLabel) = s.WaState switch
        {
            "open" => (Color.FromArgb(24, 160, 88), s.IsPolling ? "Running — Checking Emails..." : "Running — Connected"),
            "qr" => (Color.FromArgb(217, 130, 0), "Scan QR Code in Dashboard"),
            "connecting" or "reconnecting" => (Color.FromArgb(217, 130, 0), s.WaState == "reconnecting" ? "Reconnecting..." : "Connecting..."),
            "logged_out" => (Color.FromArgb(200, 45, 45), "Logged Out — Re-link Required"),
            _ => (Color.FromArgb(130, 140, 150), s.BotRunning ? "Starting..." : "Stopped")
        };

        _lblStatusDot.ForeColor = dotColor;
        _lblStatusText.Text = statusLabel;
        _lblMetaText.Text =
            $"Account: {(string.IsNullOrEmpty(s.AccountJid) ? "Not connected" : s.AccountJid)}  |  " +
            $"Last check: {s.LastCheckTime ?? "Never"}  |  Forwarded: {s.TotalForwarded}";

        _btnStartStop.Text = s.BotRunning ? "⏹ Stop Bot" : "▶ Start Bot";
        _btnStartStop.BackColor = s.BotRunning ? Color.FromArgb(196, 55, 55) : Color.FromArgb(18, 140, 126);
        _btnCheckNow.Enabled = s.BotRunning && s.WaState == "open" && !s.IsPolling;

        _trayToggleItem.Text = s.BotRunning ? "Stop Bot" : "Start Bot";
        _trayCheckItem.Enabled = _btnCheckNow.Enabled;
        _trayIcon.Text = $"WhatsApp Email Bot — {(s.WaState == "open" ? "Connected" : statusLabel)}"
            .Length > 63
            ? "WhatsApp Email Bot"
            : $"WhatsApp Email Bot — {(s.WaState == "open" ? "Connected" : statusLabel)}";

        if (s.WaState != "qr")
        {
            _qrPanel.Visible = false;
        }
    }

    private void ToggleBot()
    {
        _bridge.SendCommand(_status.BotRunning ? "stop_bot" : "start_bot");
    }

    private void RefreshAccountsList()
    {
        _lvAccounts.Items.Clear();
        foreach (var acc in _config.Accounts)
        {
            var lvi = new ListViewItem(acc.Label);
            lvi.SubItems.Add(acc.Email);
            lvi.SubItems.Add($"{acc.Host}:{acc.Port}");
            lvi.SubItems.Add(string.IsNullOrEmpty(acc.Password) ? "(empty)" : "••••••••••••");
            _lvAccounts.Items.Add(lvi);
        }
    }

    private void AddAccount()
    {
        using var dlg = new AccountDialog();
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _config.Accounts.Add(dlg.Account);
            _bridge.SendCommand("save_config", _config);
        }
    }

    private void EditSelectedAccount()
    {
        if (_lvAccounts.SelectedIndices.Count == 0)
        {
            MessageBox.Show(this, "Select an account to edit first.", "Email Accounts", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        int idx = _lvAccounts.SelectedIndices[0];
        using var dlg = new AccountDialog(_config.Accounts[idx]);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _config.Accounts[idx] = dlg.Account;
            _bridge.SendCommand("save_config", _config);
        }
    }

    private void RemoveSelectedAccount()
    {
        if (_lvAccounts.SelectedIndices.Count == 0)
        {
            MessageBox.Show(this, "Select an account to remove first.", "Email Accounts", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        int idx = _lvAccounts.SelectedIndices[0];
        var acc = _config.Accounts[idx];
        if (MessageBox.Show(this, $"Remove \"{acc.Label}\" ({acc.Email})?", "Confirm Removal", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            _config.Accounts.RemoveAt(idx);
            _bridge.SendCommand("save_config", _config);
        }
    }

    private void SaveSettingsFromForm()
    {
        _config.MyNumber = _txtNumber.Text.Trim();
        _config.GroupName = _cmbGroup.Text.Trim();
        _config.PollIntervalMs = (int)_numPollSeconds.Value * 1000;
        _config.MaxEmailsPerPoll = (int)_numMaxEmails.Value;

        _bridge.SendCommand("save_config", _config);
        _lblSaveStatus.Text = $"Saved at {DateTime.Now:HH:mm:ss}";
    }

    private void AppendLog(string level, string message)
    {
        var color = level switch
        {
            "error" => Color.FromArgb(255, 118, 118),
            "warn" => Color.FromArgb(255, 209, 102),
            _ => Color.FromArgb(224, 230, 240)
        };

        var line = $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}";
        _rtbLog.SelectionStart = _rtbLog.TextLength;
        _rtbLog.SelectionLength = 0;
        _rtbLog.SelectionColor = color;
        _rtbLog.AppendText(line);

        if (_rtbLog.Lines.Length > 500)
        {
            _rtbLog.Select(0, _rtbLog.GetFirstCharIndexFromLine(100));
            _rtbLog.SelectedText = "";
        }

        _rtbLog.SelectionStart = _rtbLog.TextLength;
        _rtbLog.ScrollToCaret();
    }

    public static Bitmap RenderQrBitmap(string[] matrix)
    {
        int size = matrix.Length;
        const int quiet = 4;
        const int scale = 8;
        int dim = (size + quiet * 2) * scale;

        var bmp = new Bitmap(dim, dim);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.Clear(Color.White);

        for (int r = 0; r < size; r++)
        {
            var row = matrix[r];
            for (int c = 0; c < row.Length; c++)
            {
                if (row[c] == '1')
                {
                    g.FillRectangle(Brushes.Black, (c + quiet) * scale, (r + quiet) * scale, scale, scale);
                }
            }
        }

        return bmp;
    }

    private static bool IsStartupEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            return key?.GetValue(RunRegistryName) != null;
        }
        catch
        {
            return false;
        }
    }

    private void SetStartupEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunRegistryPath);

            if (enabled)
            {
                var exePath = Environment.ProcessPath ?? Path.Combine(_bridge.ProjectRoot, "WhatsAppEmailBot.exe");
                key.SetValue(RunRegistryName, $"\"{exePath}\" --minimized");
                AppendLog("info", "Enabled Windows startup (runs minimized in System Tray).");
            }
            else
            {
                key.DeleteValue(RunRegistryName, throwOnMissingValue: false);
                AppendLog("info", "Disabled Windows startup.");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not update Windows startup setting: {ex.Message}", "Startup", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void CreateDesktopShortcut()
    {
        try
        {
            var exePath = Environment.ProcessPath ?? Path.Combine(_bridge.ProjectRoot, "WhatsAppEmailBot.exe");
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var lnkPath = Path.Combine(desktop, "WhatsApp Email Bot.lnk");

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                throw new InvalidOperationException("WScript.Shell COM object is unavailable.");
            }

            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic shortcut = shell.CreateShortcut(lnkPath);
                shortcut.TargetPath = exePath;
                shortcut.WorkingDirectory = _bridge.ProjectRoot;
                shortcut.IconLocation = $"{exePath},0";
                shortcut.Description = "WhatsApp Email Bot";
                shortcut.Save();
                Marshal.FinalReleaseComObject(shortcut);
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }

            AppendLog("info", $"Created Desktop shortcut: {lnkPath}");
            MessageBox.Show(this, $"Desktop shortcut created:\n{lnkPath}", "Shortcut Created", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not create shortcut: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }
        Activate();
    }

    private void HideToTray(bool showTip)
    {
        ShowInTaskbar = false;
        Hide();
        if (showTip && !_trayHintShown)
        {
            _trayHintShown = true;
            _trayIcon.ShowBalloonTip(
                2500,
                "WhatsApp Email Bot",
                "Still running in the background. Double-click the tray icon to reopen.",
                ToolTipIcon.Info);
        }
    }

    private void OnMainFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && !_isExiting && _prefs.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            HideToTray(showTip: true);
            return;
        }

        _trayIcon.Visible = false;
        _trayIcon.Dispose();
    }

    private void ExitApplication()
    {
        _isExiting = true;
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        Close();
        Application.Exit();
    }

    private void RunOnUi(Action action)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(action); } catch { /* Form disposed */ }
            return;
        }
        action();
    }

    private static Button MakeActionButton(string text, Color back, Color fore, int width) => new()
    {
        Text = text,
        Width = width,
        Height = 32,
        BackColor = back,
        ForeColor = fore,
        FlatStyle = FlatStyle.Flat,
        Cursor = Cursors.Hand,
        Margin = new Padding(0, 0, 8, 0)
    };

    private static Label MakeSettingLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Padding = new Padding(0, 4, 0, 0)
    };

    private static Label MakeHintLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        ForeColor = Color.FromArgb(115, 125, 135),
        Padding = new Padding(8, 4, 0, 0)
    };
}
