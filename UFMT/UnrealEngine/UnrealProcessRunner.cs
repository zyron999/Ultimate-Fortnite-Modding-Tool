using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Markup;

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
            string tempJsonPath = Path.Combine(Path.GetTempPath(), "ue_import_data.json");

            // File operations can take time when a cosmetic has already been exported
            await Task.Run(() =>
            {
                if (Directory.Exists(rawCosmeticUePath))
                    Directory.Delete(rawCosmeticUePath, true);

                File.WriteAllText(tempJsonPath, unrealDataInJsonString, new UTF8Encoding(false));
            });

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
                    window.Closed += (_, _) =>
                    {
                        if (ReferenceEquals(_debugConsole, window))
                            _debugConsole = null;
                    };

                    _debugConsole = window;
                    window.Activate();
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

            // Keep process startup, waiting and file logging off the UI thread
            await Task.Run(async () =>
            {
                using var logFile = new UnrealLogFile(operation);
                using var process = new Process { StartInfo = startInfo };

                void WriteDebugLine(string line)
                {
                    logFile.WriteLine(line);
                    debugConsole.AddLine(line);
                }

                WriteDebugLine($"--- Unreal Engine: {operation} ---");
                if (logFile.FilePath != null)
                {
                    debugConsole.AddLine($"Full log: {logFile.FilePath}");
                    Console.WriteLine($"Unreal Engine log: {logFile.FilePath}");
                }

                WriteDebugLine($"Launching UE with args: {startInfo.Arguments}");

                void HandleLine(string line)
                {
                    if (line == null)
                        return;

                    WriteDebugLine(line);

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

                await process.WaitForExitAsync().ConfigureAwait(false);

                WriteDebugLine($"--- {operation} finished (exit code: {process.ExitCode}) ---");
            });
        }
    }

    // Logging continues even if the debug window is closed
    internal sealed class UnrealLogFile : IDisposable
    {
        private readonly object _sync = new();
        private StreamWriter _writer;

        internal string FilePath { get; }

        internal UnrealLogFile(string operation)
        {
            try
            {
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "UFMT", "Logs", "UnrealEngine");

                Directory.CreateDirectory(directory);

                string path = Path.Combine(directory,
                    $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_{operation}_{Guid.NewGuid():N}.log");

                _writer = new StreamWriter(
                    new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read),
                    new UTF8Encoding(false), 65536);

                FilePath = path;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Console.WriteLine($"[WRN] Could not create Unreal Engine log: {ex.Message}");
            }
        }

        internal void WriteLine(string line)
        {
            lock (_sync)
            {
                if (_writer == null)
                    return;

                try
                {
                    _writer.WriteLine(line);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Console.WriteLine($"[WRN] Could not write Unreal Engine log: {ex.Message}");
                    CloseWriter();
                }
            }
        }

        private void CloseWriter()
        {
            var writer = _writer;
            _writer = null;

            try
            {
                writer?.Dispose();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Console.WriteLine($"[WRN] Could not finish Unreal Engine log: {ex.Message}");
            }
        }

        public void Dispose()
        {
            lock (_sync)
                CloseWriter();
        }
    }
}
