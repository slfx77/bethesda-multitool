using System.ComponentModel;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Localization;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using ArchiveEntry = BethesdaMultitool.Core.Formats.Archives.ArchiveEntry;

namespace BethesdaMultitool;

/// <summary>
///     Data model for BSA file entries in the list.
/// </summary>
public sealed class BsaFileEntry : INotifyPropertyChanged
{
    private static SolidColorBrush? _grayBrush;
    private static SolidColorBrush? _greenBrush;
    private static SolidColorBrush? _yellowBrush;
    private static SolidColorBrush? _blueBrush;
    private static SolidColorBrush? _redBrush;

    private bool _isSelected = true;
    private BsaExtractionStatus _status = BsaExtractionStatus.Pending;
    private string? _statusMessage;

    private static SolidColorBrush GrayBrush => _grayBrush ??= new SolidColorBrush(Colors.Gray);
    private static SolidColorBrush GreenBrush => _greenBrush ??= new SolidColorBrush(Colors.Green);
    private static SolidColorBrush YellowBrush => _yellowBrush ??= new SolidColorBrush(Colors.Yellow);
    private static SolidColorBrush BlueBrush => _blueBrush ??= new SolidColorBrush(Colors.DodgerBlue);
    private static SolidColorBrush RedBrush => _redBrush ??= new SolidColorBrush(Colors.OrangeRed);

    /// <summary>Backing archive entry — a BSA or a BA2 file, resolved by <see cref="ArchiveReader" />.</summary>
    public required ArchiveEntry Record { get; init; }

    public string FullPath => Record.FullPath;
    public string FileName => Record.Name;
    public string FolderPath => Record.FolderPath;
    public long Size => Record.Size;
    public bool IsCompressed => Record.Compressed;

    public string SizeDisplay => Size switch
    {
        < 1024 => $"{Size} B",
        < 1024 * 1024 => $"{Size / 1024.0:F1} KB",
        _ => $"{Size / (1024.0 * 1024.0):F2} MB"
    };

    public string CompressedDisplay => IsCompressed ? Strings.Get("BsaExtractor_CompressedYes") : "";
    public SolidColorBrush CompressedColor => IsCompressed ? GreenBrush : GrayBrush;

    public string Extension => Record.Extension;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }
    }

    public BsaExtractionStatus Status
    {
        get => _status;
        set
        {
            if (_status != value)
            {
                _status = value;
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(StatusDisplay));
                OnPropertyChanged(nameof(StatusColor));
            }
        }
    }

    public string? StatusMessage
    {
        get => _statusMessage;
        set
        {
            if (_statusMessage != value)
            {
                _statusMessage = value;
                OnPropertyChanged(nameof(StatusMessage));
                OnPropertyChanged(nameof(StatusDisplay));
            }
        }
    }

    public string StatusDisplay => _status switch
    {
        BsaExtractionStatus.Pending => "",
        BsaExtractionStatus.Extracting => Strings.Get("BsaExtractor_EntryExtracting"),
        BsaExtractionStatus.Converting => Strings.Get("BsaExtractor_EntryConverting"),
        BsaExtractionStatus.Done => _statusMessage ?? Strings.Get("BsaExtractor_EntryDone"),
        BsaExtractionStatus.Skipped => _statusMessage ?? Strings.Get("BsaExtractor_EntrySkipped"),
        BsaExtractionStatus.Failed => _statusMessage ?? Strings.Get("BsaExtractor_EntryFailed"),
        _ => ""
    };

    public SolidColorBrush StatusColor => _status switch
    {
        BsaExtractionStatus.Pending => GrayBrush,
        BsaExtractionStatus.Extracting => BlueBrush,
        BsaExtractionStatus.Converting => YellowBrush,
        BsaExtractionStatus.Done => GreenBrush,
        BsaExtractionStatus.Skipped => GrayBrush,
        BsaExtractionStatus.Failed => RedBrush,
        _ => GrayBrush
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The row's accessible name: the five text columns the archive file list shows, in order.</summary>
    public override string ToString() =>
        RowAccessibleName.Columns(FileName, FolderPath, SizeDisplay, CompressedDisplay, StatusDisplay);

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
