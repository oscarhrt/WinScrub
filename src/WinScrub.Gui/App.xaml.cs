using System;
using System.IO;
using System.Windows;
using WinScrub.Gui.Pages;
using WinScrub.Gui.Services;
using WinScrub.Gui.ViewModels;

namespace WinScrub.Gui;

/// <summary>
/// Application entry point: loads settings, applies theme and language, prompts for
/// telemetry consent on first start and opens the main window.
/// </summary>
public partial class App : System.Windows.Application
{
    private GuiAppServices? services;
    private WinScrub.Core.Storage.FileLogger? logger;
    private MainWindow? mainWindow;

    /// <summary>
    /// Window used by pages to center dialogs; falls back to the main window.
    /// </summary>
    public static Window? CurrentMainWindow;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        // Last-resort handlers so an unexpected exception never silently kills the app.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            services = GuiAppServices.Create();
            logger = services.CreateLogger();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                UiStrings.Format("App.ManifestError", ex.Message),
                "WinScrub",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var settings = services.Settings;
        ThemeManager.Apply(settings.Theme);
        LocalizationManager.Apply(settings.UiLanguage);

        if (settings.TelemetryEnabled)
        {
            // Consent already given; nothing to prompt.
        }
        else if (FirstRunTracker.ShouldPrompt(services))
        {
            var dialog = new TelemetryPromptWindow();
            dialog.ShowDialog();
            settings.TelemetryEnabled = dialog.EnableTelemetry;
            FirstRunTracker.MarkPrompted(services);
            try
            {
                services.SettingsStore.Save(settings);
            }
            catch (Exception ex)
            {
                logger?.Warning("Saving telemetry consent failed: " + ex.Message);
            }
        }

        try
        {
            mainWindow = new MainWindow(services, () => new WinScrub.Core.Platform.WindowsPlatform());
            CurrentMainWindow = mainWindow;
            MainWindow = mainWindow;
            mainWindow.Show();

            // The first-run telemetry dialog is the only window alive during the
            // prompt, so the app must not shut down when it closes. From here on
            // the main window is what keeps the application running.
            ShutdownMode = ShutdownMode.OnMainWindowClose;

            if (settings.UpdateCheckEnabled)
            {
                ScheduleUpdateCheck(mainWindow, services);
            }
        }
        catch (Exception ex)
        {
            logger?.Error("Startup failed: " + ex);
            MessageBox.Show(
                UiStrings.Format("App.ManifestError", ex.Message),
                "WinScrub",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static void ScheduleUpdateCheck(MainWindow window, GuiAppServices services)
    {
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var checker = new UpdateCheckStarter(window, services);
            checker.Run();
        };
        timer.Start();
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        try
        {
            services?.SettingsStore.Save(services.Settings);
        }
        catch
        {
            // Settings persistence failures on shutdown are non-fatal.
        }
    }

    private void OnDispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        logger?.Error("Unhandled UI exception: " + e.Exception);
        try
        {
            MessageBox.Show(
                UiStrings.Format("Common.UnexpectedError", e.Exception.Message),
                UiStrings.Get("App.FatalTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // Never let the error dialog itself crash the handler.
        }

        e.Handled = true;
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        logger?.Error("Unhandled exception: " + (e.ExceptionObject as Exception)?.ToString());
    }

    private void OnUnobservedTaskException(object? sender, System.Threading.Tasks.UnobservedTaskExceptionEventArgs e)
    {
        logger?.Error("Unobserved task exception: " + e.Exception);
        e.SetObserved();
    }
}

/// <summary>
/// Tracks whether the first-run telemetry prompt was already shown, using a marker
/// file next to the settings file so the prompt appears exactly once.
/// </summary>
public static class FirstRunTracker
{
    private static string MarkerPath(GuiAppServices services)
    {
        return Path.Combine(services.AppPaths.StorageDirectory, "telemetry-prompted.marker");
    }

    public static bool ShouldPrompt(GuiAppServices services)
    {
        return !File.Exists(MarkerPath(services));
    }

    public static void MarkPrompted(GuiAppServices services)
    {
        try
        {
            File.WriteAllText(MarkerPath(services), DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
        }
        catch
        {
            // A missing marker only causes the prompt to show once more.
        }
    }
}

/// <summary>
/// Runs the startup update check once the main window is visible and surfaces the
/// result as a dialog when a newer release exists.
/// </summary>
public sealed class UpdateCheckStarter
{
    private readonly MainWindow window;
    private readonly GuiAppServices services;
    private readonly AboutViewModel checker;

    public UpdateCheckStarter(MainWindow window, GuiAppServices services)
    {
        this.window = window;
        this.services = services;
        checker = new AboutViewModel(services);
    }

    public void Run()
    {
        checker.CheckCompleted += OnCompleted;
        checker.CheckForUpdates(manual: false);
    }

    private void OnCompleted(UpdateCheckOutcome outcome)
    {
        if (!outcome.Succeeded || !outcome.UpdateAvailable || string.IsNullOrEmpty(outcome.ReleaseUrl))
        {
            return;
        }

        var dialog = new ConfirmWindow(
            UiStringsBridge.Get("Update.Title"),
            UiStringsBridge.Get("Update.Heading"),
            UiStringsBridge.Format("Update.Body", outcome.LatestVersion ?? "", checker.VersionText),
            UiStringsBridge.Get("Update.OpenButton"))
        {
            Owner = window,
        };
        if (dialog.ShowDialog() == true)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(outcome.ReleaseUrl!) { UseShellExecute = true });
            }
            catch
            {
                // Shell may be unavailable; ignore.
            }
        }
    }
}
