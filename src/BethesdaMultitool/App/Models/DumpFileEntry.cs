using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>
///     Represents a dump file in the batch list.
/// </summary>
public sealed class DumpFileEntry : INotifyPropertyChanged
{
    private bool _isEditable = true;
    private bool _isSelected;
    private string _status = BatchDumpStatus.Pending;

    public string FilePath { get; set; } = "";
    public string FileName { get; set; } = "";
    public long Size { get; set; }

    /// <summary>Whether the row's check box takes a click: false while a batch runs, whose selection is fixed.</summary>
    public bool IsEditable
    {
        get => _isEditable;
        set
        {
            if (_isEditable != value)
            {
                _isEditable = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEditable)));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }
    }

    public string Status
    {
        get => _status;
        set
        {
            if (_status != value)
            {
                _status = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusColor)));
            }
        }
    }

    public string SizeFormatted => Size switch
    {
        >= 1024 * 1024 * 1024 => $"{Size / (1024.0 * 1024.0 * 1024.0):F2} GB",
        >= 1024 * 1024 => $"{Size / (1024.0 * 1024.0):F2} MB",
        >= 1024 => $"{Size / 1024.0:F2} KB",
        _ => $"{Size} B"
    };

    /// <summary>
    ///     Color reflecting the status's kind (BatchDumpStatus): green complete, blue analyzing or extracting, red
    ///     error, gray otherwise.
    /// </summary>
    public Brush StatusColor => BatchDumpStatus.KindOf(Status) switch
    {
        BatchDumpStatusKind.Complete => new SolidColorBrush(Colors.Green),
        BatchDumpStatusKind.Working => new SolidColorBrush(Colors.Blue),
        BatchDumpStatusKind.Failed => new SolidColorBrush(Colors.Red),
        _ => new SolidColorBrush(Colors.Gray)
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The row's accessible name: the file name, size and status columns the batch list shows.</summary>
    public override string ToString() => RowAccessibleName.Columns(FileName, SizeFormatted, Status);
}
