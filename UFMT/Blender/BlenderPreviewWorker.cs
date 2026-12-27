using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UFMT.Core;
using UFMT.FnAssetsLogic;
using UFMT.UI;

namespace UFMT.Blender
{
    internal static class BlenderPreviewWorker
    {
        private static readonly SemaphoreSlim RenderLock = new(1, 1);
        private static readonly object ProcessLock = new();
        private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan AcceptTimeout = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan RenderTimeout = TimeSpan.FromMinutes(10);
        private static Worker _worker;
        private static bool _shuttingDown;

        static BlenderPreviewWorker()
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Stop();
        }

        internal static async Task<bool> StartAsync(string blenderPath)
        {
            if (string.IsNullOrWhiteSpace(blenderPath))
            {
                Console.WriteLine("[Blender] Background worker not started: Blender path is not configured.");
                return false;
            }

            await RenderLock.WaitAsync();
            try
            {
                await EnsureStartedAsync(blenderPath);
                return true;
            }
            catch (Exception ex)
            {
                LogWorkerFailure("Failed to start Blender preview worker", ex);
                ResetWorker();
                return false;
            }
            finally
            {
                RenderLock.Release();
            }
        }

        internal static async Task<bool> RenderAsync(
            string blenderPath, string chapter, string base64Json, string renderPath)
        {
            var queueWatch = Stopwatch.StartNew();
            if (!await RenderLock.WaitAsync(0))
            {
                Console.WriteLine("[Blender] Waiting for the background worker...");
                await RenderLock.WaitAsync();
            }

            queueWatch.Stop();
            string requestId = Guid.NewGuid().ToString("N");
            Worker worker = null;
            try
            {
                var startupWatch = Stopwatch.StartNew();
                worker = await EnsureStartedAsync(blenderPath);
                startupWatch.Stop();

                string requestPath = Path.Combine(worker.DirectoryPath, "request.txt");
                string tempPath = requestPath + ".tmp";
                string acceptedPath = Path.Combine(worker.DirectoryPath, $"accepted-{requestId}.txt");
                string resultPath = Path.Combine(worker.DirectoryPath, $"result-{requestId}.txt");

                Console.WriteLine($"[Blender] Sending {chapter} preview request to PID {worker.Process.Id}...");
                var requestWatch = Stopwatch.StartNew();
                await File.WriteAllTextAsync(tempPath,
                    $"{requestId} {chapter} {base64Json}", new UTF8Encoding(false));
                File.Move(tempPath, requestPath);

                await WaitForFileAsync(worker, acceptedPath, AcceptTimeout, "accept render request");
                Console.WriteLine("[Blender] Importing assets and rendering...");

                string result = await WaitForFileAsync(worker, resultPath, RenderTimeout,
                    "finish rendering", reportProgress: true);
                result = result.Replace("\r\n", "\n");
                requestWatch.Stop();
                File.Delete(acceptedPath);
                File.Delete(resultPath);

                if ((result == "OK" || result.StartsWith("OK\n", StringComparison.Ordinal)) &&
                    File.Exists(renderPath))
                {
                    return true;
                }

                Log.Error(result.StartsWith("ERROR", StringComparison.Ordinal)
                    ? $"Blender preview failed:\n{result}"
                    : "Blender finished but did not produce the preview file.");
                return false;
            }
            catch (Exception ex)
            {
                LogWorkerFailure("Blender preview worker failed", ex);
                ResetWorker();
                return false;
            }
            finally
            {
                try
                {
                    string stagingPath = Path.Combine(
                        Path.GetDirectoryName(Path.GetFullPath(renderPath)),
                        $".{Path.GetFileNameWithoutExtension(renderPath)}.ufmt-{requestId}.png");
                    File.Delete(stagingPath);
                }
                catch { }

                RenderLock.Release();
            }
        }

