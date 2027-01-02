using System;
using System.Collections.Generic;
using System.Linq;
using WinScrub.Core.Cleaning;
using WinScrub.Core.Manifest;
using WinScrub.Core.Platform;
using WinScrub.Core.Resources;
using WinScrub.Core.Scanning;
using WinScrub.Core.Storage;
using WinScrub.Gui.Helpers;

namespace WinScrub.Gui.Services;

/// <summary>
/// One selectable row on the cleaner page: manifest item plus scan outcome.
/// </summary>
public sealed class CleanItemRow : ObservableObject
{
    private bool isSelected;
    private ScanItemResult? scan;
    private CleanItemResult? clean;

    public CleanItemRow(CleanupItem item)
    {
        Item = item;
        isSelected = item.DefaultSelected;
    }

    public CleanupItem Item { get; }

    public string Id => Item.Id;

    public string Title => UiStrings.TryGet(Item.TitleKey) ?? Item.Id;

    public string Description => UiStrings.TryGet(Item.DescriptionKey) ?? "";

    public string RiskText => UiStrings.Get("Risk." + RiskKey(Item.Risk));

    public static string RiskKey(CleanupRisk risk)
    {
        switch (risk)
        {
            case CleanupRisk.Safe: return "Safe";
            case CleanupRisk.Caution: return "Caution";
            default: return "Advanced";
        }
    }

    /// <summary>
    /// Machine-stable risk key (Safe/Caution/Advanced) used by XAML triggers to
    /// colour the badge; unlike <see cref="RiskText"/> it is not localized.
    /// </summary>
    public string RiskKind => RiskKey(Item.Risk);

    public bool IsRisky => Item.Risk != CleanupRisk.Safe;

    public bool RequiresAdmin => Item.RequiresAdmin;

    /// <summary>
    /// All rows are selectable by the user; the check box binds to this so it always
    /// reflects the current selection state without disabling entries.
    /// </summary>
    public bool CanSelect => true;

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }

    public ScanItemResult? Scan
    {
        get => scan;
        set
        {
            if (SetProperty(ref scan, value))
            {
                Raise(nameof(ScanStatusText));
            }
        }
    }

    public CleanItemResult? Clean
    {
        get => clean;
        set
        {
            if (SetProperty(ref clean, value))
            {
                Raise(nameof(CleanStatusText));
            }
        }
    }

    public string ScanStatusText
    {
        get
        {
            if (Scan is null)
            {
                return "";
            }

            switch (Scan.Status)
            {
                case ScanItemStatus.Completed:
                    return ByteFormat.Format(Scan.ReclaimableBytes);
                case ScanItemStatus.Skipped:
                    return UiStrings.Get("Status.Skipped");
                default:
                    return UiStrings.Get("Status.Failed");
            }
        }
    }

    public string CleanStatusText
    {
        get
        {
            if (Clean is null)
            {
                return "";
            }

            switch (Clean.Status)
            {
                case CleanItemStatus.Completed:
                    return ByteFormat.Format(Clean.BytesCleaned);
                case CleanItemStatus.Skipped:
                    return UiStrings.Get("Status.Skipped");
                default:
                    return UiStrings.Get("Status.Failed");
            }
        }
    }

    /// <summary>
    /// Re-raises the localized title and description after a language change.
    /// </summary>
    public void RefreshText()
    {
        Raise(nameof(Title));
        Raise(nameof(Description));
        Raise(nameof(RiskText));
    }

    /// <summary>
    /// Public property-change raise for sibling view models.
    /// </summary>
    public void OnPropertyChanged(string name)
    {
        Raise(name);
    }
}

/// <summary>
/// One selectable drive row on the cleaner page.
/// </summary>
public sealed class DriveRow : ObservableObject
{
    private bool isSelected;

    public DriveRow(DriveScanInfo drive)
    {
        Letter = drive.Letter;
        TotalBytes = drive.TotalBytes;
        FreeBytes = drive.FreeBytes;
        Available = drive.Available;
        VolumeLabel = drive.VolumeLabel ?? string.Empty;
        isSelected = drive.Available;
    }

    public string Letter { get; }

    public long TotalBytes { get; }

    public long FreeBytes { get; }

    public bool Available { get; }

    /// <summary>
    /// Volume label (e.g. "Windows"), or empty when the drive has none.
    /// </summary>
    public string VolumeLabel { get; }

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }

    public string CapacityText => UiStrings.Format("Drive.Capacity", ByteFormat.Format(TotalBytes), ByteFormat.Format(FreeBytes));

    /// <summary>
    /// Drive letter plus volume label, e.g. "C:" or "D: (Data)".
    /// </summary>
    public string DriveName => string.IsNullOrWhiteSpace(VolumeLabel)
        ? Letter + ":"
        : Letter + ": (" + VolumeLabel + ")";

    /// <summary>
    /// Text shown in the drive check box: letter, volume label and capacity.
    /// </summary>
    public string DisplayText => DriveName + " — " + CapacityText;

    /// <summary>
    /// Public property-change raise for sibling view models.
    /// </summary>
    public void OnPropertyChanged(string name)
    {
        Raise(name);
    }
}
