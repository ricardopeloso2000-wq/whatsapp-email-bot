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
    private readonly Button _btnOk = new();
    private readonly Button _btnCancel = new();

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
        ClientSize = new Size(460, 360);
        Font = new Font("Segoe UI", 9.5F);
        BackColor = Color.White;

        BuildLayout(existing);
    }

    private void BuildLayout(EmailAccount? existing)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            ColumnCount = 2,
            RowCount = 8,
            AutoSize = false
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Provider preset
        panel.Controls.Add(MakeLabel("Provider:"), 0, 0);
        _cmbProvider.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbProvider.Dock = DockStyle.Fill;
        foreach (var p in Presets) _cmbProvider.Items.Add(p.Name);
        panel.Controls.Add(_cmbProvider, 1, 0);

        // Label
        panel.Controls.Add(MakeLabel("Account Label:"), 0, 1);
        _txtLabel.Dock = DockStyle.Fill;
        _txtLabel.PlaceholderText = "e.g. Personal Gmail";
        _txtLabel.Text = Account.Label;
        panel.Controls.Add(_txtLabel, 1, 1);

        // Email
        panel.Controls.Add(MakeLabel("Email Address:"), 0, 2);
        _txtEmail.Dock = DockStyle.Fill;
        _txtEmail.PlaceholderText = "you@gmail.com";
        _txtEmail.Text = Account.Email;
        panel.Controls.Add(_txtEmail, 1, 2);

        // Password
        panel.Controls.Add(MakeLabel("App Password:"), 0, 3);
        _txtPassword.Dock = DockStyle.Fill;
        _txtPassword.UseSystemPasswordChar = true;
        _txtPassword.PlaceholderText = "16-character Gmail App Password";
        _txtPassword.Text = Account.Password;
        panel.Controls.Add(_txtPassword, 1, 3);

        // Show password toggle
        _chkShowPassword.Text = "Show password";
        _chkShowPassword.AutoSize = true;
        _chkShowPassword.CheckedChanged += (_, _) =>
        {
            _txtPassword.UseSystemPasswordChar = !_chkShowPassword.Checked;
        };
        panel.Controls.Add(new Label(), 0, 4);
        panel.Controls.Add(_chkShowPassword, 1, 4);

        // IMAP Host
        panel.Controls.Add(MakeLabel("IMAP Host:"), 0, 5);
        _txtHost.Dock = DockStyle.Fill;
        _txtHost.Text = Account.Host;
        panel.Controls.Add(_txtHost, 1, 5);

        // IMAP Port
        panel.Controls.Add(MakeLabel("IMAP Port:"), 0, 6);
        _numPort.Minimum = 1;
        _numPort.Maximum = 65535;
        _numPort.Value = Math.Clamp(Account.Port, 1, 65535);
        _numPort.Width = 100;
        panel.Controls.Add(_numPort, 1, 6);

        // Buttons row
        var btnFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 10, 0, 0)
        };

        _btnCancel.Text = "Cancel";
        _btnCancel.Width = 90;
        _btnCancel.Height = 32;
        _btnCancel.DialogResult = DialogResult.Cancel;

        _btnOk.Text = "Save Account";
        _btnOk.Width = 120;
        _btnOk.Height = 32;
        _btnOk.BackColor = Color.FromArgb(18, 140, 126);
        _btnOk.ForeColor = Color.White;
        _btnOk.FlatStyle = FlatStyle.Flat;
        _btnOk.FlatAppearance.BorderSize = 0;
        _btnOk.Click += OnSaveClick;

        btnFlow.Controls.Add(_btnCancel);
        btnFlow.Controls.Add(_btnOk);
        panel.Controls.Add(new Label(), 0, 7);
        panel.Controls.Add(btnFlow, 1, 7);

        for (int i = 0; i < 7; i++)
        {
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, i == 4 ? 30 : 38));
        }
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        Controls.Add(panel);
        AcceptButton = _btnOk;
        CancelButton = _btnCancel;

        // Match initial preset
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
