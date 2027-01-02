using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WinScrub.Gui.Services;
using WinScrub.Gui.ViewModels;

namespace WinScrub.Gui.Pages;

/// <summary>
/// Settings page: general, logging, log viewer, updates, history retention, custom
/// folders and telemetry, plus save/reset.
/// </summary>
public partial class SettingsPage : UserControl
{
    private readonly GuiAppServices services;
    private readonly SettingsViewModel viewModel;
    private bool suppressSelectionEvents;
    private string[] languageCodes = Array.Empty<string>();
    private string[] themeCodes = Array.Empty<string>();
    private string[] modeCodes = Array.Empty<string>();
    private string[] logLevelCodes = Array.Empty<string>();

    public SettingsPage(GuiAppServices services)
    {
        InitializeComponent();
        this.services = services;
        viewModel = new SettingsViewModel(services);
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        LoadFromViewModel();
        ApplyTexts();
    }

    /// <summary>
    /// Re-applies localized captions after a language change.
    /// </summary>
    public void RefreshTexts()
    {
        ApplyTexts();
    }

    private void LoadFromViewModel()
    {
        suppressSelectionEvents = true;
        try
        {
            languageCodes = new[] { "system", "en-US", "zh-CN", "zh-TW", "ja", "ko", "de", "fr", "es", "ru", "it", "pt-BR" };
            var languageItems = new List<string>();
            foreach (var code in languageCodes)
            {
                languageItems.Add(LocalizationManager.DisplayName(code));
            }

            LanguageBox.ItemsSource = languageItems;
            SelectByIndex(LanguageBox, Array.IndexOf(languageCodes, viewModel.Language));

            themeCodes = new[] { "system", "light", "dark" };
            var themeItems = new List<string>();
            foreach (var code in themeCodes)
            {
                themeItems.Add(UiStringsBridge.Get("Settings.Theme." + char.ToUpperInvariant(code[0]) + code.Substring(1)));
            }

            ThemeBox.ItemsSource = themeItems;
            SelectByIndex(ThemeBox, Array.IndexOf(themeCodes, viewModel.Theme.ToLowerInvariant()));

            modeCodes = new[] { "standard", "oneClick" };
            ModeBox.ItemsSource = new[]
            {
                UiStringsBridge.Get("Settings.Mode.Standard"),
                UiStringsBridge.Get("Settings.Mode.OneClick"),
            };
            SelectByIndex(ModeBox, Array.FindIndex(modeCodes, m => string.Equals(m, viewModel.CleaningMode, StringComparison.OrdinalIgnoreCase)));

            logLevelCodes = new[] { "error", "warning", "info", "debug" };
            LogLevelBox.ItemsSource = new[]
            {
                UiStringsBridge.Get("Settings.LogLevel.Error"),
                UiStringsBridge.Get("Settings.LogLevel.Warning"),
                UiStringsBridge.Get("Settings.LogLevel.Info"),
                UiStringsBridge.Get("Settings.LogLevel.Debug"),
            };
            SelectByIndex(LogLevelBox, Array.IndexOf(logLevelCodes, viewModel.LogLevel));

            LogLevelFilterBox.ItemsSource = new[]
            {
                UiStringsBridge.Get("Settings.LogViewer.LevelAll"),
                UiStringsBridge.Get("Settings.LogLevel.Error"),
                UiStringsBridge.Get("Settings.LogLevel.Warning"),
                UiStringsBridge.Get("Settings.LogLevel.Info"),
                UiStringsBridge.Get("Settings.LogLevel.Debug"),
            };
            LogLevelFilterBox.SelectedIndex = 0;

            LogDirectoryBox.Text = viewModel.LogDirectory;
            UpdateCheckBox.IsChecked = viewModel.UpdateCheckEnabled;
            UpdateFrequencyBox.Text = viewModel.UpdateCheckFrequencyHours;
            RetentionBox.Text = viewModel.HistoryRetentionText;
            TelemetryCheckBox.IsChecked = services.Settings.TelemetryEnabled;
            FoldersList.ItemsSource = viewModel.CustomFolders;
            viewModel.RefreshLog();
            LogTextBox.Text = viewModel.LogText;
            LogFilePathText.Text = viewModel.LogFilePathText;
        }
        finally
        {
            suppressSelectionEvents = false;
        }
    }

    private static void SelectByIndex(ComboBox box, int index)
    {
        if (index >= 0)
        {
            box.SelectedIndex = index;
        }
        else
        {
            box.SelectedIndex = 0;
        }
    }

