using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace UFMT.UnrealEngine
{
    internal static class UnrealProcessRunner
    {
        private static string SkinPythonScriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "PythonScripts", "UE_Import_Skin.py").Replace("\\", "/");
        private static string EmotePythonScriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "PythonScripts", "UE_Import_Emote.py").Replace("\\", "/");
        private static string PickaxePythonScriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "PythonScripts", "UE_Import_Pickaxe.py").Replace("\\", "/");
        internal static async Task LaunchUnreal(string unrealDataInJsonString, string ueProjectPath, string ueExecutablePath, string cosmeticType, 
        string rawCosmeticUePath)
        {
            if (Directory.Exists(rawCosmeticUePath)) Directory.Delete(rawCosmeticUePath, true);

            string tempJsonPath = Path.Combine(Path.GetTempPath(), "ue_import_data.json");
            File.WriteAllText(tempJsonPath, unrealDataInJsonString, new System.Text.UTF8Encoding(false));

            string scriptPath = cosmeticType == "skin" ? SkinPythonScriptPath : EmotePythonScriptPath;
            if (cosmeticType == "pickaxe") scriptPath = PickaxePythonScriptPath;
            string arguments = $"\"{ueProjectPath}\" -run=PythonScriptCommandlet -script=\"{scriptPath}\" -NullRHI -NoWindow -Silent -stdout -FullStdOutLogOutput -unattended";

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = ueExecutablePath,
                Arguments = arguments,
                UseShellExecute = false, //This must be false for EnvironmentVariables to work
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            startInfo.EnvironmentVariables["UFMT_JSON_PATH"] = tempJsonPath;
            Console.WriteLine("Launching unreal engine...");
            await RunProcessAsync(startInfo, "Import");
        }
        internal static async Task CookFiles(string ueProjectPath, string ueExecutablePath)
        {
            Console.WriteLine("Cooking newly created assets...");
            string arguments = $"\"{ueProjectPath}\" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent -stdout -FullStdOutLogOutput -unattended";

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = ueExecutablePath,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            await RunProcessAsync(startInfo, "Cook");

            Console.WriteLine("Cook done!");
        }

        private const string ProgressPrefix = "[UFMT_PROGRESS]";
        private static DispatcherQueue _uiDispatcher;
        private static UnrealDebugConsole _debugConsole;
        private static bool _mainWindowClosed;

        // Call once from MainWindow, after InitializeComponent()
        internal static void InitializeDebugConsole(Window mainWindow)
        {
            _uiDispatcher = mainWindow.DispatcherQueue;

            mainWindow.Closed += (_, _) =>
            {
                _mainWindowClosed = true;
                _debugConsole?.Close();
            };
        }

        // Always create and access the WinUI window on the original UI thread
        private static Task<UnrealDebugConsole> GetDebugConsoleAsync()
        {
            var dispatcher = _uiDispatcher;
            if (dispatcher == null)
                throw new InvalidOperationException("InitializeDebugConsole must be called from MainWindow first.");

            UnrealDebugConsole OpenWindow()
            {
                if (_mainWindowClosed)
                    throw new InvalidOperationException("UFMT is closing.");

                if (_debugConsole == null)
                {
                    var window = new UnrealDebugConsole();
                    window.HostWindow.Closed += (_, _) =>
                    {
                        if (ReferenceEquals(_debugConsole, window))
                            _debugConsole = null;
                    };

                    _debugConsole = window;
                    window.HostWindow.Activate();
                }

                return _debugConsole;
            }

            if (dispatcher.HasThreadAccess)
                return Task.FromResult(OpenWindow());

            var completion = new TaskCompletionSource<UnrealDebugConsole>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            if (!dispatcher.TryEnqueue(() =>
            {
                try
                {
                    completion.TrySetResult(OpenWindow());
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            }))
            {
                completion.TrySetException(
                    new InvalidOperationException("UFMT's UI dispatcher is unavailable."));
            }

            return completion.Task;
        }

        private static async Task RunProcessAsync(ProcessStartInfo startInfo, string operation)
        {
            UnrealDebugConsole debugConsole = await GetDebugConsoleAsync();
            debugConsole.AddLine($"--- Unreal Engine: {operation} ---");
            debugConsole.AddLine($"Launching UE with args: {startInfo.Arguments}");

            using var process = new Process { StartInfo = startInfo };

            void HandleLine(string line)
            {
                if (line == null)
                    return;

                // Full stdout and stderr go to the separate debug window.
                debugConsole.AddLine(line);

                // Only tagged Python progress messages go to UFMT's main console
                int index = line.IndexOf(ProgressPrefix, StringComparison.Ordinal);

                if (index >= 0)
                {
                    string message = line.Substring(index + ProgressPrefix.Length).Trim();
                    Console.WriteLine(message);
                }
            }

            process.OutputDataReceived += (_, e) => HandleLine(e.Data);
            process.ErrorDataReceived += (_, e) => HandleLine(e.Data);

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync();

            // Ensure redirected output event delivery has completed
            process.WaitForExit();

            debugConsole.AddLine($"--- {operation} finished (exit code: {process.ExitCode}) ---");

            /*
            if (process.ExitCode != 0)
                throw new InvalidOperationException(
                    $"Unreal Engine exited with code {process.ExitCode}.");
            */
        }
    }

    internal sealed class UnrealDebugConsole
    {
        internal Window HostWindow { get; } = new Window();
        private readonly TextBox _output;
        private readonly ConcurrentQueue<string> _pendingLines = new();
        private readonly DispatcherQueueTimer _timer;
        private volatile bool _closed;

        internal UnrealDebugConsole()
        {
            HostWindow.Title = "Unreal Engine Debug Console";

            if (Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
            {
                var titleBar = HostWindow.AppWindow.TitleBar;
                titleBar.BackgroundColor = Colors.Black;
                titleBar.ForegroundColor = Colors.White;
                titleBar.InactiveBackgroundColor = Colors.Black;
                titleBar.InactiveForegroundColor = Colors.Gray;
                titleBar.ButtonBackgroundColor = Colors.Black;
                titleBar.ButtonForegroundColor = Colors.White;
                titleBar.ButtonInactiveBackgroundColor = Colors.Black;
                titleBar.ButtonInactiveForegroundColor = Colors.Gray;
                titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 45, 45, 45);
                titleBar.ButtonHoverForegroundColor = Colors.White;
                titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 65, 65, 65);
                titleBar.ButtonPressedForegroundColor = Colors.White;
            }

            _output = new TextBox
            {
                RequestedTheme = ElementTheme.Dark,
                Background = new SolidColorBrush(Colors.Black),
                Foreground = new SolidColorBrush(Colors.White),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Padding = new Thickness(8),
                BorderThickness = new Thickness(0),
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            ScrollViewer.SetHorizontalScrollBarVisibility(_output, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollMode(_output, ScrollMode.Enabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_output, ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollMode(_output, ScrollMode.Enabled);

            HostWindow.Content = _output;
            HostWindow.AppWindow.Resize(new Windows.Graphics.SizeInt32(1000, 600));

            // Process output events run on worker threads. Batch updates on the UI thread.
            _timer = HostWindow.DispatcherQueue.CreateTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(50);
            _timer.IsRepeating = true;
            _timer.Tick += (_, _) => FlushLines();

            HostWindow.Closed += (_, _) =>
            {
                _closed = true;
                _timer.Stop();
                while (_pendingLines.TryDequeue(out _)) { }
            };

            _timer.Start();
        }

        internal void Close() => HostWindow.Close();

        internal void AddLine(string line)
        {
            if (!_closed)
                _pendingLines.Enqueue(line);
        }

        private void FlushLines()
        {
            if (_closed)
                return;

            var batch = new StringBuilder();
            for (int i = 0; i < 500 && _pendingLines.TryDequeue(out string line); i++)
                batch.AppendLine(line);

            if (batch.Length == 0)
                return;

            // Append once per batch, then scroll after layout
            _output.Text += batch.ToString();
            _output.Select(_output.Text.Length, 0);
            _output.UpdateLayout();

            var scrollViewer = FindScrollViewer(_output);
            if (scrollViewer != null)
                scrollViewer.ChangeView(null, scrollViewer.ScrollableHeight, null, true);
        }

        private static ScrollViewer FindScrollViewer(DependencyObject element)
        {
            if (element is ScrollViewer scrollViewer)
                return scrollViewer;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                var result = FindScrollViewer(VisualTreeHelper.GetChild(element, i));
                if (result != null)
                    return result;
            }

            return null;
        }
    }
}
