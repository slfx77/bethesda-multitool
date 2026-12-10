using System.ComponentModel;
using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool;

/// <summary>
///     One row of the Assets extraction table (ExtractionProgressTable), as shown and announced: the file's path, then
///     its state while it waits or works, or its outcome once it ended (<see cref="AssetExtractionRunView" />). The
///     template binds the state, the outcome and the accessible name one way, so a Waiting row changes in place.
/// </summary>
public sealed class ExtractionRow : INotifyPropertyChanged
{
    /// <summary>A row with its first texts.</summary>
    /// <param name="virtualPath">The file's path; it never changes.</param>
    /// <param name="stateText">Waiting or Working, or null once the row ended.</param>
    /// <param name="detail">The outcome, or null while the row has not ended.</param>
    internal ExtractionRow(string virtualPath, string? stateText, string? detail)
    {
        VirtualPath = virtualPath;
        StateText = stateText;
        Detail = detail;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The file's path.</summary>
    public string VirtualPath { get; }

    /// <summary>Waiting or Working, or null once the row ended.</summary>
    public string? StateText { get; private set; }

    /// <summary>The outcome (Extracted or the output path, notes, Failed and the reason), or null before it.</summary>
    public string? Detail { get; private set; }

    /// <summary>The row's accessible name: its texts in display order (<see cref="RowAccessibleName.Columns" />).</summary>
    public string AccessibleName => RowAccessibleName.Columns(VirtualPath, StateText, Detail);

    /// <inheritdoc />
    public override string ToString() => AccessibleName;

    /// <summary>Shows new texts; nothing is raised when they are the ones shown.</summary>
    /// <param name="stateText">Waiting or Working, or null once the row ended.</param>
    /// <param name="detail">The outcome, or null while the row has not ended.</param>
    internal void ShowTexts(string? stateText, string? detail)
    {
        if (string.Equals(StateText, stateText, StringComparison.Ordinal) &&
            string.Equals(Detail, detail, StringComparison.Ordinal))
        {
            return;
        }

        StateText = stateText;
        Detail = detail;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StateText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Detail)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AccessibleName)));
    }
}
