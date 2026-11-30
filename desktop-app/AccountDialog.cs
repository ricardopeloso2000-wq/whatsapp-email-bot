using System.ComponentModel;

namespace WhatsAppEmailBot;

public sealed class AccountDialog : Form
{
    private readonly ComboBox _cmbProvider = new();
    private readonly TextBox _txtLabel = new();
    private readonly TextBox _txtEmail = new();
    private readonly TextBox _txtPassword = new();
    private readonly CheckBox _chkShowPassword = new();
    private readonly TextBox _txtHost = new();
    private readonly NumericUpDown _numPort = new();
    private readonly Button _btnOk;
    private readonly Button _btnCancel;

    private static readonly (string Name, string Host, int Port)[] Presets =
    [
        ("Gmail (App Password)", "imap.gmail.com", 993),
        ("Outlook / Hotmail", "outlook.office365.com", 993),
        ("Yahoo Mail", "imap.mail.yahoo.com", 993),
        ("iCloud Mail", "imap.mail.me.com", 993),
        ("Custom IMAP", "", 993)
    ];

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public EmailAccount Account { get; private set; }

    public AccountDialog(EmailAccount? existing = null)
    {
        Account = existing != null
            ? new EmailAccount
            {
                Label = existing.Label,
                Email = existing.Email,
                Password = existing.Password,
                Host = existing.Host,
                Port = existing.Port,
                Tls = existing.Tls
            }
            : new EmailAccount();

        Text = existing == null ? "Add Email Account" : "Edit Email Account";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(490, 425);
        Font = new Font("Segoe UI", 9.5F);
        BackColor = Color.White;

        _btnCancel = Theme.MakeButton("Cancel", Theme.SecondaryBtnBg, Theme.TextPrimary, 96, 34, Theme.SecondaryBtnBorder);
        _btnOk = Theme.MakeButton("Save Account", Theme.EmeraldPrimary, Color.White, 132, 34, bold: true);

        BuildLayout(existing);
    }

    private void BuildLayout(EmailAccount? existing)
    {
        var banner = new Panel
        {
            Dock = DockStyle.Top,
            Height = 60,
            Padding = new Padding(18, 10, 18, 10)
        };
        banner.Paint += (_, e) => Theme.PaintTealBanner(e.Graphics, banner.ClientRectangle);

        var lblHeader = new Label
        {
            Text = existing == null ? "Add Email Account" : "Edit Email Account",
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(18, 10)
        };
        var lblSub = new Label
        {
            Text = "Configure IMAP access (Gmail/iCloud require a 16-char App Password)",
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Theme.HeaderSubtext,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(18, 34)
        };
        banner.Controls.Add(lblHeader);
        banner.Controls.Add(lblSub);

        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20, 14, 20, 16),
            ColumnCount = 2,
            RowCount = 8,
            BackColor = Color.White
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        panel.Controls.Add(MakeLabel("Provider:"), 0, 0);
        _cmbProvider.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbProvider.Dock = DockStyle.Fill;
        foreach (var p in Presets) _cmbProvider.Items.Add(p.Name);
        panel.Controls.Add(_cmbProvider, 1, 0);

        panel.Controls.Add(MakeLabel("Account Label:"), 0, 1);
        _txtLabel.Dock = DockStyle.Fill;
        _txtLabel.PlaceholderText = "e.g. Personal Gmail";
        _txtLabel.Text = Account.Label;
        panel.Controls.Add(_txtLabel, 1, 1);

        panel.Controls.Add(MakeLabel("Email Address:"), 0, 2);
        _txtEmail.Dock = DockStyle.Fill;
        _txtEmail.PlaceholderText = "you@gmail.com";
        _txtEmail.Text = Account.Email;
        panel.Controls.Add(_txtEmail, 1, 2);

        panel.Controls.Add(MakeLabel("App Password:"), 0, 3);
        _txtPassword.Dock = DockStyle.Fill;
        _txtPassword.UseSystemPasswordChar = true;
        _txtPassword.PlaceholderText = "16-character Gmail App Password";
        _txtPassword.Text = Account.Password;
        panel.Controls.Add(_txtPassword, 1, 3);

        _chkShowPassword.Text = "Show password";
        _chkShowPassword.AutoSize = true;
        _chkShowPassword.ForeColor = Theme.TextSecondary;
        _chkShowPassword.CheckedChanged += (_, _) =>
        {
            _txtPassword.UseSystemPasswordChar = !_chkShowPassword.Checked;
        };
        panel.Controls.Add(new Label(), 0, 4);
        panel.Controls.Add(_chkShowPassword, 1, 4);

        panel.Controls.Add(MakeLabel("IMAP Host:"), 0, 5);
        _txtHost.Dock = DockStyle.Fill;
        _txtHost.Text = Account.Host;
        panel.Controls.Add(_txtHost, 1, 5);

        panel.Controls.Add(MakeLabel("IMAP Port:"), 0, 6);
        _numPort.Minimum = 1;
        _numPort.Maximum = 65535;
        _numPort.Value = Math.Clamp(Account.Port, 1, 65535);
        _numPort.Width = 100;
        panel.Controls.Add(_numPort, 1, 6);

        var btnFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 10, 0, 0)
        };

        _btnCancel.DialogResult = DialogResult.Cancel;
        _btnCancel.Margin = new Padding(0);
        _btnOk.Margin = new Padding(0, 0, 8, 0);
        _btnOk.Click += OnSaveClick;

        btnFlow.Controls.Add(_btnCancel);
        btnFlow.Controls.Add(_btnOk);
        panel.Controls.Add(new Label(), 0, 7);
        panel.Controls.Add(btnFlow, 1, 7);

        for (int i = 0; i < 7; i++)
        {
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, i == 4 ? 30 : 40));
        }
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        Controls.Add(panel);
        Controls.Add(banner);
        AcceptButton = _btnOk;
        CancelButton = _btnCancel;

        int presetIndex = Array.FindIndex(Presets, p =>
            string.Equals(p.Host, Account.Host, StringComparison.OrdinalIgnoreCase) && p.Port == Account.Port);
        _cmbProvider.SelectedIndex = presetIndex >= 0 ? presetIndex : Presets.Length - 1;

        _cmbProvider.SelectedIndexChanged += (_, _) =>
        {
            var idx = _cmbProvider.SelectedIndex;
            if (idx >= 0 && idx < Presets.Length - 1)
            {
                _txtHost.Text = Presets[idx].Host;
                _numPort.Value = Presets[idx].Port;
            }
        };

        if (existing == null)
        {
            _txtLabel.Focus();
        }
    }

    private static Label MakeLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        ForeColor = Theme.TextPrimary,
        Font = new Font("Segoe UI", 9.25F, FontStyle.Bold),
        Padding = new Padding(0, 4, 0, 0)
    };

    private void OnSaveClick(object? sender, EventArgs e)
    {
        var email = _txtEmail.Text.Trim();
        var password = _txtPassword.Text;
        var host = _txtHost.Text.Trim();

        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            MessageBox.Show(this, "Please enter a valid email address.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtEmail.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            MessageBox.Show(this, "Please enter your email App Password.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtPassword.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            MessageBox.Show(this, "Please enter an IMAP host.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtHost.Focus();
            return;
        }

        Account = new EmailAccount
        {
            Label = string.IsNullOrWhiteSpace(_txtLabel.Text) ? email : _txtLabel.Text.Trim(),
            Email = email,
            Password = password,
            Host = host,
            Port = (int)_numPort.Value,
            Tls = true
        };

        DialogResult = DialogResult.OK;
        Close();
    }
}
