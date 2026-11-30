using System.Text.Json;

namespace WhatsAppEmailBot;

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static readonly JsonSerializerOptions Compact = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };
}

public sealed class EmailAccount
{
    public string Label { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string Host { get; set; } = "imap.gmail.com";
    public int Port { get; set; } = 993;
    public bool Tls { get; set; } = true;
}

public sealed class BotConfig
{
    public string MyNumber { get; set; } = "";
    public string GroupName { get; set; } = "";
    public int PollIntervalMs { get; set; } = 120000;
    public int MaxEmailsPerPoll { get; set; } = 5;
    public List<EmailAccount> Accounts { get; set; } = new();
}

public sealed class BotStatus
{
    public bool BotRunning { get; set; }
    public string WaState { get; set; } = "stopped";
    public string AccountJid { get; set; } = "";
    public bool IsPolling { get; set; }
    public bool HasSavedSession { get; set; }
    public int TotalForwarded { get; set; }
    public string? LastCheckTime { get; set; }
}

public sealed class ForwardedEmailItem
{
    public string Time { get; set; } = "";
    public string AccountLabel { get; set; } = "";
    public string From { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Date { get; set; } = "";
}

public sealed class WhatsAppGroupInfo
{
    public string Id { get; set; } = "";
    public string Subject { get; set; } = "";
    public int Size { get; set; }
}

public sealed class UiPreferences
{
    public bool MinimizeToTrayOnClose { get; set; } = true;
}