        private static async Task<Worker> EnsureStartedAsync(string blenderPath)
        {
            if (!File.Exists(blenderPath))
                throw new FileNotFoundException("Invalid Blender executable path.", blenderPath);

            blenderPath = Path.GetFullPath(blenderPath);
            if (string.Equals(Path.GetFileName(blenderPath), "blender-launcher.exe",
                StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Select blender.exe in UFMT settings, not blender-launcher.exe.");

            Worker worker;
            lock (ProcessLock)
            {
                if (_shuttingDown)
                    throw new InvalidOperationException("UFMT is closing.");

                if (_worker != null && !_worker.Process.HasExited &&
                    string.Equals(_worker.BlenderPath, blenderPath, StringComparison.OrdinalIgnoreCase))
                    return _worker;

                Console.WriteLine("[Blender] Starting background preview worker...");
                _worker?.Dispose();
                _worker = null;
                _worker = worker = new Worker(blenderPath);
            }

            Console.WriteLine($"[Blender] Process started (PID {worker.Process.Id}). Waiting for initialization...");
            string ready = await WaitForFileAsync(worker,
                Path.Combine(worker.DirectoryPath, "ready.txt"), StartupTimeout, "initialize");
            if (ready != worker.Process.Id.ToString())
                throw new InvalidOperationException("Unexpected Blender worker PID.");

            Log.Success($"Blender background worker ready (PID {worker.Process.Id})!");
            return worker;
        }

        private static async Task<string> WaitForFileAsync(Worker worker, string file,
            TimeSpan timeout, string stage, bool reportProgress = false)
        {
            var elapsed = Stopwatch.StartNew();
            double nextProgress = 10;
            string startupError = Path.Combine(worker.DirectoryPath, "startup-error.txt");

            while (true)
            {
                if (File.Exists(startupError))
                    throw new InvalidOperationException(await File.ReadAllTextAsync(startupError));

                if (File.Exists(file))
                    return await File.ReadAllTextAsync(file);

                if (worker.Process.HasExited)
                    throw new InvalidOperationException(
                        $"Blender exited with code {worker.Process.ExitCode} while waiting to {stage}.");

                if (elapsed.Elapsed >= timeout)
                    throw new TimeoutException(
                        $"Blender did not {stage} within {timeout.TotalSeconds:0} seconds.");

                if (reportProgress && elapsed.Elapsed.TotalSeconds >= nextProgress)
                {
                    Console.WriteLine($"[Blender] Still rendering ({elapsed.Elapsed.TotalSeconds:0}s)...");
                    nextProgress += 10;
                }

                await Task.Delay(50);
            }
        }

        private static void LogWorkerFailure(string message, Exception ex)
        {
            Log.Error($"{message}: {ex.Message}");
            Worker worker;
            lock (ProcessLock) worker = _worker;

            if (worker == null) return;
            foreach (string line in worker.OutputTail.ToArray())
                Console.WriteLine($"[Blender output] {line}");
        }

        private static void ResetWorker()
        {
            lock (ProcessLock)
            {
                _worker?.Dispose();
                _worker = null;
            }
        }

        internal static void Stop()
        {
            lock (ProcessLock)
            {
                _shuttingDown = true;
                _worker?.Dispose();
                _worker = null;
            }
        }

        private sealed class Worker : IDisposable
        {
            internal string BlenderPath { get; }
            internal string DirectoryPath { get; }
            internal Process Process { get; }
            internal ConcurrentQueue<string> OutputTail { get; } = new();

            internal Worker(string blenderPath)
            {
                BlenderPath = blenderPath;
                string workerScript = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                    "Assets", "PythonScripts", "Blender_PreviewWorker.py");

                if (!File.Exists(workerScript))
                    throw new FileNotFoundException("Blender preview worker script is missing.", workerScript);

                DirectoryPath = Path.Combine(Path.GetTempPath(), $"UFMT-Blender-{Guid.NewGuid():N}");

                var startInfo = new ProcessStartInfo
                {
                    FileName = blenderPath,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                startInfo.ArgumentList.Add("-b");
                startInfo.ArgumentList.Add("--python-exit-code");
                startInfo.ArgumentList.Add("1");
                startInfo.ArgumentList.Add("--python");
                startInfo.ArgumentList.Add(workerScript);
                startInfo.ArgumentList.Add("--");
                startInfo.ArgumentList.Add(DirectoryPath);
                startInfo.ArgumentList.Add(Environment.ProcessId.ToString());
                startInfo.Environment["PYTHONIOENCODING"] = "utf-8";

                Process = new Process { StartInfo = startInfo };
                Process.OutputDataReceived += (_, e) => StoreOutput(e.Data);
                Process.ErrorDataReceived += (_, e) => StoreOutput(e.Data);

                try
                {
                    Directory.CreateDirectory(DirectoryPath);
                    Process.Start();
                    Process.BeginOutputReadLine();
                    Process.BeginErrorReadLine();
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            private void StoreOutput(string line)
            {
                if (string.IsNullOrWhiteSpace(line)) return;
                OutputTail.Enqueue(line);
                while (OutputTail.Count > 40) OutputTail.TryDequeue(out _);
            }

            public void Dispose()
            {
                try
                {
                    if (!Process.HasExited)
                    {
                        Process.Kill(entireProcessTree: true);
                        Process.WaitForExit(1000);
                    }
                }
                catch { }

                Process.Dispose();

                try { Directory.Delete(DirectoryPath, recursive: true); }
                catch { }
            }
        }
    }
}
