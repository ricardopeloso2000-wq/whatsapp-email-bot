using System.Drawing.Imaging;
using System.Text.Json;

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

        if (args.Length > 1 && string.Equals(args[0], "--screenshot", StringComparison.OrdinalIgnoreCase))
        {
            var outputPngPath = args[1];
            int tabIndex = args.Length > 2 && int.TryParse(args[2], out var parsedTab) ? parsedTab : 0;
            return RunScreenshot(outputPngPath, tabIndex);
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

    private static int RunScreenshot(string outputPngPath, int tabIndex)
    {
        try
        {
            var fullPath = Path.GetFullPath(outputPngPath);
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            ApplicationConfiguration.Initialize();

            using var bridge = new NodeBridge();
            using var form = new MainForm(bridge, startMinimized: false);
            form.WindowState = FormWindowState.Normal;
            form.Size = new Size(1080, 740);
            form.StartPosition = FormStartPosition.CenterScreen;
            form.SelectTab(tabIndex);

            using var timer = new System.Windows.Forms.Timer { Interval = 700 };
            Exception? captureError = null;

            form.Shown += (_, _) => timer.Start();
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try
                {
                    form.SelectTab(tabIndex);
                    form.PerformLayout();
                    form.Update();
                    Application.DoEvents();

                    using var bmp = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(fullPath, ImageFormat.Png);
                }
                catch (Exception ex)
                {
                    captureError = ex;
                }
                finally
                {
                    form.ForceExitForTest();
                }
            };

            Application.Run(form);

            if (captureError != null)
            {
                Console.Error.WriteLine($"SCREENSHOT_FAIL {captureError.GetType().Name}: {captureError.Message}");
                return 1;
            }

            Console.WriteLine($"SCREENSHOT_OK {fullPath} tab={tabIndex}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SCREENSHOT_FAIL {ex.GetType().Name}: {ex.Message}");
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

            // Verify FilterConfig defaults, serialization, and local evaluation
            var filterCfg = new FilterConfig();
            var roundTripped = JsonSerializer.Deserialize<FilterConfig>(
                JsonSerializer.Serialize(filterCfg, JsonDefaults.Compact),
                JsonDefaults.Options);
            if (roundTripped == null || !roundTripped.Enabled || !roundTripped.FilterPromotions)
            {
                WriteSelfTestResult(outputFile, "SELF_TEST_FAIL FilterConfig serialization/defaults check failed");
                return 1;
            }

            var promoEval = MainForm.EvaluateFilterLocally(roundTripped, "deals@store.com", "50% OFF Sale!", "");
            if (promoEval.Pass)
            {
                WriteSelfTestResult(outputFile, "SELF_TEST_FAIL expected promo test email to be blocked");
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

            var line = $"SELF_TEST_OK accounts={gotConfig.Accounts.Count} hasSession={gotStatus.HasSavedSession} filtersEnabled={gotConfig.Filters.Enabled} iconLoaded={icon != null} qrSize={qrBmp.Width}x{qrBmp.Height}";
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
