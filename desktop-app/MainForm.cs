using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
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
    private bool _suppressFilterDirty;
    private bool _filtersDirty;
    private bool _showingFilteredFeed;
    private int _selectedTabIndex;
    private int _lastForwardedCount;
    private int _lastFilteredCount;

    private readonly List<ForwardedEmailItem> _allForwarded = new();
    private readonly List<FilteredEmailItem> _allFiltered = new();

    // Timers
    private readonly System.Windows.Forms.Timer _countdownTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _kpiFlashTimer = new() { Interval = 900 };
    private readonly System.Windows.Forms.Timer _testFallbackTimer = new() { Interval = 350 };
    private FilterTestResult? _pendingFallbackTest;

    // Header banner controls
    private readonly Label _lblHeaderStatusDot = new();
    private readonly Label _lblHeaderStatusText = new();
    private readonly Label _lblHeaderMetaText = new();
    private readonly Button _btnStartStop;
    private readonly Button _btnCheckNow;
    private readonly Button _btnHideTray;

    // Navigation bar & pages
    private readonly Panel _navBar = new();
    private readonly Button[] _navButtons = new Button[4];
    private readonly Panel[] _tabPages = new Panel[4];

    // Dashboard KPI cards
    private readonly PillBadge _kpiStatusPill = new();
    private readonly Label _kpiStatusSub = new();
    private readonly Label _kpiForwardedValue = new();
    private readonly Label _kpiForwardedSub = new();
    private readonly Label _kpiFilteredValue = new();
    private readonly Label _kpiFilteredSub = new();
    private readonly Label _kpiCountdownValue = new();
    private readonly Label _kpiCountdownSub = new();

    // Dashboard QR & feeds
    private readonly RoundedCardPanel _qrPanel = new();
    private readonly PictureBox _picQr = new();
    private readonly Button _btnFeedForwarded;
    private readonly Button _btnFeedFiltered;
    private readonly Button _btnAllowVip;
    private readonly TextBox _txtFeedSearch = new();
    private readonly ListView _lvForwarded = new();
    private readonly ListView _lvFiltered = new();
    private readonly RichTextBox _rtbLog = new();
    private readonly Label _lblLogCount = new();
    private int _logLineCount;

    // Email Filters tab controls
    private readonly CheckBox _chkFilterEnabled = new();
    private readonly CheckBox _chkFilterPromotions = new();
    private readonly CheckBox _chkFilterNewsletters = new();
    private readonly CheckBox _chkFilterSocial = new();
    private readonly CheckBox _chkFilterNoReply = new();
    private readonly TextBox _txtBlockedSenders = new();
    private readonly TextBox _txtBlockedSubjects = new();
    private readonly TextBox _txtVipSenders = new();
    private readonly TextBox _txtVipKeywords = new();
    private readonly Label _lblFilterSaveStatus = new();
    private readonly Button _btnSaveFilters;
    private readonly TextBox _txtTestSender = new();
    private readonly TextBox _txtTestSubject = new();
    private readonly TextBox _txtTestSnippet = new();
    private readonly Button _btnTestFilter;
    private readonly PillBadge _lblTestResultBadge = new();

    // Accounts controls
    private readonly ListView _lvAccounts = new();

    // Settings controls
    private readonly TextBox _txtNumber = new();
    private readonly ComboBox _cmbGroup = new();
    private readonly Button _btnLoadGroups;
    private readonly NumericUpDown _numPollSeconds = new();
    private readonly NumericUpDown _numMaxEmails = new();
    private readonly Label _lblSaveStatus = new();
    private readonly CheckBox _chkMinimizeToTray = new();
    private readonly CheckBox _chkRunAtStartup = new();

    // Tray controls
    private readonly NotifyIcon _trayIcon = new();
    private readonly ToolStripMenuItem _trayToggleItem = new();
    private readonly ToolStripMenuItem _trayCheckItem = new();

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set => SelectTab(value);
    }

    public MainForm(NodeBridge bridge, bool startMinimized)
    {
        _bridge = bridge;
        _startMinimized = startMinimized;
        _prefsPath = Path.Combine(_bridge.ProjectRoot, "ui-prefs.json");
        _prefs = LoadUiPreferences();

        Text = "WhatsApp Email Bot";
        Size = new Size(1080, 740);
        MinimumSize = new Size(920, 640);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5F);
        BackColor = Theme.CanvasBg;
        Icon = LoadAppIcon();

        // Pre-create styled buttons
        _btnStartStop = Theme.MakeButton("▶  Start Bot", Color.White, Theme.HeaderDark, 134, 36, bold: true);
        _btnCheckNow = Theme.MakeButton("🔄 Check Now", Color.FromArgb(224, 244, 240), Theme.HeaderDark, 132, 36, Color.FromArgb(167, 224, 214));
        _btnHideTray = Theme.MakeButton("Hide to Tray", Color.FromArgb(20, 108, 97), Color.White, 114, 36, Color.FromArgb(45, 160, 146));

        _btnFeedForwarded = Theme.MakeButton("Forwarded (0)", Theme.EmeraldPrimary, Color.White, 136, 30, bold: true);
        _btnFeedFiltered = Theme.MakeButton("Filtered / Blocked (0)", Theme.SecondaryBtnBg, Theme.TextSecondary, 168, 30, Theme.SecondaryBtnBorder);
        _btnAllowVip = Theme.MakeButton("✓ Allow Sender (VIP)", Theme.EmeraldSoftBg, Theme.EmeraldSoftText, 160, 30, Theme.EmeraldSoftBorder, bold: true);

        _btnSaveFilters = Theme.MakeButton("💾 Save Filter Rules", Theme.EmeraldPrimary, Color.White, 160, 36, bold: true);
        _btnTestFilter = Theme.MakeButton("▶ Test Rule", Color.FromArgb(37, 99, 235), Color.White, 118, 34, bold: true);
        _btnLoadGroups = Theme.MakeButton("🔄 Load My Groups", Theme.SecondaryBtnBg, Theme.TextPrimary, 150, 30, Theme.SecondaryBtnBorder);

        BuildUi();
        SetupTray();
        SetupTimers();
        WireBridgeEvents();
        SelectTab(0);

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

    private void SetupTimers()
    {
        _countdownTimer.Tick += (_, _) => UpdateCountdownDisplay();
        _countdownTimer.Start();

        _kpiFlashTimer.Tick += (_, _) =>
        {
            _kpiFlashTimer.Stop();
            _kpiForwardedValue.ForeColor = Theme.HeaderDark;
            _kpiFilteredValue.ForeColor = Theme.AmberSoftText;
        };

        _testFallbackTimer.Tick += (_, _) =>
        {
            _testFallbackTimer.Stop();
            if (_pendingFallbackTest != null)
            {
                ApplyFilterTestResult(_pendingFallbackTest, isLocalPreview: true);
                _pendingFallbackTest = null;
            }
        };
    }

    private void BuildUi()
    {
        var header = BuildHeaderBanner();
        var nav = BuildNavigationBar();

        var pageHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.CanvasBg
        };

        _tabPages[0] = BuildDashboardPage();
        _tabPages[1] = BuildFiltersPage();
        _tabPages[2] = BuildAccountsPage();
        _tabPages[3] = BuildSettingsPage();

        foreach (var page in _tabPages)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            pageHost.Controls.Add(page);
        }

        Controls.Add(pageHost);
        Controls.Add(nav);
        Controls.Add(header);
    }

    private Panel BuildHeaderBanner()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            Padding = new Padding(20, 12, 20, 12)
        };
        header.Paint += (_, e) => Theme.PaintTealBanner(e.Graphics, header.ClientRectangle);

        var leftInfo = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        };

        var titleLbl = new Label
        {
            Text = "WhatsApp Email Bot",
            Font = new Font("Segoe UI", 14.5F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(0, 2)
        };

        _lblHeaderStatusDot.Text = "●";
        _lblHeaderStatusDot.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
        _lblHeaderStatusDot.ForeColor = Color.FromArgb(203, 213, 225);
        _lblHeaderStatusDot.BackColor = Color.Transparent;
        _lblHeaderStatusDot.AutoSize = true;
        _lblHeaderStatusDot.Location = new Point(1, 31);

        _lblHeaderStatusText.Text = "Stopped";
        _lblHeaderStatusText.Font = new Font("Segoe UI", 9.25F, FontStyle.Bold);
        _lblHeaderStatusText.ForeColor = Color.White;
        _lblHeaderStatusText.BackColor = Color.Transparent;
        _lblHeaderStatusText.AutoSize = true;
        _lblHeaderStatusText.Location = new Point(20, 32);

        _lblHeaderMetaText.Text = "Ready to connect";
        _lblHeaderMetaText.Font = new Font("Segoe UI", 8.75F);
        _lblHeaderMetaText.ForeColor = Theme.HeaderSubtext;
        _lblHeaderMetaText.BackColor = Color.Transparent;
        _lblHeaderMetaText.AutoSize = true;
        _lblHeaderMetaText.Location = new Point(200, 33);

        leftInfo.Controls.Add(titleLbl);
        leftInfo.Controls.Add(_lblHeaderStatusDot);
        leftInfo.Controls.Add(_lblHeaderStatusText);
        leftInfo.Controls.Add(_lblHeaderMetaText);

        var headerButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 0)
        };

        _btnStartStop.Click += (_, _) => ToggleBot();

        _btnCheckNow.Enabled = false;
        _btnCheckNow.Margin = new Padding(4, 0, 8, 0);
        _btnCheckNow.Click += (_, _) => _bridge.SendCommand("poll_now");

        _btnHideTray.Margin = new Padding(0);
        _btnHideTray.Click += (_, _) => HideToTray(showTip: true);

        headerButtons.Controls.Add(_btnStartStop);
        headerButtons.Controls.Add(_btnCheckNow);
        headerButtons.Controls.Add(_btnHideTray);

        header.Controls.Add(leftInfo);
        header.Controls.Add(headerButtons);
        return header;
    }

    private Panel BuildNavigationBar()
    {
        _navBar.Dock = DockStyle.Top;
        _navBar.Height = 46;
        _navBar.BackColor = Color.White;
        _navBar.Padding = new Padding(16, 0, 16, 0);
        _navBar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.CardBorder, 1f);
            e.Graphics.DrawLine(pen, 0, _navBar.Height - 1, _navBar.Width, _navBar.Height - 1);
        };

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.White
        };

        string[] titles =
        [
            "📊  Dashboard",
            "🛡️  Email Filters",
            "📧  Email Accounts",
            "⚙️  Settings & Background"
        ];
        int[] widths = [145, 155, 175, 235];

        for (int i = 0; i < titles.Length; i++)
        {
            int tabIdx = i;
            var btn = new Button
            {
                Text = titles[i],
                Width = widths[i],
                Height = 45,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = Theme.TextSecondary,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 4, 0),
                UseVisualStyleBackColor = false,
                UseMnemonic = false
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Theme.RowStripe;
            btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 232, 240);
            btn.Paint += (_, e) =>
            {
                if (_selectedTabIndex == tabIdx)
                {
                    using var accent = new SolidBrush(Theme.HeaderTeal);
                    e.Graphics.FillRectangle(accent, 10, btn.Height - 3, btn.Width - 20, 3);
                }
            };
            btn.Click += (_, _) => SelectTab(tabIdx);
            _navButtons[i] = btn;
            flow.Controls.Add(btn);
        }

        _navBar.Controls.Add(flow);
        return _navBar;
    }

    public void SelectTab(int index)
    {
        if (index < 0 || index >= _tabPages.Length) index = 0;
        _selectedTabIndex = index;

        for (int i = 0; i < _tabPages.Length; i++)
        {
            bool active = i == index;
            _tabPages[i].Visible = active;
            if (active) _tabPages[i].BringToFront();

            var btn = _navButtons[i];
            btn.BackColor = active ? Color.FromArgb(240, 253, 250) : Color.White;
            btn.ForeColor = active ? Theme.HeaderDark : Theme.TextSecondary;
            btn.Font = new Font("Segoe UI", 9.5F, active ? FontStyle.Bold : FontStyle.Regular);
            btn.Invalidate();
        }
    }

    private Panel BuildDashboardPage()
    {
        var page = new Panel
        {
            BackColor = Theme.CanvasBg,
            Padding = new Padding(16, 14, 16, 14)
        };

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.CanvasBg
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Row 0: 4 KPI Cards
        var kpiGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 12),
            BackColor = Theme.CanvasBg
        };
        for (int i = 0; i < 4; i++) kpiGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // KPI 1: Bot Status
        var kpi1 = CreateKpiCard(Theme.EmeraldPrimary, "BOT STATUS", new Padding(0, 0, 8, 0));
        _kpiStatusPill.Location = new Point(14, 34);
        _kpiStatusPill.Size = new Size(156, 26);
        _kpiStatusPill.SetBadge("STOPPED", Theme.SecondaryBtnBg, Theme.TextSecondary, Theme.SecondaryBtnBorder);
        _kpiStatusSub.Text = "Account: Not connected";
        _kpiStatusSub.Font = new Font("Segoe UI", 8.25F);
        _kpiStatusSub.ForeColor = Theme.TextMuted;
        _kpiStatusSub.BackColor = Color.White;
        _kpiStatusSub.AutoEllipsis = true;
        _kpiStatusSub.Location = new Point(14, 68);
        _kpiStatusSub.Size = new Size(210, 18);
        _kpiStatusSub.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        kpi1.Controls.Add(_kpiStatusPill);
        kpi1.Controls.Add(_kpiStatusSub);

        // KPI 2: Forwarded
        var kpi2 = CreateKpiCard(Color.FromArgb(16, 185, 129), "FORWARDED (SESSION)", new Padding(4, 0, 6, 0));
        ConfigureKpiValue(_kpiForwardedValue, "0", Theme.HeaderDark);
        ConfigureKpiSub(_kpiForwardedSub, "Delivered to WhatsApp");
        kpi2.Controls.Add(_kpiForwardedValue);
        kpi2.Controls.Add(_kpiForwardedSub);

        // KPI 3: Filtered / Blocked
        var kpi3 = CreateKpiCard(Theme.AmberAccent, "FILTERED / BLOCKED", new Padding(6, 0, 4, 0));
        ConfigureKpiValue(_kpiFilteredValue, "0", Theme.AmberSoftText);
        ConfigureKpiSub(_kpiFilteredSub, "Smart filter active");
        kpi3.Controls.Add(_kpiFilteredValue);
        kpi3.Controls.Add(_kpiFilteredSub);

        // KPI 4: Next Check Countdown
        var kpi4 = CreateKpiCard(Color.FromArgb(14, 116, 144), "NEXT CHECK", new Padding(8, 0, 0, 0));
        ConfigureKpiValue(_kpiCountdownValue, "Paused", Color.FromArgb(14, 116, 144));
        _kpiCountdownValue.Font = new Font("Segoe UI", 17F, FontStyle.Bold);
        _kpiCountdownValue.Location = new Point(14, 32);
        ConfigureKpiSub(_kpiCountdownSub, "Start bot to begin polling");
        kpi4.Controls.Add(_kpiCountdownValue);
        kpi4.Controls.Add(_kpiCountdownSub);

        kpiGrid.Controls.Add(kpi1, 0, 0);
        kpiGrid.Controls.Add(kpi2, 1, 0);
        kpiGrid.Controls.Add(kpi3, 2, 0);
        kpiGrid.Controls.Add(kpi4, 3, 0);

        // Row 1: QR Panel + Split Feed/Log
        var contentLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.CanvasBg
        };
        contentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        contentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // QR Pairing Card
        _qrPanel.Width = 286;
        _qrPanel.Dock = DockStyle.Fill;
        _qrPanel.Margin = new Padding(0, 0, 12, 0);
        _qrPanel.TopAccentColor = Theme.EmeraldPrimary;
        _qrPanel.Visible = false;

        var qrTitle = new Label
        {
            Text = "Link WhatsApp Device",
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = Theme.HeaderDark,
            BackColor = Color.White,
            Dock = DockStyle.Top,
            Height = 28
        };

        _picQr.Size = new Size(248, 248);
        _picQr.SizeMode = PictureBoxSizeMode.Zoom;
        _picQr.BackColor = Color.White;
        _picQr.Dock = DockStyle.Top;

        var qrHelp = new Label
        {
            Text = "1. Open WhatsApp on your phone\n2. Tap Menu (⋮) → Linked Devices\n3. Tap Link a Device and scan this QR code",
            Dock = DockStyle.Top,
            Height = 72,
            Padding = new Padding(0, 10, 0, 0),
            ForeColor = Theme.TextSecondary,
            BackColor = Color.White
        };

        _qrPanel.Controls.Add(qrHelp);
        _qrPanel.Controls.Add(_picQr);
        _qrPanel.Controls.Add(qrTitle);

        // Split container for Email Feed + Activity Log
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterDistance = 260,
            Panel1MinSize = 160,
            Panel2MinSize = 140,
            SplitterWidth = 8,
            BackColor = Theme.CanvasBg
        };

        // Top: Email Activity Feed Card
        var emailsCard = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 10, 14, 12)
        };

        var feedToolbar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 40,
            BackColor = Color.White
        };

        var feedToggleFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.White,
            Padding = new Padding(0, 3, 0, 0)
        };

        _btnFeedForwarded.Click += (_, _) => SwitchEmailFeed(showFiltered: false);
        _btnFeedFiltered.Click += (_, _) => SwitchEmailFeed(showFiltered: true);
        _btnAllowVip.Visible = false;
        _btnAllowVip.Enabled = false;
        _btnAllowVip.Click += (_, _) => AllowSelectedFilteredSenderAsVip();

        feedToggleFlow.Controls.Add(_btnFeedForwarded);
        feedToggleFlow.Controls.Add(_btnFeedFiltered);
        feedToggleFlow.Controls.Add(_btnAllowVip);

        var searchWrap = new Panel
        {
            Dock = DockStyle.Right,
            Width = 250,
            BackColor = Color.White,
            Padding = new Padding(8, 5, 0, 5)
        };
        _txtFeedSearch.Dock = DockStyle.Fill;
        _txtFeedSearch.PlaceholderText = "Search sender, subject, account...";
        _txtFeedSearch.TextChanged += (_, _) => RefreshEmailFeedList();
        searchWrap.Controls.Add(_txtFeedSearch);

        feedToolbar.Controls.Add(feedToggleFlow);
        feedToolbar.Controls.Add(searchWrap);

        var feedBody = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(0, 4, 0, 0)
        };

        Theme.StyleListView(_lvForwarded, 28);
        _lvForwarded.Dock = DockStyle.Fill;
        _lvForwarded.Columns.Add("Time", 82);
        _lvForwarded.Columns.Add("Account", 130);
        _lvForwarded.Columns.Add("From", 230);
        _lvForwarded.Columns.Add("Subject", 440);
        _lvForwarded.DoubleClick += (_, _) => ShowSelectedForwardedDetails();

        var fwdCtx = new ContextMenuStrip();
        var fwdDetailsItem = new ToolStripMenuItem("View Email Details");
        fwdDetailsItem.Click += (_, _) => ShowSelectedForwardedDetails();
        fwdCtx.Items.Add(fwdDetailsItem);
        _lvForwarded.ContextMenuStrip = fwdCtx;

        Theme.StyleListView(_lvFiltered, 28);
        _lvFiltered.Dock = DockStyle.Fill;
        _lvFiltered.Visible = false;
        _lvFiltered.Columns.Add("Time", 82);
        _lvFiltered.Columns.Add("Account", 120);
        _lvFiltered.Columns.Add("From", 190);
        _lvFiltered.Columns.Add("Subject", 280);
        _lvFiltered.Columns.Add("Reason", 175);
        _lvFiltered.SelectedIndexChanged += (_, _) => UpdateAllowVipButtonState();
        _lvFiltered.DoubleClick += (_, _) => ShowSelectedFilteredDetails();

        var filtCtx = new ContextMenuStrip();
        var allowVipCtxItem = new ToolStripMenuItem("✓ 1-Click Allow Sender (Add to VIP)");
        allowVipCtxItem.Font = new Font(allowVipCtxItem.Font, FontStyle.Bold);
        allowVipCtxItem.Click += (_, _) => AllowSelectedFilteredSenderAsVip();
        var filtDetailsCtxItem = new ToolStripMenuItem("View Email Details");
        filtDetailsCtxItem.Click += (_, _) => ShowSelectedFilteredDetails();
        filtCtx.Items.Add(allowVipCtxItem);
        filtCtx.Items.Add(filtDetailsCtxItem);
        _lvFiltered.ContextMenuStrip = filtCtx;

        feedBody.Controls.Add(_lvForwarded);
        feedBody.Controls.Add(_lvFiltered);

        emailsCard.Controls.Add(feedBody);
        emailsCard.Controls.Add(feedToolbar);
        split.Panel1.Controls.Add(emailsCard);

        // Bottom: Live Activity Log Card
        var logCard = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 10, 14, 12)
        };

        var logTop = new Panel
        {
            Dock = DockStyle.Top,
            Height = 38,
            BackColor = Color.White,
            Padding = new Padding(0, 0, 0, 6)
        };

        var logHeaderFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.White,
            Padding = new Padding(0, 6, 0, 0)
        };

        var logHeader = new Label
        {
            Text = "Live Activity Log",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = Theme.TextPrimary,
            BackColor = Color.White,
            AutoSize = true,
            UseMnemonic = false
        };

        _lblLogCount.Text = "0 entries";
        _lblLogCount.Font = new Font("Segoe UI", 8.5F);
        _lblLogCount.ForeColor = Theme.TextMuted;
        _lblLogCount.BackColor = Color.White;
        _lblLogCount.AutoSize = true;
        _lblLogCount.Padding = new Padding(8, 2, 0, 0);

        logHeaderFlow.Controls.Add(logHeader);
        logHeaderFlow.Controls.Add(_lblLogCount);

        var btnClearLog = Theme.MakeButton("Clear Log", Theme.SecondaryBtnBg, Theme.TextSecondary, 96, 32, Theme.SecondaryBtnBorder);
        btnClearLog.Dock = DockStyle.Right;
        btnClearLog.Margin = new Padding(0);
        btnClearLog.Click += (_, _) =>
        {
            _rtbLog.Clear();
            _logLineCount = 0;
            _lblLogCount.Text = "0 entries";
        };

        logTop.Controls.Add(logHeaderFlow);
        logTop.Controls.Add(btnClearLog);

        var logWrap = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.LogBg,
            Padding = new Padding(8, 6, 8, 6)
        };

        _rtbLog.Dock = DockStyle.Fill;
        _rtbLog.ReadOnly = true;
        _rtbLog.BackColor = Theme.LogBg;
        _rtbLog.ForeColor = Theme.LogText;
        _rtbLog.Font = new Font("Consolas", 9.25F);
        _rtbLog.BorderStyle = BorderStyle.None;
        _rtbLog.WordWrap = true;
        logWrap.Controls.Add(_rtbLog);

        logCard.Controls.Add(logWrap);
        logCard.Controls.Add(logTop);
        split.Panel2.Controls.Add(logCard);

        contentLayout.Controls.Add(_qrPanel, 0, 0);
        contentLayout.Controls.Add(split, 1, 0);

        root.Controls.Add(kpiGrid, 0, 0);
        root.Controls.Add(contentLayout, 0, 1);
        page.Controls.Add(root);
        return page;
    }

    private static RoundedCardPanel CreateKpiCard(Color accentColor, string title, Padding margin)
    {
        var card = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Margin = margin,
            Padding = new Padding(14, 10, 14, 10),
            TopAccentColor = accentColor
        };

        var lblTitle = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = Theme.TextMuted,
            BackColor = Color.White,
            AutoSize = true,
            Location = new Point(14, 12)
        };
        card.Controls.Add(lblTitle);
        return card;
    }

    private static void ConfigureKpiValue(Label lbl, string text, Color color)
    {
        lbl.Text = text;
        lbl.Font = new Font("Segoe UI", 21F, FontStyle.Bold);
        lbl.ForeColor = color;
        lbl.BackColor = Color.White;
        lbl.AutoSize = true;
        lbl.Location = new Point(14, 28);
    }

    private static void ConfigureKpiSub(Label lbl, string text)
    {
        lbl.Text = text;
        lbl.Font = new Font("Segoe UI", 8.25F);
        lbl.ForeColor = Theme.TextMuted;
        lbl.BackColor = Color.White;
        lbl.AutoEllipsis = true;
        lbl.Location = new Point(14, 68);
        lbl.Size = new Size(210, 18);
        lbl.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
    }

    private Panel BuildFiltersPage()
    {
        var page = new Panel
        {
            BackColor = Theme.CanvasBg,
            Padding = new Padding(16, 10, 16, 10),
            AutoScroll = true
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Theme.CanvasBg
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Card 1: Master toggle + Save bar
        var masterCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 64,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(16, 10, 16, 10),
            TopAccentColor = Theme.EmeraldPrimary
        };

        _chkFilterEnabled.Text = "Enable smart email filtering";
        _chkFilterEnabled.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
        _chkFilterEnabled.ForeColor = Theme.TextPrimary;
        _chkFilterEnabled.BackColor = Color.White;
        _chkFilterEnabled.AutoSize = true;
        _chkFilterEnabled.UseMnemonic = false;
        _chkFilterEnabled.Location = new Point(16, 10);
        _chkFilterEnabled.Checked = true;
        _chkFilterEnabled.CheckedChanged += (_, _) => MarkFiltersDirty();

        var masterSub = new Label
        {
            Text = "Automatically skip promo blasts, newsletters, and blocked senders before forwarding to WhatsApp.",
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Theme.TextSecondary,
            BackColor = Color.White,
            AutoSize = true,
            UseMnemonic = false,
            Location = new Point(36, 35)
        };

        var masterActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.White,
            Padding = new Padding(0, 4, 0, 0)
        };

        _btnSaveFilters.Margin = new Padding(0);
        _btnSaveFilters.Click += (_, _) => SaveFiltersFromForm();

        _lblFilterSaveStatus.Text = "";
        _lblFilterSaveStatus.Font = new Font("Segoe UI", 8.75F, FontStyle.Bold);
        _lblFilterSaveStatus.ForeColor = Theme.EmeraldPrimary;
        _lblFilterSaveStatus.BackColor = Color.White;
        _lblFilterSaveStatus.AutoSize = true;
        _lblFilterSaveStatus.Padding = new Padding(0, 9, 12, 0);

        masterActions.Controls.Add(_btnSaveFilters);
        masterActions.Controls.Add(_lblFilterSaveStatus);

        masterCard.Controls.Add(masterActions);
        masterCard.Controls.Add(masterSub);
        masterCard.Controls.Add(_chkFilterEnabled);

        // Card 2: Smart Presets (2x2 grid)
        var presetsCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 144,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(16, 10, 16, 10)
        };

        var presetsTitle = new Label
        {
            Text = "Smart Preset Filters",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = Theme.TextPrimary,
            BackColor = Color.White,
            Dock = DockStyle.Top,
            Height = 22
        };

        var presetsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.White,
            Padding = new Padding(0, 2, 0, 0)
        };
        presetsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        presetsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        presetsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        presetsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        presetsGrid.Controls.Add(BuildPresetOption(
            _chkFilterPromotions,
            "Block Promotions & Marketing",
            "Skips sales, coupons, promo blasts, and List-Unsubscribe marketing",
            defaultChecked: true), 0, 0);

        presetsGrid.Controls.Add(BuildPresetOption(
            _chkFilterNewsletters,
            "Block Newsletters & Bulk Digests",
            "Skips mailing lists, weekly digests, and bulk newsletter broadcasts",
            defaultChecked: false), 1, 0);

        presetsGrid.Controls.Add(BuildPresetOption(
            _chkFilterSocial,
            "Block Social Media Notifications",
            "Skips alerts from LinkedIn, X/Twitter, Instagram, Facebook, YouTube, etc.",
            defaultChecked: false), 0, 1);

        presetsGrid.Controls.Add(BuildPresetOption(
            _chkFilterNoReply,
            "Block No-Reply Automated Emails",
            "Skips automated messages from noreply@ and no-reply@ senders",
            defaultChecked: false), 1, 1);

        presetsCard.Controls.Add(presetsGrid);
        presetsCard.Controls.Add(presetsTitle);

        // Row 2: Custom Rules (2 columns: Blocked Rules vs VIP Overrides)
        var rulesSplit = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 176,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            BackColor = Theme.CanvasBg
        };
        rulesSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        rulesSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        rulesSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var blockCard = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 6, 0),
            Padding = new Padding(16, 10, 16, 10),
            TopAccentColor = Theme.DangerSolid
        };
        ConfigureRuleTextBox(_txtBlockedSenders, "@store.com, ads@example.com");
        ConfigureRuleTextBox(_txtBlockedSubjects, "black friday, % off, unsubscribe");
        BuildRulesCardBody(
            blockCard,
            "Custom Block Rules",
            "Comma or newline separated matches",
            "Blocked Senders / Domains",
            _txtBlockedSenders,
            "Blocked Subject Keywords",
            _txtBlockedSubjects);

        var vipCard = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 0, 0, 0),
            Padding = new Padding(16, 10, 16, 10),
            TopAccentColor = Theme.EmeraldPrimary
        };
        ConfigureRuleTextBox(_txtVipSenders, "boss@company.com, @bank.com");
        ConfigureRuleTextBox(_txtVipKeywords, "invoice, verification code, OTP, urgent");
        BuildRulesCardBody(
            vipCard,
            "VIP Overrides (Always Allow)",
            "Always forwarded — overrides all preset and block filters",
            "VIP Senders (Always Allow)",
            _txtVipSenders,
            "Priority Keywords (Always Allow)",
            _txtVipKeywords);

        rulesSplit.Controls.Add(blockCard, 0, 0);
        rulesSplit.Controls.Add(vipCard, 1, 0);

        // Card 4: Interactive Filter Tester
        var testerCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 148,
            Margin = new Padding(0),
            Padding = new Padding(16, 10, 16, 10),
            TopAccentColor = Color.FromArgb(37, 99, 235)
        };

        var testerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.White
        };
        testerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        testerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        testerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        testerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        var testerHeaderFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.White,
            Margin = new Padding(0)
        };

        var testerTitle = new Label
        {
            Text = "Interactive Filter Tester",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = Theme.TextPrimary,
            BackColor = Color.White,
            AutoSize = true,
            UseMnemonic = false
        };
        var testerSub = new Label
        {
            Text = "Test a sample email against your rules before waiting for the next poll",
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Theme.TextMuted,
            BackColor = Color.White,
            AutoSize = true,
            UseMnemonic = false,
            Padding = new Padding(10, 2, 0, 0)
        };
        testerHeaderFlow.Controls.Add(testerTitle);
        testerHeaderFlow.Controls.Add(testerSub);

        var testerInputs = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 2,
            BackColor = Color.White,
            Margin = new Padding(0)
        };
        testerInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        testerInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        testerInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        testerInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 134));
        testerInputs.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        testerInputs.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

        testerInputs.Controls.Add(MakeMiniLabel("Sample Sender"), 0, 0);
        testerInputs.Controls.Add(MakeMiniLabel("Sample Subject"), 1, 0);
        testerInputs.Controls.Add(MakeMiniLabel("Sample Snippet (optional)"), 2, 0);
        testerInputs.Controls.Add(new Label { BackColor = Color.White }, 3, 0);

        _txtTestSender.Dock = DockStyle.Fill;
        _txtTestSender.PlaceholderText = "e.g. deals@store.com";
        _txtTestSender.Margin = new Padding(0, 2, 8, 0);

        _txtTestSubject.Dock = DockStyle.Fill;
        _txtTestSubject.PlaceholderText = "e.g. 50% OFF Black Friday Sale!";
        _txtTestSubject.Margin = new Padding(0, 2, 8, 0);

        _txtTestSnippet.Dock = DockStyle.Fill;
        _txtTestSnippet.PlaceholderText = "Optional preview text...";
        _txtTestSnippet.Margin = new Padding(0, 2, 8, 0);

        _btnTestFilter.Margin = new Padding(0, 1, 0, 0);
        _btnTestFilter.Click += (_, _) => RunFilterTest();

        testerInputs.Controls.Add(_txtTestSender, 0, 1);
        testerInputs.Controls.Add(_txtTestSubject, 1, 1);
        testerInputs.Controls.Add(_txtTestSnippet, 2, 1);
        testerInputs.Controls.Add(_btnTestFilter, 3, 1);

        _lblTestResultBadge.Dock = DockStyle.Fill;
        _lblTestResultBadge.Margin = new Padding(0, 4, 0, 0);
        _lblTestResultBadge.SetBadge(
            "Enter a sample sender and subject above, then click Test Rule",
            Theme.SecondaryBtnBg,
            Theme.TextSecondary,
            Theme.SecondaryBtnBorder);

        testerLayout.Controls.Add(testerHeaderFlow, 0, 0);
        testerLayout.Controls.Add(testerInputs, 0, 1);
        testerLayout.Controls.Add(_lblTestResultBadge, 0, 2);
        testerCard.Controls.Add(testerLayout);

        layout.Controls.Add(masterCard, 0, 0);
        layout.Controls.Add(presetsCard, 0, 1);
        layout.Controls.Add(rulesSplit, 0, 2);
        layout.Controls.Add(testerCard, 0, 3);

        page.Controls.Add(layout);
        return page;
    }

    private Panel BuildPresetOption(CheckBox chk, string title, string desc, bool defaultChecked)
    {
        var wrap = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(4, 2, 8, 2)
        };

        chk.Text = title;
        chk.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        chk.ForeColor = Theme.TextPrimary;
        chk.BackColor = Color.White;
        chk.AutoSize = true;
        chk.UseMnemonic = false;
        chk.Checked = defaultChecked;
        chk.Location = new Point(4, 2);
        chk.CheckedChanged += (_, _) => MarkFiltersDirty();

        var lbl = new Label
        {
            Text = desc,
            Font = new Font("Segoe UI", 8.25F),
            ForeColor = Theme.TextMuted,
            BackColor = Color.White,
            AutoEllipsis = true,
            UseMnemonic = false,
            Dock = DockStyle.Bottom,
            Height = 22,
            Padding = new Padding(20, 0, 4, 2)
        };

        wrap.Controls.Add(lbl);
        wrap.Controls.Add(chk);
        return wrap;
    }

    private void ConfigureRuleTextBox(TextBox tb, string placeholder)
    {
        tb.Multiline = true;
        tb.ScrollBars = ScrollBars.Vertical;
        tb.Dock = DockStyle.Fill;
        tb.Font = new Font("Segoe UI", 9F);
        tb.PlaceholderText = placeholder;
        tb.TextChanged += (_, _) => MarkFiltersDirty();
    }

    private static void BuildRulesCardBody(
        RoundedCardPanel card,
        string title,
        string subtitle,
        string label1,
        TextBox box1,
        string label2,
        TextBox box2)
    {
        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Color.White
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        tbl.Controls.Add(new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = Theme.TextPrimary,
            BackColor = Color.White,
            Dock = DockStyle.Fill
        }, 0, 0);

        tbl.Controls.Add(new Label
        {
            Text = subtitle,
            Font = new Font("Segoe UI", 8.25F),
            ForeColor = Theme.TextMuted,
            BackColor = Color.White,
            Dock = DockStyle.Fill
        }, 0, 1);

        tbl.Controls.Add(MakeMiniLabel(label1), 0, 2);
        tbl.Controls.Add(box1, 0, 3);
        tbl.Controls.Add(MakeMiniLabel(label2), 0, 4);
        tbl.Controls.Add(box2, 0, 5);

        card.Controls.Add(tbl);
    }

    private static Label MakeMiniLabel(string text) => new()
    {
        Text = text,
        Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
        ForeColor = Theme.TextSecondary,
        BackColor = Color.White,
        Dock = DockStyle.Fill,
        Padding = new Padding(0, 1, 0, 1)
    };

    private Panel BuildAccountsPage()
    {
        var page = new Panel
        {
            BackColor = Theme.CanvasBg,
            Padding = new Padding(16, 14, 16, 14)
        };

        var card = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 14, 18, 16),
            TopAccentColor = Theme.EmeraldPrimary
        };

        var titleLbl = new Label
        {
            Text = "Monitored Email Accounts",
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = Theme.TextPrimary,
            BackColor = Color.White,
            Dock = DockStyle.Top,
            Height = 24
        };

        var infoLbl = new Label
        {
            Text = "Add the IMAP accounts you want forwarded to WhatsApp. For Gmail with 2-Step Verification, use a 16-character App Password.",
            Dock = DockStyle.Top,
            Height = 26,
            ForeColor = Theme.TextSecondary,
            BackColor = Color.White
        };

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = Color.White,
            Padding = new Padding(0, 6, 0, 6)
        };

        var btnAdd = Theme.MakeButton("➕ Add Account", Theme.EmeraldPrimary, Color.White, 134, 34, bold: true);
        var btnEdit = Theme.MakeButton("✏️ Edit Selected", Theme.SecondaryBtnBg, Theme.TextPrimary, 134, 34, Theme.SecondaryBtnBorder);
        var btnRemove = Theme.MakeButton("🗑️ Remove Selected", Theme.DangerSoftBg, Theme.DangerSoftText, 152, 34, Theme.DangerSoftBorder);

        btnAdd.Click += (_, _) => AddAccount();
        btnEdit.Click += (_, _) => EditSelectedAccount();
        btnRemove.Click += (_, _) => RemoveSelectedAccount();

        toolbar.Controls.Add(btnAdd);
        toolbar.Controls.Add(btnEdit);
        toolbar.Controls.Add(btnRemove);

        Theme.StyleListView(_lvAccounts, 30);
        _lvAccounts.Dock = DockStyle.Fill;
        _lvAccounts.Columns.Add("Label", 190);
        _lvAccounts.Columns.Add("Email Address", 300);
        _lvAccounts.Columns.Add("IMAP Server", 240);
        _lvAccounts.Columns.Add("Password", 150);
        _lvAccounts.DoubleClick += (_, _) => EditSelectedAccount();

        card.Controls.Add(_lvAccounts);
        card.Controls.Add(toolbar);
        card.Controls.Add(infoLbl);
        card.Controls.Add(titleLbl);
        page.Controls.Add(card);
        return page;
    }

    private Panel BuildSettingsPage()
    {
        var page = new Panel
        {
            BackColor = Theme.CanvasBg,
            Padding = new Padding(16, 14, 16, 14),
            AutoScroll = true
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.CanvasBg
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Section 1: WhatsApp Delivery & Polling
        var cardDelivery = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 248,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(18, 12, 18, 12),
            TopAccentColor = Theme.EmeraldPrimary
        };

        var deliveryHeader = new Label
        {
            Text = "WhatsApp Delivery & Polling",
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = Theme.TextPrimary,
            BackColor = Color.White,
            Dock = DockStyle.Top,
            Height = 26,
            UseMnemonic = false
        };

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 5,
            BackColor = Color.White
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 228));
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

        _btnLoadGroups.Margin = new Padding(8, 0, 0, 0);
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

        var btnSave = Theme.MakeButton("💾 Save Settings", Theme.EmeraldPrimary, Color.White, 150, 34, bold: true);
        btnSave.Click += (_, _) => SaveSettingsFromForm();
        _lblSaveStatus.AutoSize = true;
        _lblSaveStatus.ForeColor = Theme.EmeraldPrimary;
        _lblSaveStatus.BackColor = Color.White;
        _lblSaveStatus.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _lblSaveStatus.Padding = new Padding(6, 7, 0, 0);
        tbl.Controls.Add(btnSave, 1, 4);
        tbl.Controls.Add(_lblSaveStatus, 2, 4);

        for (int i = 0; i < 5; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        cardDelivery.Controls.Add(tbl);
        cardDelivery.Controls.Add(deliveryHeader);

        // Section 2: Background & Windows Startup
        var cardBackground = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 152,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(18, 12, 18, 12)
        };

        var bgHeader = new Label
        {
            Text = "Background & Windows Startup",
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = Theme.TextPrimary,
            BackColor = Color.White,
            Dock = DockStyle.Top,
            Height = 26,
            UseMnemonic = false
        };

        var bgLayout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.White
        };

        _chkMinimizeToTray.Text = "Keep running in System Tray when closing window (X)";
        _chkMinimizeToTray.AutoSize = true;
        _chkMinimizeToTray.BackColor = Color.White;
        _chkMinimizeToTray.ForeColor = Theme.TextPrimary;
        _chkMinimizeToTray.Checked = _prefs.MinimizeToTrayOnClose;
        _chkMinimizeToTray.CheckedChanged += (_, _) =>
        {
            _prefs.MinimizeToTrayOnClose = _chkMinimizeToTray.Checked;
            SaveUiPreferences();
        };

        _chkRunAtStartup.Text = "Run automatically in background when Windows starts (--minimized)";
        _chkRunAtStartup.AutoSize = true;
        _chkRunAtStartup.BackColor = Color.White;
        _chkRunAtStartup.ForeColor = Theme.TextPrimary;
        _chkRunAtStartup.Margin = new Padding(3, 8, 3, 10);
        _suppressStartupToggle = true;
        _chkRunAtStartup.Checked = IsStartupEnabled();
        _suppressStartupToggle = false;
        _chkRunAtStartup.CheckedChanged += (_, _) =>
        {
            if (_suppressStartupToggle) return;
            SetStartupEnabled(_chkRunAtStartup.Checked);
        };

        var btnShortcut = Theme.MakeButton("📌 Create Desktop Shortcut", Theme.SecondaryBtnBg, Theme.TextPrimary, 215, 34, Theme.SecondaryBtnBorder);
        btnShortcut.Click += (_, _) => CreateDesktopShortcut();

        bgLayout.Controls.Add(_chkMinimizeToTray);
        bgLayout.Controls.Add(_chkRunAtStartup);
        bgLayout.Controls.Add(btnShortcut);
        cardBackground.Controls.Add(bgLayout);
        cardBackground.Controls.Add(bgHeader);

        // Section 3: WhatsApp Session & History
        var cardSession = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 98,
            Margin = new Padding(0),
            Padding = new Padding(18, 12, 18, 12)
        };

        var sessionHeader = new Label
        {
            Text = "WhatsApp Session & History",
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = Theme.TextPrimary,
            BackColor = Color.White,
            Dock = DockStyle.Top,
            Height = 26,
            UseMnemonic = false
        };

        var sessionFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(0, 4, 0, 0)
        };
        var btnUnlink = Theme.MakeButton("🔗 Unlink / Change WhatsApp Phone", Theme.DangerSoftBg, Theme.DangerSoftText, 255, 34, Theme.DangerSoftBorder);
        var btnResetUid = Theme.MakeButton("🔁 Reset Seen-Emails History", Theme.SecondaryBtnBg, Theme.TextPrimary, 220, 34, Theme.SecondaryBtnBorder);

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
        cardSession.Controls.Add(sessionFlow);
        cardSession.Controls.Add(sessionHeader);

        stack.Controls.Add(cardDelivery, 0, 0);
        stack.Controls.Add(cardBackground, 0, 1);
        stack.Controls.Add(cardSession, 0, 2);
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
                _config.Filters ??= new FilterConfig();
                RefreshAccountsList();
                _txtNumber.Text = cfg.MyNumber;
                _cmbGroup.Text = cfg.GroupName;
                _numPollSeconds.Value = Math.Clamp(cfg.PollIntervalMs / 1000, 15, 86400);
                _numMaxEmails.Value = Math.Clamp(cfg.MaxEmailsPerPoll, 1, 50);
                LoadFiltersIntoForm(_config.Filters);
                UpdateCountdownDisplay();
                ApplyStatusToUi(_status);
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
                _allForwarded.Insert(0, item);
                if (_allForwarded.Count > 200) _allForwarded.RemoveAt(_allForwarded.Count - 1);
                UpdateFeedToggleLabels();
                if (!_showingFilteredFeed) RefreshEmailFeedList();
            });
        };

        _bridge.OnEmailFiltered += item =>
        {
            RunOnUi(() =>
            {
                _allFiltered.Insert(0, item);
                if (_allFiltered.Count > 200) _allFiltered.RemoveAt(_allFiltered.Count - 1);
                UpdateFeedToggleLabels();
                if (_showingFilteredFeed) RefreshEmailFeedList();
            });
        };

        _bridge.OnFilterTestResult += result =>
        {
            RunOnUi(() =>
            {
                _testFallbackTimer.Stop();
                _pendingFallbackTest = null;
                ApplyFilterTestResult(result, isLocalPreview: false);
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
        var (dotColor, statusLabel, pillText, pillBack, pillFore, pillBorder) = s.WaState switch
        {
            "open" when s.IsPolling => (
                Color.FromArgb(134, 239, 172),
                "Running — Checking Emails...",
                "CHECKING",
                Color.FromArgb(209, 250, 229),
                Theme.HeaderDark,
                Color.FromArgb(110, 231, 183)),
            "open" => (
                Color.FromArgb(74, 222, 128),
                "Running — Connected",
                "CONNECTED",
                Theme.EmeraldSoftBg,
                Theme.EmeraldSoftText,
                Theme.EmeraldSoftBorder),
            "qr" => (
                Color.FromArgb(253, 224, 71),
                "Scan QR Code in Dashboard",
                "SCAN QR",
                Theme.AmberSoftBg,
                Theme.AmberSoftText,
                Theme.AmberSoftBorder),
            "connecting" or "reconnecting" => (
                Color.FromArgb(253, 224, 71),
                s.WaState == "reconnecting" ? "Reconnecting..." : "Connecting...",
                s.WaState == "reconnecting" ? "RECONNECTING" : "CONNECTING",
                Theme.AmberSoftBg,
                Theme.AmberSoftText,
                Theme.AmberSoftBorder),
            "logged_out" => (
                Color.FromArgb(252, 165, 165),
                "Logged Out — Re-link Required",
                "LOGGED OUT",
                Theme.DangerSoftBg,
                Theme.DangerSoftText,
                Theme.DangerSoftBorder),
            _ => (
                Color.FromArgb(203, 213, 225),
                s.BotRunning ? "Starting..." : "Stopped",
                s.BotRunning ? "STARTING" : "STOPPED",
                Theme.SecondaryBtnBg,
                Theme.TextSecondary,
                Theme.SecondaryBtnBorder)
        };

        _lblHeaderStatusDot.ForeColor = dotColor;
        _lblHeaderStatusText.Text = statusLabel;
        var jidText = FormatJid(s.AccountJid);
        _lblHeaderMetaText.Text = $"WhatsApp: {jidText}   •   Last check: {s.LastCheckTime ?? "Never"}";

        _kpiStatusPill.SetBadge(pillText, pillBack, pillFore, pillBorder);
        _kpiStatusSub.Text = $"WA: {jidText}  |  Last: {s.LastCheckTime ?? "Never"}";

        _kpiForwardedValue.Text = s.TotalForwarded.ToString();
        if (s.TotalForwarded > _lastForwardedCount)
        {
            _kpiForwardedValue.ForeColor = Color.FromArgb(22, 163, 74);
            _kpiFlashTimer.Stop();
            _kpiFlashTimer.Start();
        }
        _lastForwardedCount = s.TotalForwarded;

        _kpiFilteredValue.Text = s.TotalFiltered.ToString();
        if (s.TotalFiltered > _lastFilteredCount)
        {
            _kpiFilteredValue.ForeColor = Theme.AmberAccent;
            _kpiFlashTimer.Stop();
            _kpiFlashTimer.Start();
        }
        _lastFilteredCount = s.TotalFiltered;
        _kpiFilteredSub.Text = _config.Filters.Enabled
            ? "Smart filter active"
            : "Smart filter disabled";

        UpdateCountdownDisplay();

        _btnStartStop.Text = s.BotRunning ? "⏹  Stop Bot" : "▶  Start Bot";
        _btnStartStop.ForeColor = s.BotRunning ? Color.White : Theme.HeaderDark;
        Theme.UpdateButtonBaseColor(_btnStartStop, s.BotRunning ? Theme.DangerSolid : Color.White);
        _btnCheckNow.Enabled = s.BotRunning && s.WaState == "open" && !s.IsPolling;

        _trayToggleItem.Text = s.BotRunning ? "Stop Bot" : "Start Bot";
        _trayCheckItem.Enabled = _btnCheckNow.Enabled;
        var trayText = $"WhatsApp Email Bot — {(s.WaState == "open" ? "Connected" : statusLabel)}";
        _trayIcon.Text = trayText.Length > 63 ? "WhatsApp Email Bot" : trayText;

        if (s.WaState != "qr")
        {
            _qrPanel.Visible = false;
        }
    }

    private void UpdateCountdownDisplay()
    {
        int intervalMs = _status.PollIntervalMs > 0 ? _status.PollIntervalMs : _config.PollIntervalMs;
        int intervalSec = Math.Max(1, intervalMs / 1000);

        if (!_status.BotRunning)
        {
            _kpiCountdownValue.Text = "Paused";
            _kpiCountdownValue.ForeColor = Theme.TextSecondary;
            _kpiCountdownSub.Text = $"Interval: {intervalSec}s (bot stopped)";
            return;
        }

        if (_status.IsPolling)
        {
            _kpiCountdownValue.Text = "Checking now...";
            _kpiCountdownValue.ForeColor = Theme.EmeraldPrimary;
            _kpiCountdownSub.Text = "Fetching unread emails";
            return;
        }

        if (_status.WaState != "open")
        {
            _kpiCountdownValue.Text = "Waiting...";
            _kpiCountdownValue.ForeColor = Theme.AmberSoftText;
            _kpiCountdownSub.Text = "Connecting to WhatsApp";
            return;
        }

        if (_status.NextCheckAt.HasValue)
        {
            long remainingMs = _status.NextCheckAt.Value - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (remainingMs <= 0)
            {
                _kpiCountdownValue.Text = "Checking now...";
                _kpiCountdownValue.ForeColor = Theme.EmeraldPrimary;
                _kpiCountdownSub.Text = $"Every {intervalSec}s";
                return;
            }

            var ts = TimeSpan.FromMilliseconds(remainingMs);
            _kpiCountdownValue.Text = ts.TotalHours >= 1
                ? $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}"
                : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
            _kpiCountdownValue.ForeColor = Color.FromArgb(14, 116, 144);
            _kpiCountdownSub.Text = $"Every {intervalSec}s";
            return;
        }

        _kpiCountdownValue.Text = "Scheduled";
        _kpiCountdownValue.ForeColor = Color.FromArgb(14, 116, 144);
        _kpiCountdownSub.Text = $"Every {intervalSec}s";
    }

    private static string FormatJid(string? jid)
    {
        if (string.IsNullOrWhiteSpace(jid)) return "Not connected";
        int atIdx = jid.IndexOf('@');
        var user = atIdx > 0 ? jid[..atIdx] : jid;
        int colonIdx = user.IndexOf(':');
        if (colonIdx > 0) user = user[..colonIdx];
        return string.IsNullOrWhiteSpace(user) ? jid : $"+{user}";
    }

    private void SwitchEmailFeed(bool showFiltered)
    {
        _showingFilteredFeed = showFiltered;
        _lvForwarded.Visible = !showFiltered;
        _lvFiltered.Visible = showFiltered;
        _btnAllowVip.Visible = showFiltered;

        if (showFiltered)
        {
            Theme.UpdateButtonBaseColor(_btnFeedFiltered, Theme.AmberAccent);
            _btnFeedFiltered.ForeColor = Color.White;
            _btnFeedFiltered.FlatAppearance.BorderSize = 0;

            Theme.UpdateButtonBaseColor(_btnFeedForwarded, Theme.SecondaryBtnBg);
            _btnFeedForwarded.ForeColor = Theme.TextSecondary;
            _btnFeedForwarded.FlatAppearance.BorderSize = 1;
            _btnFeedForwarded.FlatAppearance.BorderColor = Theme.SecondaryBtnBorder;
        }
        else
        {
            Theme.UpdateButtonBaseColor(_btnFeedForwarded, Theme.EmeraldPrimary);
            _btnFeedForwarded.ForeColor = Color.White;
            _btnFeedForwarded.FlatAppearance.BorderSize = 0;

            Theme.UpdateButtonBaseColor(_btnFeedFiltered, Theme.SecondaryBtnBg);
            _btnFeedFiltered.ForeColor = Theme.TextSecondary;
            _btnFeedFiltered.FlatAppearance.BorderSize = 1;
            _btnFeedFiltered.FlatAppearance.BorderColor = Theme.SecondaryBtnBorder;
        }

        RefreshEmailFeedList();
        UpdateAllowVipButtonState();
    }

    private void UpdateFeedToggleLabels()
    {
        _btnFeedForwarded.Text = $"Forwarded ({_allForwarded.Count})";
        _btnFeedFiltered.Text = $"Filtered / Blocked ({_allFiltered.Count})";
    }

    private void RefreshEmailFeedList()
    {
        var q = _txtFeedSearch.Text.Trim();
        bool hasQuery = !string.IsNullOrEmpty(q);

        if (!_showingFilteredFeed)
        {
            _lvForwarded.BeginUpdate();
            _lvForwarded.Items.Clear();
            foreach (var item in _allForwarded)
            {
                if (hasQuery && !MatchesSearch(q, item.AccountLabel, item.From, item.Subject, item.Time))
                    continue;

                var lvi = new ListViewItem(item.Time) { Tag = item };
                lvi.SubItems.Add(item.AccountLabel);
                lvi.SubItems.Add(item.From);
                lvi.SubItems.Add(item.Subject);
                _lvForwarded.Items.Add(lvi);
            }
            Theme.ApplyRowStriping(_lvForwarded);
            _lvForwarded.EndUpdate();
        }
        else
        {
            _lvFiltered.BeginUpdate();
            _lvFiltered.Items.Clear();
            foreach (var item in _allFiltered)
            {
                if (hasQuery && !MatchesSearch(q, item.AccountLabel, item.From, item.SenderEmail, item.Subject, item.Reason))
                    continue;

                var lvi = new ListViewItem(item.Time) { Tag = item };
                lvi.SubItems.Add(item.AccountLabel);
                lvi.SubItems.Add(item.From);
                lvi.SubItems.Add(item.Subject);
                lvi.SubItems.Add(item.Reason);
                _lvFiltered.Items.Add(lvi);
            }
            Theme.ApplyRowStriping(_lvFiltered);
            _lvFiltered.EndUpdate();
            UpdateAllowVipButtonState();
        }
    }

    private static bool MatchesSearch(string query, params string?[] fields)
    {
        foreach (var f in fields)
        {
            if (!string.IsNullOrEmpty(f) && f.Contains(query, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private void UpdateAllowVipButtonState()
    {
        if (!_showingFilteredFeed || _lvFiltered.SelectedItems.Count == 0)
        {
            _btnAllowVip.Enabled = false;
            return;
        }

        var item = _lvFiltered.SelectedItems[0].Tag as FilteredEmailItem;
        _btnAllowVip.Enabled = item != null && !string.IsNullOrWhiteSpace(ResolveVipCandidate(item));
    }

    private static string ResolveVipCandidate(FilteredEmailItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.SenderEmail))
            return item.SenderEmail.Trim();

        var m = Regex.Match(item.From ?? "", @"<([^>]+)>");
        if (m.Success) return m.Groups[1].Value.Trim();

        return (item.From ?? "").Trim();
    }

    private void AllowSelectedFilteredSenderAsVip()
    {
        if (_lvFiltered.SelectedItems.Count == 0) return;
        if (_lvFiltered.SelectedItems[0].Tag is not FilteredEmailItem item) return;
        AddSenderToVipAndSave(ResolveVipCandidate(item));
    }

    private void AddSenderToVipAndSave(string senderEmail)
    {
        if (string.IsNullOrWhiteSpace(senderEmail)) return;
        var candidate = senderEmail.Trim();

        var existingTokens = ParseTokenList(_config.Filters.VipSenders);
        if (!existingTokens.Contains(candidate, StringComparer.OrdinalIgnoreCase))
        {
            _config.Filters.VipSenders = string.IsNullOrWhiteSpace(_config.Filters.VipSenders)
                ? candidate
                : $"{_config.Filters.VipSenders.TrimEnd()}, {candidate}";
        }

        LoadFiltersIntoForm(_config.Filters);
        _bridge.SendCommand("save_config", _config);
        _filtersDirty = false;
        _lblFilterSaveStatus.ForeColor = Theme.EmeraldPrimary;
        _lblFilterSaveStatus.Text = $"✓ Added {candidate} to VIP";
        AppendLog("info", $"Added {candidate} to VIP Senders (Always Allow) and saved config.");
    }

    private void ShowSelectedForwardedDetails()
    {
        if (_lvForwarded.SelectedItems.Count == 0) return;
        if (_lvForwarded.SelectedItems[0].Tag is not ForwardedEmailItem item) return;

        ShowEmailDetailPopup(
            isFiltered: false,
            account: item.AccountLabel,
            time: string.IsNullOrWhiteSpace(item.Date) ? item.Time : $"{item.Time} ({item.Date})",
            from: item.From,
            senderEmail: "",
            subject: item.Subject,
            reason: "Forwarded to WhatsApp");
    }

    private void ShowSelectedFilteredDetails()
    {
        if (_lvFiltered.SelectedItems.Count == 0) return;
        if (_lvFiltered.SelectedItems[0].Tag is not FilteredEmailItem item) return;

        ShowEmailDetailPopup(
            isFiltered: true,
            account: item.AccountLabel,
            time: item.Time,
            from: item.From,
            senderEmail: item.SenderEmail,
            subject: item.Subject,
            reason: item.Reason);
    }

    private void ShowEmailDetailPopup(
        bool isFiltered,
        string account,
        string time,
        string from,
        string senderEmail,
        string subject,
        string reason)
    {
        using var dlg = new Form
        {
            Text = isFiltered ? "Filtered Email Details" : "Forwarded Email Details",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(520, isFiltered ? 340 : 300),
            BackColor = Color.White,
            Font = new Font("Segoe UI", 9.5F)
        };

        var banner = new Panel { Dock = DockStyle.Top, Height = 52 };
        banner.Paint += (_, e) => Theme.PaintTealBanner(e.Graphics, banner.ClientRectangle);
        var bannerTitle = new Label
        {
            Text = isFiltered ? "Filtered / Blocked Email" : "Forwarded Email",
            Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(16, 14)
        };
        banner.Controls.Add(bannerTitle);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 12, 18, 14),
            ColumnCount = 2,
            RowCount = isFiltered ? 6 : 5,
            BackColor = Color.White
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddDetailRow(body, 0, "Status:", isFiltered ? $"BLOCKED — {reason}" : "FORWARDED", isFiltered ? Theme.DangerSoftText : Theme.EmeraldSoftText, bold: true);
        AddDetailRow(body, 1, "Account:", account, Theme.TextPrimary);
        AddDetailRow(body, 2, "Time:", time, Theme.TextSecondary);
        AddDetailRow(body, 3, "From:", string.IsNullOrWhiteSpace(senderEmail) ? from : $"{from} ({senderEmail})", Theme.TextPrimary);
        AddDetailRow(body, 4, "Subject:", subject, Theme.TextPrimary);

        var btnFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(18, 6, 18, 10),
            BackColor = Color.White
        };

        var btnClose = Theme.MakeButton("Close", Theme.SecondaryBtnBg, Theme.TextPrimary, 92, 32, Theme.SecondaryBtnBorder);
        btnClose.Margin = new Padding(0);
        btnClose.Click += (_, _) => dlg.Close();
        btnFlow.Controls.Add(btnClose);

        if (isFiltered)
        {
            var vipCandidate = !string.IsNullOrWhiteSpace(senderEmail) ? senderEmail : from;
            if (!string.IsNullOrWhiteSpace(vipCandidate))
            {
                var btnVip = Theme.MakeButton("✓ Allow Sender (VIP)", Theme.EmeraldPrimary, Color.White, 165, 32, bold: true);
                btnVip.Margin = new Padding(0, 0, 8, 0);
                btnVip.Click += (_, _) =>
                {
                    AddSenderToVipAndSave(vipCandidate);
                    dlg.Close();
                };
                btnFlow.Controls.Add(btnVip);
            }
        }

        dlg.Controls.Add(body);
        dlg.Controls.Add(btnFlow);
        dlg.Controls.Add(banner);
        dlg.ShowDialog(this);
    }

    private static void AddDetailRow(TableLayoutPanel tbl, int row, string label, string value, Color valueColor, bool bold = false)
    {
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(new Label
        {
            Text = label,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Theme.TextMuted,
            AutoSize = true,
            Padding = new Padding(0, 4, 0, 4)
        }, 0, row);
        tbl.Controls.Add(new Label
        {
            Text = value,
            Font = new Font("Segoe UI", 9.25F, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = valueColor,
            AutoSize = true,
            MaximumSize = new Size(360, 0),
            Padding = new Padding(0, 4, 0, 4)
        }, 1, row);
    }

    private void LoadFiltersIntoForm(FilterConfig f)
    {
        _suppressFilterDirty = true;
        try
        {
            _chkFilterEnabled.Checked = f.Enabled;
            _chkFilterPromotions.Checked = f.FilterPromotions;
            _chkFilterNewsletters.Checked = f.FilterNewsletters;
            _chkFilterSocial.Checked = f.FilterSocial;
            _chkFilterNoReply.Checked = f.FilterNoReply;
            _txtBlockedSenders.Text = f.BlockedSenders;
            _txtBlockedSubjects.Text = f.BlockedSubjects;
            _txtVipSenders.Text = f.VipSenders;
            _txtVipKeywords.Text = f.VipKeywords;
            _filtersDirty = false;
        }
        finally
        {
            _suppressFilterDirty = false;
        }
    }

    private FilterConfig BuildFilterConfigFromForm() => new()
    {
        Enabled = _chkFilterEnabled.Checked,
        FilterPromotions = _chkFilterPromotions.Checked,
        FilterNewsletters = _chkFilterNewsletters.Checked,
        FilterSocial = _chkFilterSocial.Checked,
        FilterNoReply = _chkFilterNoReply.Checked,
        BlockedSenders = _txtBlockedSenders.Text.Trim(),
        BlockedSubjects = _txtBlockedSubjects.Text.Trim(),
        VipSenders = _txtVipSenders.Text.Trim(),
        VipKeywords = _txtVipKeywords.Text.Trim()
    };

    private void MarkFiltersDirty()
    {
        if (_suppressFilterDirty) return;
        _filtersDirty = true;
        _lblFilterSaveStatus.ForeColor = Theme.AmberSoftText;
        _lblFilterSaveStatus.Text = "● Unsaved changes";
    }

    private void SaveFiltersFromForm()
    {
        _config.Filters = BuildFilterConfigFromForm();
        _bridge.SendCommand("save_config", _config);
        _filtersDirty = false;
        _lblFilterSaveStatus.ForeColor = Theme.EmeraldPrimary;
        _lblFilterSaveStatus.Text = $"✓ Saved at {DateTime.Now:HH:mm:ss}";
        _kpiFilteredSub.Text = _config.Filters.Enabled ? "Smart filter active" : "Smart filter disabled";
    }

    private void RunFilterTest()
    {
        var sender = _txtTestSender.Text.Trim();
        var subject = _txtTestSubject.Text.Trim();
        var snippet = _txtTestSnippet.Text.Trim();

        var localResult = EvaluateFilterLocally(BuildFilterConfigFromForm(), sender, subject, snippet);

        _bridge.SendCommand("test_filter", new
        {
            from = sender,
            subject = subject,
            snippet = snippet
        });

        if (_filtersDirty)
        {
            _testFallbackTimer.Stop();
            _pendingFallbackTest = null;
            ApplyFilterTestResult(localResult, isLocalPreview: true);
            return;
        }

        _pendingFallbackTest = localResult;
        _testFallbackTimer.Stop();
        _testFallbackTimer.Start();
    }

    private void ApplyFilterTestResult(FilterTestResult result, bool isLocalPreview)
    {
        var suffix = isLocalPreview && _filtersDirty ? " (preview — save rules to apply)" : "";
        if (result.Pass)
        {
            var reasonText = string.IsNullOrWhiteSpace(result.Reason)
                ? "No filter rule matched"
                : result.Reason;
            _lblTestResultBadge.SetBadge(
                $"✓ ALLOW — {reasonText}{suffix}",
                Theme.EmeraldSoftBg,
                Theme.EmeraldSoftText,
                Theme.EmeraldSoftBorder);
        }
        else
        {
            var reasonText = string.IsNullOrWhiteSpace(result.Reason)
                ? "Blocked by filter"
                : result.Reason;
            _lblTestResultBadge.SetBadge(
                $"✕ BLOCKED — {reasonText}{suffix}",
                Theme.DangerSoftBg,
                Theme.DangerSoftText,
                Theme.DangerSoftBorder);
        }
    }

    public static FilterTestResult EvaluateFilterLocally(FilterConfig cfg, string from, string subject, string snippet)
    {
        if (!cfg.Enabled)
        {
            return new FilterTestResult { Pass = true, Reason = "Filtering disabled" };
        }

        var fromLower = (from ?? "").Trim().ToLowerInvariant();
        var senderEmail = ExtractEmailAddress(fromLower);
        var subjectLower = (subject ?? "").ToLowerInvariant();
        var snippetLower = (snippet ?? "").ToLowerInvariant();

        // 1. VIP Overrides first
        foreach (var vip in ParseTokenList(cfg.VipSenders))
        {
            if (MatchesSenderRule(fromLower, senderEmail, vip))
                return new FilterTestResult { Pass = true, Reason = "VIP override" };
        }
        foreach (var kw in ParseTokenList(cfg.VipKeywords))
        {
            if (subjectLower.Contains(kw) || snippetLower.Contains(kw))
                return new FilterTestResult { Pass = true, Reason = "VIP override" };
        }

        // 2. Explicit block rules
        foreach (var blk in ParseTokenList(cfg.BlockedSenders))
        {
            if (MatchesSenderRule(fromLower, senderEmail, blk))
                return new FilterTestResult { Pass = false, Reason = "Blocked sender" };
        }
        foreach (var kw in ParseTokenList(cfg.BlockedSubjects))
        {
            if (subjectLower.Contains(kw))
                return new FilterTestResult { Pass = false, Reason = "Blocked subject keyword" };
        }

        // 3. Smart preset rules
        if (cfg.FilterNoReply &&
            (senderEmail.Contains("noreply") || senderEmail.Contains("no-reply") ||
             senderEmail.Contains("donotreply") || senderEmail.Contains("do-not-reply")))
        {
            return new FilterTestResult { Pass = false, Reason = "No-reply sender" };
        }

        if (cfg.FilterSocial)
        {
            string[] socialDomains =
            [
                "facebookmail.com", "linkedin.com", "x.com", "twitter.com",
                "instagram.com", "tiktok.com", "redditmail.com", "pinterest.com",
                "discord.com", "youtube.com"
            ];
            foreach (var d in socialDomains)
            {
                if (senderEmail.EndsWith("@" + d, StringComparison.Ordinal) ||
                    senderEmail.EndsWith("." + d, StringComparison.Ordinal) ||
                    fromLower.Contains(d, StringComparison.Ordinal))
                {
                    return new FilterTestResult { Pass = false, Reason = "Social notification" };
                }
            }
        }

        if (cfg.FilterNewsletters)
        {
            string[] newsletterCues = ["newsletter", "digest", "weekly roundup", "view in browser"];
            foreach (var cue in newsletterCues)
            {
                if (subjectLower.Contains(cue) || snippetLower.Contains(cue))
                    return new FilterTestResult { Pass = false, Reason = "Newsletter / Bulk" };
            }
        }

        if (cfg.FilterPromotions)
        {
            string[] promoCues =
            [
                "% off", "promo", "discount", "sale", "black friday",
                "oferta", "desconto", "cupom", "frete grátis", "unsubscribe",
                "opt-out", "shop now", "limited time"
            ];
            foreach (var cue in promoCues)
            {
                if (subjectLower.Contains(cue) || snippetLower.Contains(cue))
                    return new FilterTestResult { Pass = false, Reason = "Promotions / Marketing" };
            }
        }

        return new FilterTestResult { Pass = true, Reason = "" };
    }

    private static string ExtractEmailAddress(string fromText)
    {
        var m = Regex.Match(fromText, @"<([^>]+)>");
        if (m.Success) return m.Groups[1].Value.Trim().ToLowerInvariant();
        var m2 = Regex.Match(fromText, @"[a-z0-9._%+\-]+@[a-z0-9.\-]+\.[a-z]{2,}", RegexOptions.IgnoreCase);
        return m2.Success ? m2.Value.Trim().ToLowerInvariant() : fromText.Trim().ToLowerInvariant();
    }

    private static bool MatchesSenderRule(string fromLower, string senderEmail, string rule)
    {
        var r = rule.ToLowerInvariant();
        if (r.StartsWith("@", StringComparison.Ordinal))
        {
            return senderEmail.EndsWith(r, StringComparison.Ordinal) ||
                   fromLower.Contains(r, StringComparison.Ordinal);
        }
        return senderEmail == r || senderEmail.Contains(r, StringComparison.Ordinal) || fromLower.Contains(r, StringComparison.Ordinal);
    }

    private static List<string> ParseTokenList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new List<string>();
        return raw.Split([',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim().ToLowerInvariant())
            .Where(s => s.Length > 0)
            .ToList();
    }

    private void ToggleBot()
    {
        _bridge.SendCommand(_status.BotRunning ? "stop_bot" : "start_bot");
    }

    private void RefreshAccountsList()
    {
        _lvAccounts.BeginUpdate();
        _lvAccounts.Items.Clear();
        foreach (var acc in _config.Accounts)
        {
            var lvi = new ListViewItem(acc.Label);
            lvi.SubItems.Add(acc.Email);
            lvi.SubItems.Add($"{acc.Host}:{acc.Port}");
            lvi.SubItems.Add(string.IsNullOrEmpty(acc.Password) ? "(empty)" : "••••••••••••");
            _lvAccounts.Items.Add(lvi);
        }
        Theme.ApplyRowStriping(_lvAccounts);
        _lvAccounts.EndUpdate();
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
        _lblSaveStatus.Text = $"✓ Saved at {DateTime.Now:HH:mm:ss}";
    }

    private void AppendLog(string level, string message)
    {
        var tsColor = Color.FromArgb(100, 116, 139);
        var (tag, tagColor, msgColor) = level switch
        {
            "error" => ("[ERROR]", Color.FromArgb(248, 113, 113), Color.FromArgb(254, 202, 202)),
            "warn" => ("[WARN] ", Color.FromArgb(251, 191, 36), Color.FromArgb(254, 243, 199)),
            _ => ("[INFO] ", Color.FromArgb(56, 189, 248), Theme.LogText)
        };

        AppendColoredText($"[{DateTime.Now:HH:mm:ss}] ", tsColor);
        AppendColoredText($"{tag} ", tagColor);
        AppendColoredText($"{message}{Environment.NewLine}", msgColor);

        _logLineCount++;
        if (_rtbLog.Lines.Length > 500)
        {
            _rtbLog.Select(0, _rtbLog.GetFirstCharIndexFromLine(100));
            _rtbLog.SelectedText = "";
        }

        _lblLogCount.Text = $"{_logLineCount} entries";
        _rtbLog.SelectionStart = _rtbLog.TextLength;
        _rtbLog.ScrollToCaret();
    }

    private void AppendColoredText(string text, Color color)
    {
        _rtbLog.SelectionStart = _rtbLog.TextLength;
        _rtbLog.SelectionLength = 0;
        _rtbLog.SelectionColor = color;
        _rtbLog.AppendText(text);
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

        _countdownTimer.Stop();
        _kpiFlashTimer.Stop();
        _testFallbackTimer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
    }

    private void ExitApplication()
    {
        _isExiting = true;
        _countdownTimer.Stop();
        _kpiFlashTimer.Stop();
        _testFallbackTimer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        Close();
        Application.Exit();
    }

    public void ForceExitForTest()
    {
        _isExiting = true;
        _countdownTimer.Stop();
        _kpiFlashTimer.Stop();
        _testFallbackTimer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        Close();
        Application.ExitThread();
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

    private static Label MakeSettingLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        ForeColor = Theme.TextPrimary,
        BackColor = Color.White,
        Font = new Font("Segoe UI", 9.25F, FontStyle.Bold),
        Padding = new Padding(0, 4, 0, 0)
    };

    private static Label MakeHintLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        ForeColor = Theme.TextMuted,
        BackColor = Color.White,
        Padding = new Padding(8, 4, 0, 0)
    };
}
