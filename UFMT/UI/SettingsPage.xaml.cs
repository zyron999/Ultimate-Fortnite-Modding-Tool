#pragma warning disable
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.InteropServices.WindowsRuntime;
using UAssetAPI.UnrealTypes;
using UFMT.Core;
using Windows.Foundation;
using Windows.Foundation.Collections;
using WinRT.UFMTGenericHelpers;

namespace UFMT;
public sealed partial class SettingsPage : Page
{
    public SettingsData Settings => App.Settings;
    public SettingsPage()
    {
        InitializeComponent();
    }
    private void Remove_Quotes(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box && box.Text.Contains("\""))
        {
            box.Text = box.Text.Replace("\"", "");
        }
    }

    private void ConvertToUePackagePath(object sender, RoutedEventArgs e)
    {
        string path;
        if (sender is not TextBox) return;
        path = (sender as TextBox).Text.ToString();

        if (path.Contains("\"")) path = path.Replace("\"", "");
        if (path.Contains("\\")) path = path.Replace("\\", "/");
        if (!path.StartsWith("/Game") && path.ToLower().StartsWith("/game")) path = $"/Game{path.Substring(5, path.Length - 5)}"; // Capitalize /Game if it's not already
        if (!path.ToLower().StartsWith("/game/") && path.ToLower() != "/game") path = $"/Game/{path}";
        
        List<int> removeIndexes = new();
        for (int i = path.Length-1; i >= 0; i--)
        {
            if (i != 0 && path[i] == '/' && path[i - 1] == '/') 
            {
                removeIndexes.Add(i);
            }
            else if (!char.IsAsciiLetterOrDigit(path[i]) && path[i] != '/')
            {
                removeIndexes.Add(i);
            }
        }
        removeIndexes.ForEach(index => path = path.Remove(index, 1));
        if (path.EndsWith("/")) path = path.Substring(0, path.Length - 1);

        (sender as TextBox).Text = path;
    }
}

