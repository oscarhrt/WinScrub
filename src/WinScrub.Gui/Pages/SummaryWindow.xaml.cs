using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using WinScrub.Core.Cleaning;
using WinScrub.Gui.Services;

namespace WinScrub.Gui.Pages;

/// <summary>
/// Post-run summary dialog: totals, per-item lines and aggregated notes.
/// </summary>
public partial class SummaryWindow : Window
{
    public SummaryWindow()
    {
        InitializeComponent();
    }

    public SummaryWindow(CleanResult result, bool isOneClick, string[] drives)
        : this()
    {
        TotalsText.Text = UiStringsBridge.Format("Summary.Totals",
            UiStringsBridge.Bytes(result.TotalBytesCleaned),
            result.TotalFilesCleaned.ToString("N0"),
            result.TotalFilesSkipped.ToString("N0"),
            result.TotalFilesFailed.ToString("N0"));
        NotesHeader.Text = UiStringsBridge.Get("Summary.NotesHeader");
        DetailsHeader.Text = UiStringsBridge.Get("Summary.DetailsHeader");
        CloseButton.Content = UiStringsBridge.Get("Summary.Close");

        var noteLines = new List<string>();
        var itemLines = new List<SummaryItemLine>();
        foreach (var item in result.Items)
        {
            var title = UiStringsBridge.TryGet("Item." + item.ItemId + ".Title") ?? item.ItemId;
            itemLines.Add(new SummaryItemLine(
                UiStringsBridge.Format("Summary.ItemLine",
                    title,
                    UiStringsBridge.Bytes(item.BytesCleaned),
                    item.FilesCleaned.ToString("N0"),
                    item.FilesSkipped.ToString("N0"),
                    item.FilesFailed.ToString("N0"))));
            foreach (var note in item.Notes)
            {
                noteLines.Add(title + ": " + note);
            }
        }

        if (noteLines.Count == 0)
        {
            noteLines.Add(UiStringsBridge.Get("Summary.NoProblems"));
        }

        NotesText.Text = string.Join(Environment.NewLine, noteLines);
        ItemsList.ItemsSource = itemLines;
    }

    private sealed class SummaryItemLine
    {
        public SummaryItemLine(string line)
        {
            Line = line;
        }

        public string Line { get; }
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
