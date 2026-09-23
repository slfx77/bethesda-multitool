using System.ComponentModel;
using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     One row of the asset-type filter list: a kind present in the opened source, how many leaves
///     carry it, and whether the current <see cref="AssetKindFilter" /> admits it.
///     <para>
///         INTERIM (coordinator decision D8): this row model backs a BMT-owned checkbox list until the
///         shared category checkbox-list control replaces it. It already carries the shape that control
///         consumes (an ordinal <see cref="Id" />, a <see cref="LabelKey" /> and a <see cref="Count" />),
///         so the swap is a host change, not a model change. The Core filter behind it stays.
///     </para>
/// </summary>
internal sealed class AssetKindFilterOption : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs LabelChangedArgs = new(nameof(Label));
    private static readonly PropertyChangedEventArgs IsIncludedChangedArgs = new(nameof(IsIncluded));

    private string _label;
    private bool _isIncluded;

    /// <summary>Creates one option for a kind the census found, rendered through the current catalog.</summary>
    /// <param name="kind">The leaf kind this row toggles; never <see cref="AssetNodeKind.Folder" />.</param>
    /// <param name="count">How many leaves of the opened source carry the kind.</param>
    /// <param name="isIncluded">Whether the retained filter admits the kind right now.</param>
    /// <param name="catalog">The window's current display catalog.</param>
    internal AssetKindFilterOption(AssetNodeKind kind, int count, bool isIncluded, IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (kind == AssetNodeKind.Folder)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Folders are never filterable.");
        }

        Kind = kind;
        LabelKey = KeyFor(kind);
        Count = count;
        _isIncluded = isIncluded;
        _label = Render(catalog);
    }

    /// <summary>The leaf kind this row toggles.</summary>
    public AssetNodeKind Kind { get; }

    /// <summary>The kind's ordinal identity, the id the shared filter control will exchange.</summary>
    public int Id => (int)Kind;

    /// <summary>The resource key naming the kind in the current language.</summary>
    public string LabelKey { get; }

    /// <summary>How many leaves of the opened source carry <see cref="Kind" />.</summary>
    public int Count { get; }

    /// <summary>The checkbox caption: the kind's current-language name with its count.</summary>
    public string Label => _label;

    /// <summary>Whether the retained filter admits the kind; the checkbox mirrors it one-way.</summary>
    public bool IsIncluded
    {
        get => _isIncluded;
        internal set
        {
            if (_isIncluded == value) return;
            _isIncluded = value;
            PropertyChanged?.Invoke(this, IsIncludedChangedArgs);
        }
    }

    /// <summary>Raised for the label after a language change and for the included state after a filter change.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Re-renders the caption after a live language change without touching the filter.</summary>
    /// <param name="catalog">The replacement current-language catalog.</param>
    internal void Refresh(IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        _label = Render(catalog);
        PropertyChanged?.Invoke(this, LabelChangedArgs);
    }

    /// <summary>The resource key naming any kind, folders included, for preview and gallery captions.</summary>
    /// <param name="kind">Any tree node kind.</param>
    /// <returns>The <c>AssetKind_</c> key for the kind.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind" /> is not a defined kind.</exception>
    internal static string KeyFor(AssetNodeKind kind) => kind switch
    {
        AssetNodeKind.Folder => "AssetKind_Folder",
        AssetNodeKind.Archive => "AssetKind_Archive",
        AssetNodeKind.Plugin => "AssetKind_Plugin",
        AssetNodeKind.Texture => "AssetKind_Texture",
        AssetNodeKind.Model => "AssetKind_Model",
        AssetNodeKind.Audio => "AssetKind_Audio",
        AssetNodeKind.Video => "AssetKind_Video",
        AssetNodeKind.Sprite => "AssetKind_Sprite",
        AssetNodeKind.Map => "AssetKind_Map",
        AssetNodeKind.Text => "AssetKind_Text",
        AssetNodeKind.Save => "AssetKind_Save",
        AssetNodeKind.Raw => "AssetKind_Raw",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown asset kind.")
    };

    /// <summary>Formats the caption from the kind's name and the count.</summary>
    /// <param name="catalog">The catalog to render through.</param>
    private string Render(IStringCatalog catalog) =>
        catalog.Format("AssetTypeFilter_Option", catalog.GetString(LabelKey), Count);
}
