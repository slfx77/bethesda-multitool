using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>One classic game's registered world adapter (<see cref="ClassicWorldAdapters" />).</summary>
internal sealed class ClassicWorldAdapter
{
    private readonly Func<string, string?> _entryForAsset;
    private readonly Func<string, string?, string?>? _entryForLayeredAsset;
    private readonly Func<string, long, IClassicWorldDocumentSource> _open;

    /// <summary>Registers an adapter.</summary>
    /// <param name="game">The game it serves.</param>
    /// <param name="open">Opens the adapter over an install root with a source generation.</param>
    /// <param name="entryForAsset">
    ///     The catalog entry a browsed asset path opens (a map file opening its map), or null for an asset that is no world
    ///     entry; a pure name mapping that reads nothing.
    /// </param>
    /// <param name="hiddenLayerSets">
    ///     The layer sets the adapter's scenes open with turned off (<see cref="HiddenLayerSets" />), or null for none.
    /// </param>
    /// <param name="entryForLayeredAsset">
    ///     The same mapping given also the layer that supplies the asset (an Assets tree leaf's source label), used in
    ///     place of <paramref name="entryForAsset" /> when supplied: for an archive mounted at the tree root, whose members
    ///     carry no archive segment in their path (Oblivion PSP's GR.ARC). Null for a path-only mapping.
    /// </param>
    /// <param name="assetEntriesAreExact">
    ///     Whether every entry the mapping names for a leaf of a directory install is listed by the catalog
    ///     (<see cref="AssetEntriesAreExact" />); false for a mapping that names every member of a pack, map or not.
    /// </param>
    /// <exception cref="ArgumentNullException">A required delegate is null.</exception>
    /// <exception cref="ArgumentException">A layer-set identity is blank or named twice.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The game is <see cref="BethesdaGame.Unknown" /> or undefined.</exception>
    public ClassicWorldAdapter(BethesdaGame game, Func<string, long, IClassicWorldDocumentSource> open,
        Func<string, string?> entryForAsset, IReadOnlyCollection<string>? hiddenLayerSets = null,
        Func<string, string?, string?>? entryForLayeredAsset = null, bool assetEntriesAreExact = true)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(entryForAsset);
        if (game == BethesdaGame.Unknown || !Enum.IsDefined(game))
        {
            throw new ArgumentOutOfRangeException(nameof(game));
        }

        var hidden = hiddenLayerSets?.ToArray() ?? [];
        if (hidden.Any(string.IsNullOrWhiteSpace) || hidden.Distinct(StringComparer.Ordinal).Count() != hidden.Length)
        {
            throw new ArgumentException("Every hidden layer set must be a nonblank identity named once.",
                nameof(hiddenLayerSets));
        }

        Game = game;
        _open = open;
        _entryForAsset = entryForAsset;
        _entryForLayeredAsset = entryForLayeredAsset;
        AssetEntriesAreExact = assetEntriesAreExact;
        HiddenLayerSets = Array.AsReadOnly(hidden);
    }

    /// <summary>The game this adapter serves.</summary>
    public BethesdaGame Game { get; }

    /// <summary>
    ///     Whether every entry <see cref="EntryForAsset" /> names for a leaf of a directory install is one the catalog lists,
    ///     so the Assets pane may treat a file as a map before the catalog loads; false for Oblivion PSP, whose mapping
    ///     names every GR.ARC member, zone or not.
    /// </summary>
    public bool AssetEntriesAreExact { get; }

    /// <summary>
    ///     The identities of the source layer sets this adapter's scenes open with turned off, in the order given; empty for
    ///     most adapters. The Shared world view draws every layer set, default-off ones included, so a set the game never
    ///     draws (Brotherhood of Steel's collision terraces, <c>scene.collision</c>) is turned off here instead, and the
    ///     viewer's Layers settings can still turn it on.
    /// </summary>
    public IReadOnlyList<string> HiddenLayerSets { get; }

    /// <summary>Opens the adapter over an install.</summary>
    /// <param name="installRoot">The install root the classic locator detected (<c>AssetBrowseSession.SourcePath</c>).</param>
    /// <param name="generation">The nonnegative source generation every catalog, entry and document of it carries.</param>
    /// <param name="paletteLights">
    ///     The registry the source's palette light environments go to, or null for none: a source that draws palette
    ///     light programs (<see cref="IClassicPaletteLightSource" />) is attached to it under <paramref name="generation" />
    ///     before anything loads, and a source left unattached keeps its earlier drawing.
    /// </param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="ArgumentException">The install root is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The generation is negative.</exception>
    public IClassicWorldDocumentSource Open(string installRoot, long generation,
        ClassicPaletteLightRegistry? paletteLights = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var source = _open(installRoot, generation);
        if (paletteLights is not null && source is IClassicPaletteLightSource lit)
        {
            lit.AttachPaletteLights(environment => paletteLights.Register(generation, environment));
        }

        return source;
    }

    /// <summary>The catalog entry a browsed asset opens, or null.</summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <param name="layerSource">
    ///     The layer that supplies the asset (an Assets tree leaf's <c>Source</c>), or null when unknown; only an adapter
    ///     with a layered mapping reads it.
    /// </param>
    /// <returns>The entry identity, which the loaded catalog may or may not hold.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public string? EntryForAsset(string assetPath, string? layerSource = null)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        if (assetPath.Length == 0)
        {
            return null;
        }

        return _entryForLayeredAsset is { } layered ? layered(assetPath, layerSource) : _entryForAsset(assetPath);
    }
}
