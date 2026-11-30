using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace WhatsAppEmailBot;

public sealed class NodeBridge : IDisposable
{
    private const string IpcPrefix = "@@IPC@@";
    private const string PayloadZipResource = "WhatsAppEmailBot.payload.zip";
    private const string PayloadVersionResource = "WhatsAppEmailBot.payload.version";

    private readonly Process _process;
    private readonly StreamWriter _stdin;
    private readonly object _writeLock = new();
    private bool _disposed;

    public string ProjectRoot { get; }
    public bool IsStandaloneMode { get; }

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
        string nodeExe;
        string bridgeScript;

        var localRepo = TryResolveLocalRepoRoot();
        if (localRepo != null)
        {
            IsStandaloneMode = false;
            ProjectRoot = localRepo;
            nodeExe = ResolveNodeExecutable();
            bridgeScript = Path.Combine(ProjectRoot, "guiBridge.js");
        }
        else if (HasEmbeddedPayload())
        {
            IsStandaloneMode = true;
            var (dataDir, runtimeDir) = EnsureStandaloneRuntime();
            ProjectRoot = dataDir;
            nodeExe = Path.Combine(runtimeDir, "node.exe");
            bridgeScript = Path.Combine(runtimeDir, "guiBridge.js");
        }
        else
        {
            throw new DirectoryNotFoundException("Could not locate project folder containing guiBridge.js.");
        }

        if (!File.Exists(bridgeScript))
        {
            throw new FileNotFoundException($"Could not find guiBridge.js at {bridgeScript}", bridgeScript);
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

        if (IsStandaloneMode)
        {
            psi.Environment["APP_DATA_DIR"] = ProjectRoot;
        }

        _process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        _process.Exited += (_, _) => OnProcessExited?.Invoke(_process.ExitCode);
        _process.Start();

        _stdin = _process.StandardInput;

        Task.Run(ReadStdoutLoop);
        Task.Run(ReadStderrLoop);
    }

    private static bool HasEmbeddedPayload()
    {
        var asm = Assembly.GetExecutingAssembly();
        return asm.GetManifestResourceInfo(PayloadZipResource) != null;
    }

    private static (string DataDir, string RuntimeDir) EnsureStandaloneRuntime()
    {
        var customDataDir = Environment.GetEnvironmentVariable("WHATSAPP_BOT_DATA_DIR");
        var dataDir = !string.IsNullOrWhiteSpace(customDataDir)
            ? Path.GetFullPath(customDataDir)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhatsAppEmailBot");

        Directory.CreateDirectory(dataDir);
        var runtimeDir = Path.Combine(dataDir, "runtime");

        var asm = Assembly.GetExecutingAssembly();
        var embeddedVersion = ReadEmbeddedText(asm, PayloadVersionResource)?.Trim() ?? "1";
        var versionFile = Path.Combine(runtimeDir, "payload.version");
        var installedVersion = File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim() : "";

        bool needsExtract =
            installedVersion != embeddedVersion ||
            !File.Exists(Path.Combine(runtimeDir, "node.exe")) ||
            !File.Exists(Path.Combine(runtimeDir, "guiBridge.js"));

        if (needsExtract)
        {
            var tempDir = Path.Combine(dataDir, $"runtime.extract.{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                using var zipStream = asm.GetManifestResourceStream(PayloadZipResource)
                    ?? throw new InvalidOperationException("Embedded payload.zip resource could not be opened.");
                using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read);
                archive.ExtractToDirectory(tempDir, overwriteFiles: true);
                File.WriteAllText(Path.Combine(tempDir, "payload.version"), embeddedVersion);

                if (Directory.Exists(runtimeDir))
                {
                    Directory.Delete(runtimeDir, recursive: true);
                }
                Directory.Move(tempDir, runtimeDir);
            }
            catch
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
                throw;
            }
        }

        return (dataDir, runtimeDir);
    }

    private static string? ReadEmbeddedText(Assembly asm, string resourceName)
    {
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream == null) return null;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string? TryResolveLocalRepoRoot()
    {
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath);
        if (!string.IsNullOrWhiteSpace(exeDir))
        {
            if (File.Exists(Path.Combine(exeDir, "guiBridge.js")))
            {
                return exeDir;
            }

            // During development (running from desktop-app\bin\...), walk up to locate repo root
            if (exeDir.Contains($"{Path.DirectorySeparatorChar}desktop-app{Path.DirectorySeparatorChar}bin", StringComparison.OrdinalIgnoreCase))
            {
                var dir = new DirectoryInfo(exeDir);
                while (dir != null)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "guiBridge.js")))
                    {
                        return dir.FullName;
                    }
                    dir = dir.Parent;
                }
            }
        }

        if (!HasEmbeddedPayload())
        {
            var cwd = Directory.GetCurrentDirectory();
            if (File.Exists(Path.Combine(cwd, "guiBridge.js")))
            {
                return cwd;
            }
        }

        return null;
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
