using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UFMT.Core;
using UFMT.UI;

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
            string arguments = $"\"{ueProjectPath}\" -run=PythonScriptCommandlet -script=\"{scriptPath}\" -NullRHI -NoWindow -Silent";

            Console.WriteLine($"Launching UE with args: {arguments}");

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = ueExecutablePath,
                Arguments = arguments,
                UseShellExecute = false, //This must be false for EnvironmentVariables to work
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = false
            };

            startInfo.EnvironmentVariables["UFMT_JSON_PATH"] = tempJsonPath;
            Console.WriteLine("Launching unreal engine...");
            using (Process process = new Process { StartInfo = startInfo })
            {
                process.Start();
                Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
                Task<string> stderrTask = process.StandardError.ReadToEndAsync();
                await Task.WhenAll(stdoutTask, stderrTask);
                await process.WaitForExitAsync();
                Console.WriteLine(stdoutTask.Result);
            }
        }
        internal static async Task CookFiles(string ueProjectPath, string ueExecutablePath)
        {
            Console.WriteLine("Cooking newly created assets...");
            string arguments = $"\"{ueProjectPath}\" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent";

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = ueExecutablePath,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = false
            };

            using (Process process = new Process { StartInfo = startInfo })
            {
                process.Start();
                Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
                Task<string> stderrTask = process.StandardError.ReadToEndAsync();
                await Task.WhenAll(stdoutTask, stderrTask);
                await process.WaitForExitAsync();
                Console.WriteLine(stdoutTask.Result);
            }
            Console.WriteLine("Cook done!");
        }
    }
}
