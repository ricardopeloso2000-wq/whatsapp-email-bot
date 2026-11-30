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

public sealed class FilterConfig
{
    public bool Enabled { get; set; } = true;
    public bool FilterPromotions { get; set; } = true;
    public bool FilterNewsletters { get; set; } = false;
    public bool FilterSocial { get; set; } = false;
    public bool FilterNoReply { get; set; } = false;
    public string BlockedSenders { get; set; } = "";
    public string BlockedSubjects { get; set; } = "";
    public string VipSenders { get; set; } = "";
    public string VipKeywords { get; set; } = "";

    public FilterConfig Clone() => new()
    {
        Enabled = Enabled,
        FilterPromotions = FilterPromotions,
        FilterNewsletters = FilterNewsletters,
        FilterSocial = FilterSocial,
        FilterNoReply = FilterNoReply,
        BlockedSenders = BlockedSenders,
        BlockedSubjects = BlockedSubjects,
        VipSenders = VipSenders,
        VipKeywords = VipKeywords
    };
}

public sealed class BotConfig
{
    public string MyNumber { get; set; } = "";
    public string GroupName { get; set; } = "";
    public int PollIntervalMs { get; set; } = 120000;
    public int MaxEmailsPerPoll { get; set; } = 5;
    public List<EmailAccount> Accounts { get; set; } = new();
    public FilterConfig Filters { get; set; } = new();
}

public sealed class BotStatus
{
    public bool BotRunning { get; set; }
    public string WaState { get; set; } = "stopped";
    public string AccountJid { get; set; } = "";
    public bool IsPolling { get; set; }
    public bool HasSavedSession { get; set; }
    public int TotalForwarded { get; set; }
    public int TotalFiltered { get; set; }
    public string? LastCheckTime { get; set; }
    public long? NextCheckAt { get; set; }
    public int PollIntervalMs { get; set; }
}

public sealed class ForwardedEmailItem
{
    public string Time { get; set; } = "";
    public string AccountLabel { get; set; } = "";
    public string From { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Date { get; set; } = "";
}

public sealed class FilteredEmailItem
{
    public string Time { get; set; } = "";
    public string AccountLabel { get; set; } = "";
    public string From { get; set; } = "";
    public string SenderEmail { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Reason { get; set; } = "";
}

public sealed class FilterTestResult
{
    public bool Pass { get; set; }
    public string Reason { get; set; } = "";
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
