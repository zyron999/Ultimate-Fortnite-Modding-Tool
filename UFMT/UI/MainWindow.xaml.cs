#pragma warning disable
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using UFMT.UI;
namespace UFMT
{
    public sealed partial class MainWindow : Window
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AllocConsole();
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int nStdHandle);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();
        private const int STD_OUTPUT_HANDLE = -11;
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        const uint WM_SETICON = 0x0080;
        const int ICON_BIG = 1;
        const int ICON_SMALL = 0;
        private System.Drawing.Icon ico;
        private readonly DispatcherTimer _snowTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
        private readonly List<(Ellipse Flake, double Speed, double Drift, double Phase)> _flakes = [];
        private readonly Random _rng = new();
        private static readonly Dictionary<string, Type> PageMap = new()
        {
            ["SkinsPage"] = typeof(SkinsPage),
            ["EmotesPage"] = typeof(EmotesPage),
            ["PickaxesPage"] = typeof(PickaxesPage),
            ["BundlerPage"] = typeof(BundlerPage),
            ["SettingsPage"] = typeof(SettingsPage)
        };
        public MainWindow()
        {
            this.InitializeComponent();
            UFMT.UnrealEngine.UnrealProcessRunner.InitializeDebugConsole(this);
            IntPtr hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string iconPath = System.IO.Path.Combine(exeDir, "Assets", "UFMT_Christmas.ico");
            ico = new System.Drawing.Icon(iconPath);
            SendMessage(hWnd, WM_SETICON, (IntPtr)ICON_BIG, ico.Handle);
            SendMessage(hWnd, WM_SETICON, (IntPtr)ICON_SMALL, ico.Handle);
            SetupPackagedConsole();
            ExtendsContentIntoTitleBar = true;
            this.Title = "UFMT";
            bool snowEnabled = bool.TryParse(AppSettings.GetValue("SnowEnabled", "true"), out bool snow) ? snow : true;
            SetSnowEnabled(snowEnabled);
            SettingsData.SnowChanged += SetSnowEnabled;
        }
        private void StartSnow()
        {
            SnowCanvas.Loaded += (_, _) =>
            {
                if (_flakes.Count > 0) return;

                for (int i = 0; i < 75; i++)
                {
                    double size = _rng.Next(2, 6);
                    var flake = new Ellipse
                    {
                        Width = size,
                        Height = size,
                        Fill = new SolidColorBrush(Microsoft.UI.Colors.White),
                        Opacity = _rng.NextDouble() * 0.6 + 0.25
                    };
                    Canvas.SetLeft(flake, _rng.NextDouble() * Math.Max(SnowCanvas.ActualWidth, 800));
                    Canvas.SetTop(flake, _rng.NextDouble() * Math.Max(SnowCanvas.ActualHeight, 600));
                    SnowCanvas.Children.Add(flake);

                    _flakes.Add((
                        flake,
                        _rng.NextDouble() * 1.5 + 0.7,
                        _rng.NextDouble() * 0.8 + 0.2,
                        _rng.NextDouble() * Math.PI * 2
                    ));
                }

                _snowTimer.Tick += (_, _) =>
                {
                    double w = SnowCanvas.ActualWidth;
                    double h = SnowCanvas.ActualHeight;
                    if (w <= 0 || h <= 0) return;

                    for (int i = 0; i < _flakes.Count; i++)
                    {
                        var (flake, speed, drift, phase) = _flakes[i];
                        double x = Canvas.GetLeft(flake) + Math.Sin(phase) * drift;
                        double y = Canvas.GetTop(flake) + speed;

                        if (y > h)
                        {
                            y = -10;
                            x = _rng.NextDouble() * w;
                        }

                        Canvas.SetLeft(flake, x);
                        Canvas.SetTop(flake, y);
                        _flakes[i] = (flake, speed, drift, phase + 0.03);
                    }
                };

                _snowTimer.Start();
            };
        }

        private bool _snowInitialized;

        private void SetSnowEnabled(bool enabled)
        {
            if (enabled)
            {
                SnowCanvas.Visibility = Visibility.Visible;
                if (!_snowInitialized)
                {
                    _snowInitialized = true;
                    StartSnow();
                }
                else
                {
                    _snowTimer.Start();
                }
            }
            else
            {
                _snowTimer.Stop();
                SnowCanvas.Visibility = Visibility.Collapsed;
            }
        }
        private void SetupPackagedConsole()
        {
            try
            {
                if (AllocConsole())
                {
                    var stdOutputHandle = GetStdHandle(STD_OUTPUT_HANDLE);
                    if (stdOutputHandle != IntPtr.Zero && stdOutputHandle != new IntPtr(-1))
                    {
                        var stream = new FileStream(stdOutputHandle, FileAccess.Write);
                        var writer = new StreamWriter(stream, System.Console.OutputEncoding)
                        {
                            AutoFlush = true
                        };
                        Console.SetOut(writer);
                        Console.SetError(writer);
                    }
                    Console.Title = "UFMT Debug Console";
                    Console.WriteLine("[System] Packaged Debug Console Initialized.");
                    IntPtr consoleHwnd = GetConsoleWindow();
                    SendMessage(consoleHwnd, WM_SETICON, (IntPtr)ICON_BIG, ico.Handle);
                    SendMessage(consoleHwnd, WM_SETICON, (IntPtr)ICON_SMALL, ico.Handle);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Console Init Error: {ex.Message}");
            }
        }
        private void NavView_Loaded(object sender, RoutedEventArgs e)
        {
            string savedTag = AppSettings.GetValue("LastPage", "SkinsPage");
            if (!PageMap.TryGetValue(savedTag, out Type targetPage))
            {
                savedTag = "SkinsPage";
                targetPage = typeof(SkinsPage);
            }

            var item = NavView.MenuItems
                .OfType<NavigationViewItem>()
                .FirstOrDefault(i => i.Tag?.ToString() == savedTag);

            NavView.SelectedItem = item ?? (savedTag == "SettingsPage" ? NavView.SettingsItem : NavView.MenuItems[0]);
            ContentFrame.Navigate(targetPage);
        }
        private void NavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            var options = new FindNextElementOptions { SearchRoot = this.Content };
            FocusManager.TryMoveFocus(FocusNavigationDirection.Next, options);

            if (args.IsSettingsInvoked)
            {
                AppSettings.SetValue("LastPage", "SettingsPage");
                ContentFrame.Navigate(typeof(SettingsPage));
            }
            else if (args.InvokedItemContainer?.Tag is string tag && PageMap.TryGetValue(tag, out Type targetPage))
            {
                AppSettings.SetValue("LastPage", tag);
                ContentFrame.Navigate(targetPage);
            }
        }
    }
}