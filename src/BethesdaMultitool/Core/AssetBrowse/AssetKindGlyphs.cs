namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The Segoe Fluent Icons glyph each kind's gallery tile shows until, or instead of, decoded artwork. Kept in Core so
///     the table is tested without the GUI; the Assets gallery tile (<c>AssetGalleryItem</c>) reads it. A picture kind
///     and a folder have no glyph of their own here: their tile shows the Shared tile's default artwork glyph.
///     <para>
///         Every listed kind has its own glyph. Until 2026-10-21 a model shared "Page" (U+E7C3) with unclassified files,
///         so a mesh (a Daggerfall ARCH3D record the tree's content sniff names, a Morrowind Xbox .nif entry) looked
///         unchanged; a model now shows the cube U+F158, which Segoe Fluent Icons and Segoe MDL2 Assets both draw as an
///         isometric cube (TestOutput/thumbnails-wave1-20261021/receipts/font_glyph_ascii.py renders both).
///     </para>
///     <para>
///         A picture whose producer declined it (a texture container or format this build has no exact reader for) shows
///         <see cref="DeclinedPicture" />, a circle with a bar, so it looks neither like a tile still waiting for its
///         artwork (the Shared tile's default, U+E91B) nor like one that failed (U+E783). A classic mesh the gallery
///         declines (too large or not a mesh) shows the same glyph rather than the cube it shows
///         while it waits; NIF models have no declined result. A declined movie keeps its film.
///     </para>
/// </summary>
internal static class AssetKindGlyphs
{
    /// <summary>The cube a model's tile shows.</summary>
    internal const string Model = "";

    /// <summary>The page an unclassified file's tile shows.</summary>
    internal const string Other = "";

    /// <summary>"Contact": the Actors tab's glyph for an actor tile without artwork (<c>ActorGalleryItem</c>).</summary>
    internal const string Actor = "";

    /// <summary>
    ///     A circle with a bar (U+F140): the glyph of a picture whose producer declined it. Segoe Fluent Icons and Segoe
    ///     MDL2 Assets both draw it (the receipt the class summary names); U+E733, the other circle with a bar, is missing
    ///     from Segoe MDL2 Assets.
    /// </summary>
    internal const string DeclinedPicture = "";

    /// <summary>The glyph the Shared tile shows for a picture still waiting for artwork (<c>ThumbnailTile.NoArtworkGlyph</c>).</summary>
    internal const string SharedPending = "";

    /// <summary>The glyph the Shared tile shows when a decode failed (<c>ThumbnailTile.PlaceholderGlyph</c>).</summary>
    internal const string SharedFailure = "";

    /// <summary>The kind's own glyph, or null when the tile keeps its default artwork glyph (pictures, folders).</summary>
    /// <param name="kind">Any node kind.</param>
    /// <returns>A single Segoe Fluent Icons code point, or null.</returns>
    internal static string? For(AssetNodeKind kind) => kind switch
    {
        AssetNodeKind.Folder => "\uE8B7",
        AssetNodeKind.Video => "",
        AssetNodeKind.Audio => "",
        AssetNodeKind.Model => Model,
        AssetNodeKind.Map => "",
        AssetNodeKind.Archive => "",
        AssetNodeKind.Plugin => "",
        AssetNodeKind.Text => "",
        AssetNodeKind.Save => "",
        AssetNodeKind.Raw => Other,
        AssetNodeKind.Actor => Actor,
        _ => null
    };

    /// <summary>
    ///     The glyph a declined tile of this kind shows, or null when it keeps its no-artwork glyph (a declined movie keeps
    ///     its film).
    /// </summary>
    /// <param name="kind">Any node kind.</param>
    /// <returns><see cref="DeclinedPicture" /> for a texture, sprite or model, else null.</returns>
    /// <remarks>
    ///     A model joined on 2026-11-24: a declined mesh (too large or not a mesh) used to keep the
    ///     cube it shows while it waits, so a Battlespire gallery's waiting and declined tiles looked the same.
    /// </remarks>
    internal static string? DeclinedFor(AssetNodeKind kind) =>
        kind is AssetNodeKind.Texture or AssetNodeKind.Sprite or AssetNodeKind.Model ? DeclinedPicture : null;
}
