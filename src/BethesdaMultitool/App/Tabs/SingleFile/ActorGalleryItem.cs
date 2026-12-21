using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>
///     Adapts one Actors list row to Shared's thumbnail tile (plan slice A3), modeled on <see cref="AssetGalleryItem" />.
///     <para>
///         The reference pairs the actor row with its current inspector appearance. Each immutable loader creates its full recipe-keyed request through
///         its own tile route, so a scale change resets artwork without replacing the selected tile. Every tile asks
///         for artwork: an NPC's head, and since plan slice A7 a whole creature. The
///         export check is the row's batch selection (<see cref="NpcListItem.IsSelected" />), so a check made on a tile and
///         one made in the list are the same check; creature rows have none (<see cref="NpcListItem.CanBatchSelect" />).
///     </para>
/// </summary>
internal sealed class ActorGalleryItem : ThumbnailItem<ActorPortraitSubject>, IDisposable
{
    /// <summary>Segoe Fluent Icons "Contact": a tile still pending, or one with no artwork.</summary>
    private const string PersonGlyph = "";

    private readonly Func<uint, string?> _raceName;
    private readonly bool _hasThumbnailSource;
    private IStringCatalog _catalog;
    private Action? _checksChanged;

    /// <summary>Creates the tile for one row under the current source's request.</summary>
    /// <param name="actor">The stable row whose artwork the current loader supplies.</param>
    /// <param name="catalog">The window's live display catalog.</param>
    /// <param name="raceName">Resolves a race FormID to its display name for the caption.</param>
    /// <param name="checksChanged">Tells the Actors tab that a batch check changed, so its count text follows.</param>
    /// <param name="hasThumbnailSource">Whether this record source can produce portrait artwork.</param>
    /// <param name="preview">The selected equipment snapshot or null for an ordinary authored tile.</param>
    [SetsRequiredMembers]
    internal ActorGalleryItem(NpcListItem actor, IStringCatalog catalog, Func<uint, string?> raceName,
        Action checksChanged, bool hasThumbnailSource, ActorPortraitPreview? preview)
    {
        Reference = new ActorPortraitSubject(actor, preview);
        DisplayName = actor.DisplayName;
        _catalog = catalog;
        _raceName = raceName;
        _checksChanged = checksChanged;
        _hasThumbnailSource = hasThumbnailSource;
        actor.PropertyChanged += ActorPropertyChanged;
        RefreshMetadata(catalog);
    }

    /// <summary>The Actors list row this tile shows.</summary>
    internal NpcListItem Actor => Reference.Actor;

    /// <summary>FormID, Editor ID and race (or creature type), in the display language.</summary>
    public override string Caption => ActorGalleryText.Caption(Actor, _raceName, _catalog);

    /// <summary>NPCs and creatures request artwork when their record source can supply it.</summary>
    public override bool CanRequestThumbnail => _hasThumbnailSource && Reference.Preview?.Blocked != true;

    /// <summary>The person glyph, shown while a tile is pending or when its actor composed to nothing.</summary>
    public override string NoArtworkGlyph => PersonGlyph;

    /// <summary>No provenance badge.</summary>
    public override string Badge => string.Empty;

    /// <summary>The batch check exists where the list's does: NPC rows only, while the tile is current.</summary>
    public override bool CanCheck => _checksChanged is not null && Actor.CanBatchSelect;

    /// <summary>The row's batch selection; the list's check box and this tile's show the same value.</summary>
    public override bool IsChecked
    {
        get => Actor.IsSelected;
        set
        {
            if (!CanCheck || value == Actor.IsSelected)
            {
                return;
            }

            // The row raises IsSelected, which refreshes this tile's check through ActorPropertyChanged.
            Actor.IsSelected = value;
            _checksChanged?.Invoke();
        }
    }

    /// <summary>Name, FormID, Editor ID and race (or creature type and why there is no artwork), one per line.</summary>
    public override string Metadata => ActorGalleryText.Metadata(Actor, DisplayName, _raceName, _catalog);

    /// <summary>Detaches the row and the command owner and drops the realized bitmap.</summary>
    public void Dispose()
    {
        Actor.PropertyChanged -= ActorPropertyChanged;
        _checksChanged = null;
        IsRealized = false;
        Reset();
    }

    /// <summary>Refreshes the display strings after a language change, keeping artwork, checks and focus.</summary>
    /// <param name="catalog">The replacement display catalog.</param>
    internal void Refresh(IStringCatalog catalog)
    {
        _catalog = catalog;
        RefreshMetadata(catalog);
    }

    /// <summary>Forwards the row's batch-selection change to both of Shared's templates.</summary>
    /// <param name="sender">The row.</param>
    /// <param name="args">The changed property.</param>
    private void ActorPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(NpcListItem.IsSelected))
        {
            NotifyCheckStateChanged();
        }
    }
}
