using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UFMT.Core;

namespace UFMT.UI
{
    public sealed class BundlerPakItem
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public string SizeText { get; set; }
    }

    public sealed partial class BundlerPage : Page
    {
        private readonly ObservableCollection<BundlerPakItem> _paks = new();
        private bool _isBundling;
        private string _lastOutputPath;

        public BundlerPage()
        {
            this.InitializeComponent();
            PaksList.ItemsSource = _paks;
            BundleNameTextBox.Text = AppSettings.GetValue("BundlerName", "BundledCosmetics");
            PaksPathTextBox.Text = AppSettings.GetValue("BundlerPaksPath", "");
            RefreshPaks();
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024L) return $"{bytes / (1024.0 * 1024.0):0.##} MB";
            if (bytes >= 1024L) return $"{bytes / 1024.0:0.##} KB";
            return $"{bytes} B";
        }

        private static string SanitizeName(string name)
        {
            string value = (name ?? string.Empty).Trim();
            if (value.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)) value = value.Substring(0, value.Length - 4);
            if (value.StartsWith("z_", StringComparison.OrdinalIgnoreCase)) value = value.Substring(2);
            return Regex.Replace(value, "[^A-Za-z0-9_-]", "");
        }

        private void RefreshPaks()
        {
            _paks.Clear();
            string folder = PaksPathTextBox.Text;
            bool folderExists = !string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder);

            if (folderExists)
            {
                try
                {
                    foreach (string file in Directory.GetFiles(folder, "*.pak").OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
                    {
                        _paks.Add(new BundlerPakItem
                        {
                            Name = Path.GetFileName(file),
                            FullPath = file,
                            SizeText = FormatSize(new FileInfo(file).Length)
                        });
                    }
                }
                catch (Exception ex)
                {
                    Log.Error($"Could not read the paks folder: {ex.Message}");
                }
            }

            EmptyListText.Visibility = folderExists && _paks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_paks.Count > 0) PaksList.SelectAll();
            UpdateSelectionState();
        }

        private void UpdateSelectionState()
        {
            int selected = PaksList.SelectedItems.Count;
            SelectionInfoText.Text = $"{selected} of {_paks.Count} selected";
            BundleButton.IsEnabled = !_isBundling && selected >= 2 && SanitizeName(BundleNameTextBox.Text).Length > 0;
        }

        private void SetBusy(bool busy)
        {
            _isBundling = busy;
            BundleProgressRing.IsActive = busy;
            PaksList.IsEnabled = !busy;
            PaksPathTextBox.IsEnabled = !busy;
            BundleNameTextBox.IsEnabled = !busy;
            UpdateSelectionState();
        }

        private void PaksPathTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            AppSettings.SetValue("BundlerPaksPath", PaksPathTextBox.Text);
            RefreshPaks();
        }

        private void BundleNameTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            AppSettings.SetValue("BundlerName", BundleNameTextBox.Text);
            UpdateSelectionState();
        }

        private void PaksList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateSelectionState();
        }

        private void SelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            PaksList.SelectAll();
        }

        private void SelectNoneButton_Click(object sender, RoutedEventArgs e)
        {
            PaksList.SelectedItems.Clear();
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshPaks();
        }

        private async void BrowseButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var picker = new Windows.Storage.Pickers.FolderPicker();
                IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.m_window);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                picker.FileTypeFilter.Add("*");
                var folder = await picker.PickSingleFolderAsync();
                if (folder != null) PaksPathTextBox.Text = folder.Path;
            }
            catch (Exception ex)
            {
                Log.Error(ex.Message);
            }
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrEmpty(_lastOutputPath) || !File.Exists(_lastOutputPath)) return;
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_lastOutputPath}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error(ex.Message);
            }
        }

        private async Task ShowMessageAsync(string title, string message)
        {
            var dialog = new ContentDialog
            {
                Title = title,
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                CloseButtonText = "OK",
                XamlRoot = this.Content.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private async void BundleButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isBundling) return;

            var selected = PaksList.SelectedItems.Cast<BundlerPakItem>().ToList();
            if (selected.Count < 2)
            {
                await ShowMessageAsync("Bundler", "Select at least two paks to bundle.");
                return;
            }

            string name = SanitizeName(BundleNameTextBox.Text);
            if (name.Length == 0)
            {
                await ShowMessageAsync("Bundler", "Enter a name for the bundled pak. Only letters, numbers, - and _ are allowed.");
                return;
            }

            string outputPath = Path.Combine(PaksPathTextBox.Text, "Bundled", $"z_{name}.pak");

            if (File.Exists(outputPath))
            {
                var confirm = new ContentDialog
                {
                    Title = "Replace existing pak?",
                    Content = new TextBlock { Text = $"z_{name}.pak already exists in the Bundled folder. Do you want to replace it?", TextWrapping = TextWrapping.Wrap },
                    PrimaryButtonText = "Replace",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.Content.XamlRoot
                };
                if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
            }

            var pakPaths = selected.Select(p => p.FullPath).ToList();
            OpenFolderButton.Visibility = Visibility.Collapsed;
            StatusText.Text = "Starting...";
            SetBusy(true);

            try
            {
                BundleResult result = await Task.Run(() => PakBundler.Bundle(pakPaths, outputPath, message =>
                {
                    Console.WriteLine(message);
                    DispatcherQueue.TryEnqueue(() => StatusText.Text = message);
                }));

                _lastOutputPath = result.OutputPath;
                OpenFolderButton.Visibility = Visibility.Visible;
                string summary = $"Bundled {result.PakCount} paks ({result.FileCount} files, {result.RegistryAssetsMerged} registry entries merged) into z_{name}.pak.";
                StatusText.Text = summary;
                Log.Success($"Your bundled pak is ready! {result.OutputPath}");
                foreach (string warning in result.Warnings) Log.Warning(warning);

                string dialogText = summary;
                if (result.Warnings.Count > 0) dialogText += "\n\n" + string.Join("\n", result.Warnings.Take(8));
                if (result.Warnings.Count > 8) dialogText += $"\n(+{result.Warnings.Count - 8} more, see the console)";
                await ShowMessageAsync("Bundle complete", dialogText);
            }
            catch (Exception ex)
            {
                Log.Error($"Bundling failed: {ex.Message}");
                StatusText.Text = $"Bundling failed: {ex.Message}";
                await ShowMessageAsync("Bundling failed", ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }
    }
}
