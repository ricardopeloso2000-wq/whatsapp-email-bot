using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace WhatsAppEmailBot;

public sealed class NodeBridge : IDisposable
{
    private const string IpcPrefix = "@@IPC@@";
    private readonly Process _process;
    private readonly StreamWriter _stdin;
    private readonly object _writeLock = new();
    private bool _disposed;

    public string ProjectRoot { get; }

    public event Action<BotConfig>? OnConfigReceived;
    public event Action<BotStatus>? OnStatusChanged;
    public event Action<string[]>? OnQrReceived;
    public event Action<string, string>? OnLogReceived;
    public event Action<ForwardedEmailItem>? OnEmailForwarded;
    public event Action<FilteredEmailItem>? OnEmailFiltered;
    public event Action<FilterTestResult>? OnFilterTestResult;
    public event Action<List<WhatsAppGroupInfo>>? OnGroupsReceived;
    public event Action<string>? OnErrorNotice;
    public event Action<int>? OnProcessExited;

    public NodeBridge()
    {
        ProjectRoot = ResolveProjectRoot();
        var nodeExe = ResolveNodeExecutable();
        var bridgeScript = Path.Combine(ProjectRoot, "guiBridge.js");

        if (!File.Exists(bridgeScript))
        {
            throw new FileNotFoundException($"Could not find guiBridge.js in {ProjectRoot}", bridgeScript);
        }

        var psi = new ProcessStartInfo
        {
            FileName = nodeExe,
            Arguments = $"\"{bridgeScript}\"",
            WorkingDirectory = ProjectRoot,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        _process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        _process.Exited += (_, _) => OnProcessExited?.Invoke(_process.ExitCode);
        _process.Start();

        _stdin = _process.StandardInput;

        Task.Run(ReadStdoutLoop);
        Task.Run(ReadStderrLoop);
    }

    public static string ResolveProjectRoot()
    {
        var candidates = new[]
        {
            Path.GetDirectoryName(Environment.ProcessPath),
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory()
        };

        foreach (var start in candidates)
        {
            if (string.IsNullOrWhiteSpace(start)) continue;
            var dir = new DirectoryInfo(start);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "guiBridge.js")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        throw new DirectoryNotFoundException("Could not locate project folder containing guiBridge.js.");
    }

    private static string ResolveNodeExecutable()
    {
        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var entry in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(entry.Trim(), "node.exe");
            if (File.Exists(candidate)) return candidate;
        }

        var fallbacks = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "nodejs", "node.exe")
        };

        foreach (var fb in fallbacks)
        {
            if (File.Exists(fb)) return fb;
        }

        throw new FileNotFoundException("Node.js (node.exe) was not found. Please install Node.js from https://nodejs.org.");
    }

    public void SendCommand(string cmd, object? payload = null)
    {
        if (_disposed || _process.HasExited) return;

        var json = JsonSerializer.Serialize(new { cmd, payload }, JsonDefaults.Compact);
        lock (_writeLock)
        {
            if (_disposed || _process.HasExited) return;
            _stdin.WriteLine(json);
            _stdin.Flush();
        }
    }

    private async Task ReadStdoutLoop()
    {
        try
        {
            while (!_process.StandardOutput.EndOfStream)
            {
                var line = await _process.StandardOutput.ReadLineAsync();
                if (line == null) break;

                if (!line.StartsWith(IpcPrefix, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        OnLogReceived?.Invoke("info", line);
                    }
                    continue;
                }

                var rawJson = line[IpcPrefix.Length..];
                HandleIpcMessage(rawJson);
            }
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                OnLogReceived?.Invoke("error", $"IPC read error: {ex.Message}");
            }
        }
    }

    private async Task ReadStderrLoop()
    {
        try
        {
            while (!_process.StandardError.EndOfStream)
            {
                var line = await _process.StandardError.ReadLineAsync();
                if (line == null) break;
                if (!string.IsNullOrWhiteSpace(line))
                {
                    OnLogReceived?.Invoke("error", line);
                }
            }
        }
        catch
        {
            // Ignore stream close during shutdown
        }
    }

    private void HandleIpcMessage(string rawJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            var type = root.GetProperty("type").GetString();
            if (!root.TryGetProperty("data", out var data)) return;

            switch (type)
            {
                case "config":
                    var cfg = JsonSerializer.Deserialize<BotConfig>(data.GetRawText(), JsonDefaults.Options);
                    if (cfg != null) OnConfigReceived?.Invoke(cfg);
                    break;

                case "status":
                    var status = JsonSerializer.Deserialize<BotStatus>(data.GetRawText(), JsonDefaults.Options);
                    if (status != null) OnStatusChanged?.Invoke(status);
                    break;

                case "qr":
                    if (data.TryGetProperty("matrix", out var matrixEl))
                    {
                        var matrix = JsonSerializer.Deserialize<string[]>(matrixEl.GetRawText(), JsonDefaults.Options);
                        if (matrix != null) OnQrReceived?.Invoke(matrix);
                    }
                    break;

                case "log":
                    var level = data.TryGetProperty("level", out var lvlEl) ? lvlEl.GetString() ?? "info" : "info";
                    var message = data.TryGetProperty("message", out var msgEl) ? msgEl.GetString() ?? "" : "";
                    if (!string.IsNullOrWhiteSpace(message)) OnLogReceived?.Invoke(level, message);
                    break;

                case "email_forwarded":
                    var email = JsonSerializer.Deserialize<ForwardedEmailItem>(data.GetRawText(), JsonDefaults.Options);
                    if (email != null) OnEmailForwarded?.Invoke(email);
                    break;

                case "email_filtered":
                    var filtered = JsonSerializer.Deserialize<FilteredEmailItem>(data.GetRawText(), JsonDefaults.Options);
                    if (filtered != null) OnEmailFiltered?.Invoke(filtered);
                    break;

                case "filter_test_result":
                    var testResult = JsonSerializer.Deserialize<FilterTestResult>(data.GetRawText(), JsonDefaults.Options);
                    if (testResult != null) OnFilterTestResult?.Invoke(testResult);
                    break;

                case "groups":
                    if (data.TryGetProperty("groups", out var groupsEl))
                    {
                        var groups = JsonSerializer.Deserialize<List<WhatsAppGroupInfo>>(groupsEl.GetRawText(), JsonDefaults.Options);
                        if (groups != null) OnGroupsReceived?.Invoke(groups);
                    }
                    break;

                case "error_notice":
                    var errMsg = data.TryGetProperty("message", out var errEl) ? errEl.GetString() ?? "Unknown error" : "Unknown error";
                    OnErrorNotice?.Invoke(errMsg);
                    break;
            }
        }
        catch (Exception ex)
        {
            OnLogReceived?.Invoke("error", $"Malformed IPC event: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        try
        {
            SendCommand("shutdown");
            if (!_process.HasExited)
            {
                _process.WaitForExit(1200);
            }
        }
        catch
        {
            // Ignore shutdown errors
        }

        _disposed = true;
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore process kill errors
        }

        _process.Dispose();
    }
}
