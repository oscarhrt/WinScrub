using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using WinScrub.Gui.Pages;
using WinScrub.Gui.Services;

namespace WinScrub.Gui;

/// <summary>
/// Main window: sidebar navigation plus page host. Pages are created once and
/// switched by the nav radio buttons.
/// </summary>
public partial class MainWindow : Window
{
    private readonly GuiAppServices services;
    private readonly Func<WinScrub.Core.Platform.IPlatform> platformFactory;
    private CleanerPage? cleanerPage;
    private HistoryPage? historyPage;
    private SettingsPage? settingsPage;
    private AboutPage? aboutPage;

    public MainWindow(GuiAppServices services, Func<WinScrub.Core.Platform.IPlatform> platformFactory)
    {
        InitializeComponent();
        this.services = services;
        this.platformFactory = platformFactory;
        NavCleaner.Content = UiStringsBridge.Get("Nav.Cleaner");
        NavHistory.Content = UiStringsBridge.Get("Nav.History");
        NavSettings.Content = UiStringsBridge.Get("Nav.Settings");
        NavAbout.Content = UiStringsBridge.Get("Nav.About");
        Loaded += OnLoadedOnce;
    }

    private void OnLoadedOnce(object sender, RoutedEventArgs e)
    {
        // The XAML sets NavCleaner.IsChecked=True during parse, which happens before
        // the Checked handler can be attached reliably, so the initial page would
        // otherwise never be created. Create the Cleaner page explicitly here.
        if (PageHost.Content is null && NavCleaner.IsChecked == true)
        {
            ShowPage(ref cleanerPage, () => new CleanerPage(services, platformFactory));
        }

        RunDiagnosticCapture();
    }

    /// <summary>
    /// Re-applies localized nav captions and page texts after a language change.
    /// </summary>
    public void RefreshTexts()
    {
        NavCleaner.Content = UiStringsBridge.Get("Nav.Cleaner");
        NavHistory.Content = UiStringsBridge.Get("Nav.History");
        NavSettings.Content = UiStringsBridge.Get("Nav.Settings");
        NavAbout.Content = UiStringsBridge.Get("Nav.About");
        cleanerPage?.RefreshTexts();
        historyPage?.RefreshTexts();
        settingsPage?.RefreshTexts();
        aboutPage?.RefreshTexts();
    }

    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (PageHost is null)
        {
            return;
        }