    private void ApplyTexts()
    {
        PageTitleText.Text = UiStringsBridge.Get("Settings.Title");
        SubtitleText.Text = UiStringsBridge.Get("Settings.Subtitle");
        GeneralHeader.Text = UiStringsBridge.Get("Settings.Section.General");
        LanguageLabel.Text = UiStringsBridge.Get("Settings.Language");
        ThemeLabel.Text = UiStringsBridge.Get("Settings.Theme");
        ModeLabel.Text = UiStringsBridge.Get("Settings.DefaultMode");
        LoggingHeader.Text = UiStringsBridge.Get("Settings.Section.Logging");
        LogLevelLabel.Text = UiStringsBridge.Get("Settings.LogLevel");
        LogDirectoryLabel.Text = UiStringsBridge.Get("Settings.LogDirectory");
        LogPickButton.Content = UiStringsBridge.Get("Settings.Browse");
        LogsHeader.Text = UiStringsBridge.Get("Settings.Section.Logs");
        LogRefreshButton.Content = UiStringsBridge.Get("Settings.LogViewer.Refresh");
        LogOpenFolderButton.Content = UiStringsBridge.Get("Settings.LogViewer.OpenFolder");
        UpdatesHeader.Text = UiStringsBridge.Get("Settings.Section.Updates");
        UpdateCheckBox.Content = UiStringsBridge.Get("Settings.UpdateCheckEnabled");
        UpdateFrequencyLabel.Text = UiStringsBridge.Get("Settings.UpdateCheckFrequency");
        HistoryHeader.Text = UiStringsBridge.Get("Settings.Section.History");
        RetentionLabel.Text = UiStringsBridge.Get("Settings.HistoryRetention");
        FoldersHeader.Text = UiStringsBridge.Get("Settings.Section.Folders");
        FoldersDescription.Text = UiStringsBridge.Get("Settings.CustomFoldersHint");
        FolderPickButton.Content = UiStringsBridge.Get("Settings.Browse");
        TelemetryHeader.Text = UiStringsBridge.Get("Settings.Section.Telemetry");
        TelemetryCheckBox.Content = UiStringsBridge.Get("Settings.TelemetryEnabled");
        SaveButton.Content = UiStringsBridge.Get("Settings.Save");
        ResetButton.Content = UiStringsBridge.Get("Settings.Reset");
        RestartText.Text = UiStringsBridge.Get("Settings.RestartNeeded");
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (suppressSelectionEvents)
        {
            return;
        }

        if (!ReferenceEquals(sender, LogLevelFilterBox))
        {
            PushEdits();
        }
        else
        {
            viewModel.LogLevelFilter = LogLevelFilterBox.SelectedIndex switch
            {
                1 => "error",
                2 => "warning",
                3 => "info",
                4 => "debug",
                _ => "",
            };
            viewModel.RefreshLog();
            LogTextBox.Text = viewModel.LogText;
        }
    }

    private void PushEdits()
    {
        if (LanguageBox.SelectedIndex >= 0 && LanguageBox.SelectedIndex < languageCodes.Length)
        {
            viewModel.Language = languageCodes[LanguageBox.SelectedIndex];
        }

        if (ThemeBox.SelectedIndex >= 0 && ThemeBox.SelectedIndex < themeCodes.Length)
        {
            viewModel.Theme = themeCodes[ThemeBox.SelectedIndex];
        }

        if (ModeBox.SelectedIndex >= 0 && ModeBox.SelectedIndex < modeCodes.Length)
        {
            viewModel.CleaningMode = modeCodes[ModeBox.SelectedIndex];
        }

        if (LogLevelBox.SelectedIndex >= 0 && LogLevelBox.SelectedIndex < logLevelCodes.Length)
        {
            viewModel.LogLevel = logLevelCodes[LogLevelBox.SelectedIndex];
        }

        viewModel.LogDirectory = LogDirectoryBox.Text;
        viewModel.UpdateCheckEnabled = UpdateCheckBox.IsChecked == true;
        viewModel.UpdateCheckFrequencyHours = UpdateFrequencyBox.Text;
        viewModel.HistoryRetentionText = RetentionBox.Text;
        if (TelemetryCheckBox.IsChecked is bool telemetry)
        {
            services.Settings.TelemetryEnabled = telemetry;
        }
    }

    private void OnPickLogDirectory(object sender, RoutedEventArgs e)
    {
        var path = PickFolder();
        if (!string.IsNullOrEmpty(path))
        {
            LogDirectoryBox.Text = path;
            PushEdits();
        }
    }

    private void OnRefreshLog(object sender, RoutedEventArgs e)
    {
        PushEdits();
        viewModel.RefreshLog();
        LogTextBox.Text = viewModel.LogText;
        LogFilePathText.Text = viewModel.LogFilePathText;
    }

    private void OnOpenLogFolder(object sender, RoutedEventArgs e)
    {
        viewModel.OpenLogFolder();
    }

    private void OnPickFolder(object sender, RoutedEventArgs e)
    {
        var path = PickFolder();
        if (!string.IsNullOrEmpty(path))
        {
            viewModel.AddFolder(path!);
            FoldersList.ItemsSource = viewModel.CustomFolders;
            NewFolderBox.Text = viewModel.NewFolderPath;
        }
    }

    /// <summary>
    /// Folder picker that works on both target frameworks: WPF's OpenFolderDialog on
    /// .NET 10, the WinForms FolderBrowserDialog on .NET Framework.
    /// </summary>
    private string? PickFolder()
    {
#if NET48
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = UiStringsBridge.Get("Settings.FolderPickerTitle"),
            ShowNewFolderButton = false,
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            return dialog.SelectedPath;
        }

        return null;
#else
        var dialog = new OpenFolderDialog
        {
            Title = UiStringsBridge.Get("Settings.FolderPickerTitle"),
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            return dialog.FolderName;
        }

        return null;
#endif
    }

    private void OnRemoveFolder(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is string path)
        {
            viewModel.RemoveFolder(path);
            FoldersList.ItemsSource = viewModel.CustomFolders;
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        PushEdits();
        if (viewModel.Save())
        {
            if (viewModel.RestartNeeded)
            {
                RestartText.Visibility = Visibility.Visible;
            }

            if (!string.IsNullOrEmpty(viewModel.LogDirectory))
            {
                viewModel.RefreshLog();
                LogTextBox.Text = viewModel.LogText;
                LogFilePathText.Text = viewModel.LogFilePathText;
            }
        }

        WarningsText.Text = viewModel.WarningsText;
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        var confirm = new ConfirmWindow(
            "WinScrub",
            UiStringsBridge.Get("Settings.ResetConfirmHeading"),
            UiStringsBridge.Get("Settings.ResetConfirmBody"),
            UiStringsBridge.Get("Settings.ResetConfirmTitle"))
        {
            Owner = Window.GetWindow(this),
        };
        if (confirm.ShowDialog() == true)
        {
            viewModel.ResetToDefaults();
            LoadFromViewModel();
        }
    }
}
