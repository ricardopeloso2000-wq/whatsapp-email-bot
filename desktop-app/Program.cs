namespace WhatsAppEmailBot;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\WhatsAppEmailBot_SingleInstance";
    private const string ActivateEventName = @"Local\WhatsAppEmailBot_ActivateEvent";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
        {
            var outputFile = args.Length > 1 ? args[1] : null;
            return RunSelfTest(outputFile);
        }

        bool startMinimized = args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool isFirstInstance);
        using var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);

        if (!isFirstInstance)
        {
            activateEvent.Set();
            return 0;
        }

        ApplicationConfiguration.Initialize();

        try
        {
            using var bridge = new NodeBridge();
            using var form = new MainForm(bridge, startMinimized);

            using var cts = new CancellationTokenSource();
            var listenerTask = Task.Run(() =>
            {
                while (!cts.IsCancellationRequested)
                {
                    if (activateEvent.WaitOne(250))
                    {
                        if (!form.IsDisposed)
                        {
                            try
                            {
                                form.BeginInvoke(() => form.RestoreFromTray());
                            }
                            catch
                            {
                                // Form closing
                            }
                        }
                    }
                }
            });

            Application.Run(form);
            cts.Cancel();
            listenerTask.Wait(500);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Failed to start WhatsApp Email Bot:\n\n{ex.Message}",
                "Startup Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return 1;
        }
    }

    private static int RunSelfTest(string? outputFile)
    {
        try
        {
            using var bridge = new NodeBridge();
            BotConfig? gotConfig = null;
            BotStatus? gotStatus = null;
            var logs = new List<string>();
            var done = new ManualResetEventSlim(false);

            bridge.OnLogReceived += (lvl, msg) => logs.Add($"[{lvl}] {msg}");
            bridge.OnConfigReceived += cfg =>
            {
                gotConfig = cfg;
                if (gotConfig != null && gotStatus != null) done.Set();
            };

            bridge.OnStatusChanged += status =>
            {
                gotStatus = status;
                if (gotConfig != null && gotStatus != null) done.Set();
            };

            bridge.SendCommand("init", new { autoStart = false });

            if (!done.Wait(TimeSpan.FromSeconds(8)) || gotConfig == null || gotStatus == null)
            {
                WriteSelfTestResult(outputFile, $"SELF_TEST_FAIL timeout waiting for config/status | logs={string.Join("; ", logs)}");
                return 1;
            }

            // Verify icon extraction and QR bitmap rendering
            using var icon = !string.IsNullOrEmpty(Environment.ProcessPath)
                ? Icon.ExtractAssociatedIcon(Environment.ProcessPath)
                : null;
            using var qrBmp = MainForm.RenderQrBitmap(["101", "010", "101"]);

            if (qrBmp.Width <= 0 || qrBmp.Height <= 0)
            {
                WriteSelfTestResult(outputFile, "SELF_TEST_FAIL invalid QR bitmap");
                return 1;
            }

            var line = $"SELF_TEST_OK accounts={gotConfig.Accounts.Count} hasSession={gotStatus.HasSavedSession} iconLoaded={icon != null} qrSize={qrBmp.Width}x{qrBmp.Height}";
            WriteSelfTestResult(outputFile, line);
            return 0;
        }
        catch (Exception ex)
        {
            WriteSelfTestResult(outputFile, $"SELF_TEST_FAIL {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static void WriteSelfTestResult(string? outputFile, string content)
    {
        Console.WriteLine(content);
        if (!string.IsNullOrWhiteSpace(outputFile))
        {
            File.WriteAllText(outputFile, content);
        }
    }
}