        if (NavCleaner.IsChecked == true)
        {
            ShowPage(ref cleanerPage, () => new CleanerPage(services, platformFactory));
        }
        else if (NavHistory.IsChecked == true)
        {
            ShowPage(ref historyPage, () => new HistoryPage(services));
        }
        else if (NavSettings.IsChecked == true)
        {
            ShowPage(ref settingsPage, () => new SettingsPage(services));
        }
        else if (NavAbout.IsChecked == true)
        {
            ShowPage(ref aboutPage, () => new AboutPage(services));
        }
    }

    private void ShowPage<T>(ref T? field, Func<T> create)
        where T : UserControl
    {
        if (field is null)
        {
            field = create();
        }

        PageHost.Content = field;
    }

    /// <summary>
    /// Diagnostic self-capture used by the automated smoke test. Triggered by the
    /// WINSCRUB_SHOT environment variable: after <value>N</value> seconds the window
    /// renders each page to a PNG in the same directory and exits. Not reachable from
    /// normal user flows.
    /// </summary>
    private void RunDiagnosticCapture()
    {
        var spec = Environment.GetEnvironmentVariable("WINSCRUB_SHOT");
        if (string.IsNullOrEmpty(spec))
        {
            return;
        }

        var parts = spec.Split('|');
        var delaySeconds = 5;
        if (parts.Length > 0 && int.TryParse(parts[0], out var parsed))
        {
            delaySeconds = parsed;
        }

        var pages = parts.Length > 1
            ? parts[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
            : new[] { "cleaner" };

        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(delaySeconds),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                // First probe is the raw startup frame; the second probe adds a solid
                // red test rectangle to the window so the smoke test can distinguish
                // "render pipeline produces blank frames" from "XAML shows nothing".
                ProbeAndReport("startup");

                var overlay = new System.Windows.Controls.Border
                {
                    Background = System.Windows.Media.Brushes.Red,
                    Width = 120,
                    Height = 60,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                };
                var grid = (System.Windows.Controls.Grid)Content;
                grid.Children.Add(overlay);
                Dispatcher.Invoke(
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                    new Action(() => { }));
                ProbeAndReport("red-overlay");

                foreach (var page in pages)
                {
                    var pageName = page.Trim().ToLowerInvariant();
                    switch (pageName)
                    {
                        case "cleaner":
                            NavCleaner.IsChecked = true;
                            break;
                        case "history":
                            NavHistory.IsChecked = true;
                            break;
                        case "settings":
                            NavSettings.IsChecked = true;
                            break;
                        case "about":
                            NavAbout.IsChecked = true;
                            break;
                    }

                    // Let WPF run a full layout + render pass for the new page before
                    // capturing; without this the visual tree renders as a blank frame.
                    Dispatcher.Invoke(
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                        new Action(() => { }));

                    var rendered = CaptureCurrentPage();
                    if (rendered is not null)
                    {
                        var path = Environment.ExpandEnvironmentVariables(
                            $"%TEMP%\\winscrub-page-{pageName}.png");
                        using (var file = System.IO.File.Create(path))
                        {
                            rendered.CopyTo(file);
                        }

                        Console.WriteLine("captured " + path);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("capture failed: " + ex.Message);
            }
            finally
            {
                Application.Current.Shutdown(0);
            }
        };
        timer.Start();
    }

    private System.IO.MemoryStream? CaptureCurrentPage()
    {
        // Capture the whole window instead of the page subtree: rendering an element
        // whose ancestors have not been composed can yield an all-transparent frame.
        if (this is not System.Windows.Media.Visual root || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return null;
        }

        var width = (int)Math.Ceiling(ActualWidth);
        var height = (int)Math.Ceiling(ActualHeight);
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(this);

        // Flush the visual into the bitmap: RenderTargetBitmap can otherwise keep a
        // pending composition frame and encode an all-black image.
        System.Windows.Media.Imaging.BitmapSource source = bitmap;
        source.Freeze();

        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        var stream = new System.IO.MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// Writes a raw pixel histogram of the current window to a temp file so the
    /// smoke test can tell "capture produced a truly blank frame" from "frame has
    /// content but the encoder wrote nothing".
    /// </summary>
    private void ProbeAndReport(string label)
    {
        var visual = this as System.Windows.Media.Visual;
        var width = (int)Math.Ceiling(ActualWidth);
        var height = (int)Math.Ceiling(ActualHeight);
        var hostInfo = "host=null";
                if (PageHost?.Content is System.Windows.DependencyObject hostContent)
                {
                    var childCount = System.Windows.Media.VisualTreeHelper.GetChildrenCount(hostContent);
                    hostInfo = $"host={hostContent.GetType().Name} children={childCount}";
                }

                var lines = new List<string>
                {
                    "probe=" + label,
                    hostInfo,
            "actual=" + width + "x" + height,
            "isLoaded=" + IsLoaded,
        };
        try
        {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var bytes = new byte[width * height * 4];
            bitmap.CopyPixels(bytes, width * 4, 0);
            var distinct = new HashSet<int>();
            var nonZero = 0;
            for (var i = 0; i < bytes.Length; i += 4)
            {
                var value = bytes[i] | (bytes[i + 1] << 8) | (bytes[i + 2] << 16) | (bytes[i + 3] << 24);
                if (value != 0)
                {
                    nonZero++;
                }

                distinct.Add(value);
            }

            lines.Add("nonZeroPixels=" + nonZero);
            lines.Add("distinctColors=" + distinct.Count);
        }
        catch (Exception ex)
        {
            lines.Add("probeError=" + ex.Message);
        }

        File.WriteAllLines(
            Environment.ExpandEnvironmentVariables($"%TEMP%\\winscrub-probe-{label}.txt"),
            lines);
    }
}