public class SettingsData : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public SettingsData()
    {
        _ueVersion = AppSettings.GetValue("UeVersion", "UE_4.22");
        if (!UeFnVersions.Keys.Contains(_ueVersion)) UeVersion = "UE_4.22";
        AvailableFnVersions = UeFnVersions.GetValueOrDefault(UeVersion);
        _blenderPath = AppSettings.GetValue($"BlenderPath", "");
        _fnVersion = AppSettings.GetValue($"{UeVersion}_FnVersion", AvailableFnVersions[0]);
        if (!AvailableFnVersions.Contains(_fnVersion)) FnVersion = AvailableFnVersions[0];
        _ueExecutablePath = AppSettings.GetValue($"{UeVersion}_ExecutablePath", "");
        _ueProjectPath = AppSettings.GetValue($"{UeVersion}_ProjectPath", "");
        _ueSkinsPackagePath = AppSettings.GetValue($"UeSkinsPackagePath", "/Game/CustomSkins");
        _ueEmotesPackagePath = AppSettings.GetValue($"UeEmotesPackagePath", "/Game/CustomEmotes");
        _uePickaxesPackagePath = AppSettings.GetValue($"UePickaxesPackagePath", "/Game/CustomPickaxes");
        _snowEnabled = bool.TryParse(AppSettings.GetValue<object>("SnowEnabled", true)?.ToString(), out bool snow) ? snow : true;
        _automaticPreviewRendering = bool.TryParse(AppSettings.GetValue<object>("AutomaticPreviewRendering", true)?.ToString(), out bool auto) ? auto : true;
    }

    private Dictionary<string, string[]> UeFnVersions = new()
    {
        {"UE_4.22", new string[] {"8.51"} },       
        {"UE_4.25", new string[] {"14.30", "13.40"} },
        {"UE_4.26", new string[] {"14.30", "13.40" } },
        {"UE_4.26_FnGameProj14.30", new string[] {"14.30", "13.40" } },
        {"UE_4.23_FnGameProj8.51", new string[] {"8.51"} },
		{"UE_4.23_FnGameProj9.10", new string[] {"9.10"} },
        {"UE_4.23_FnGameProj9.41", new string[] {"9.41"} },
        {"UE_4.25_FnGameProj12.41", new string[] {"12.41"} },
    };
    private string _ueVersion;
    public string UeVersion
    {
        get => _ueVersion;
        set
        {
            if (_ueVersion != value)
            {
                _ueVersion = value;
                AvailableFnVersions = UeFnVersions.GetValueOrDefault(value);
                OnPropertyChanged(nameof(AvailableFnVersions));

                _fnVersion = AppSettings.GetValue($"{value}_FnVersion", UeFnVersions.GetValueOrDefault(value)[0]);
                if (!AvailableFnVersions.Contains(_fnVersion)) FnVersion = AvailableFnVersions[0];
                AppSettings.SetValue($"{value}_FnVersion", _fnVersion);
                _ueExecutablePath = AppSettings.GetValue($"{value}_ExecutablePath", "");
                _ueProjectPath = AppSettings.GetValue($"{value}_ProjectPath", "");

                AppSettings.SetValue("UeVersion", value);

                OnPropertyChanged();
                OnPropertyChanged(nameof(FnVersion));
                OnPropertyChanged(nameof(UeExecutablePath));
                OnPropertyChanged(nameof(UeProjectPath));
            }
        }
    }

    public string[] AvailableFnVersions { get; set; }

    private string _fnVersion;
    public string FnVersion
    {
        get => _fnVersion;
        set
        {
            if (!string.IsNullOrEmpty(value) && _fnVersion != value)
            {
                _fnVersion = value;
                AppSettings.SetValue($"{UeVersion}_FnVersion", value);
                OnPropertyChanged();
            }
        }
    }
    private string _blenderPath;
    public string BlenderPath
    {
        get => _blenderPath;
        set
        {
            if (_blenderPath != value)
            {
                _blenderPath = value;
                AppSettings.SetValue("BlenderPath", value);
                OnPropertyChanged();
            }
        }
    }

    private string _ueExecutablePath;
    public string UeExecutablePath
    {
        get => _ueExecutablePath;
        set
        {
            if (_ueExecutablePath != value)
            {
                _ueExecutablePath = value;
                AppSettings.SetValue($"{UeVersion}_ExecutablePath", value);
                OnPropertyChanged();
            }
        }
    }
    private string _ueProjectPath;
    public string UeProjectPath
    {
        get => _ueProjectPath;
        set
        {
            if (_ueProjectPath != value)
            {
                _ueProjectPath = value;
                AppSettings.SetValue($"{UeVersion}_ProjectPath", value);
                OnPropertyChanged();
            }
        }
    }

    private string _ueSkinsPackagePath;
    public string UeSkinsPackagePath
    {
        get => _ueSkinsPackagePath;
        set
        {
            if (_ueSkinsPackagePath != value)
            {
                _ueSkinsPackagePath = value;
                AppSettings.SetValue($"UeSkinsPackagePath", value);
                OnPropertyChanged();
            }
        }
    }

    private string _ueEmotesPackagePath;
    public string UeEmotesPackagePath
    {
        get => _ueEmotesPackagePath;
        set
        {
            if (_ueEmotesPackagePath != value)
            {
                _ueEmotesPackagePath = value;
                AppSettings.SetValue($"UeEmotesPackagePath", value);
                OnPropertyChanged();
            }
        }
    }

    private string _uePickaxesPackagePath;
    public string UePickaxesPackagePath
    {
        get => _uePickaxesPackagePath;
        set
        {
            if (_uePickaxesPackagePath != value)
            {
                _uePickaxesPackagePath = value;
                AppSettings.SetValue($"UePickaxesPackagePath", value);
                OnPropertyChanged();
            }
        }
    }

    private bool _snowEnabled;
    public bool SnowEnabled
    {
        get => _snowEnabled;
        set
        {
            if (_snowEnabled != value)
            {
                _snowEnabled = value;
                AppSettings.SetValue("SnowEnabled", value);
                OnPropertyChanged();
                SnowChanged?.Invoke(value);
            }
        }
    }
    public static event Action<bool> SnowChanged;

    private bool _automaticPreviewRendering;
    public bool AutomaticPreviewRendering
    {
        get => _automaticPreviewRendering;
        set
        {
            if (_automaticPreviewRendering != value)
            {
                _automaticPreviewRendering = value;
                AppSettings.SetValue($"AutomaticPreviewRendering", value);
                OnPropertyChanged();
            }
        }
    }
}
