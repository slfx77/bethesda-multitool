using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>A world texture decoded to RGBA: the raster a material names, with the levels the GE samples.</summary>
/// <param name="Name">The raster's own name (a material names it as the game compares names).</param>
/// <param name="Width">The base level's width.</param>
/// <param name="Height">The base level's height.</param>
/// <param name="Rgba">The base level, row-major RGBA, row 0 the top (v = 0).</param>
/// <param name="Source">
///     Where it was found: "the entry's texture dictionary", "the persistent stream NAME", or the loose <c>NAME.txd</c>
///     entry's name.
/// </param>
/// <param name="FilterAddressing">The raster's filter/addressing word (header +0x68), the word the GE samples by.</param>
/// <param name="Mipmapped">Whether the raster's format word carries the mipmap bit.</param>
/// <param name="GeLevels">
///     The GE level count (<see cref="OblivionPspWorldSampler.GeLevels" />), at most the stored levels.
/// </param>
/// <param name="SampledLevels">
///     The levels the GE samples, base first: the GE levels under a mip min filter, else the base level alone.
/// </param>
/// <param name="Alpha">The texel alpha over the sampled levels.</param>
internal sealed record OblivionPspDecodedTexture(
    string Name,
    int Width,
    int Height,
    byte[] Rgba,
    string Source,
    uint FilterAddressing,
    bool Mipmapped,
    int GeLevels,
    IReadOnlyList<DecodedTextureMipLevel> SampledLevels,
    OblivionPspTexelAlpha Alpha);

/// <summary>How a named texture of a zone resolved through its chain (<see cref="OblivionPspZoneTextures" />).</summary>
internal enum OblivionPspTextureOutcome
{
    /// <summary>A raster matched and decoded: the material is textured.</summary>
    Bound,

    /// <summary>No dictionary of a complete chain holds the name: untextured, as the game draws it.</summary>
    Unbound,

    /// <summary>
    ///     No searched dictionary holds the name, but the game may: the pack's persistent streams are not read, or part of
    ///     the chain does not read. Untextured.
    /// </summary>
    Unresolved,

    /// <summary>The bound raster does not decode: untextured (the game has already bound that raster).</summary>
    Undecodable
}

/// <summary>Where a name bound: the dictionary and raster of the first match in the chain's walk.</summary>
/// <param name="Role">The dictionary's stream role.</param>
/// <param name="EntryName">The pack entry holding the dictionary.</param>
/// <param name="DictionaryOrdinal">The dictionary's index among its entry's dictionaries.</param>
/// <param name="RasterOrdinal">The raster's ordinal in its dictionary.</param>
/// <param name="Shadowed">The later matches of the walk the binding shadows.</param>
internal sealed record OblivionPspTextureBinding(
    OblivionPspDictionaryRole Role,
    string EntryName,
    int DictionaryOrdinal,
    int RasterOrdinal,
    int Shadowed);

/// <summary>What one world material draws with: its decoded texture, or why it has none.</summary>
/// <param name="Texture">The texture, or null.</param>
/// <param name="Problem">
///     Why a named texture is not drawn, or null (also null for an untextured material); for an Unbound name, the
///     information text that says the game draws it untextured too.
/// </param>
internal sealed record OblivionPspMaterialTexture(OblivionPspDecodedTexture? Texture, string? Problem)
{
    /// <summary>How the name resolved, or null for a material that names no texture.</summary>
    public OblivionPspTextureOutcome? Outcome { get; init; }

    /// <summary>Where the name bound (Bound and Undecodable), or null.</summary>
    public OblivionPspTextureBinding? Binding { get; init; }

    /// <summary>
    ///     Why a binding in a recognized pack is uncertain: a part of the walk before it does not read, so the game may
    ///     bind the name there; null otherwise.
    /// </summary>
    public string? Warning { get; init; }
}

/// <summary>
///     The texture side of an Oblivion PSP zone world: reading the zone's own texture dictionaries
///     (<see cref="RwPspTextureDictionaryReader" />) and resolving each material's texture by name through the zone's texture
///     chain (<see cref="OblivionPspZoneTextures" />, <see cref="OblivionPspTextureChain" />, ASCII case-insensitively as the
///     game compares), decoded by <see cref="RwPspTexture" /> (which unswizzles the PSP GE block order; every retail raster
///     is swizzled).
/// </summary>
/// <remarks>
///     <para>
///         <b>Lookup</b> (Read and Emulated in 2006-11-21 and 2007-1-11:
///         docs/formats/oblivion-psp-texture-binding-20261026.md). The game binds a material's texture once, at its stream
///         read, through RenderWare's default find with no current dictionary: every live dictionary newest first, names
///         with ASCII a..z folded, the first match, the last stored raster of a dictionary first. BMT's chain is the zone's
///         own dictionaries, then, for a pack whose persistent stream list is read
///         (<see cref="OblivionPspPersistentStreamTable" />), those streams' dictionaries newest first, then the loose
///         <c>NAME.txd</c> entry. Other zones are never searched: the game releases and purges them before the zone's
///         stream loads. So 2006-11-21 binds 50 of the 1,483 render-world references its zones do not hold to the persistent
///         stream Body and leaves 1,433 untextured, as the game draws them; 2007-1-11 binds its 30 to Body. A name no live
///         dictionary holds is drawn untextured in its own color, with an information diagnostic; one the chain cannot settle
///         (an unrecognized pack, or a dictionary that does not read) with a warning.
///     </para>
///     <para>
///         <b>Assumed</b> for the four builds whose persistent streams are not read (2006-6-9, 2007-1-31, 2007-2-1,
///         2007-4-27): the own entry, then the loose <c>NAME.txd</c>. The own dictionary comes first in the game too (the
///         zone's dictionary is stored before its world, so it is the newest at the world's read; 72 of 72 2007-1-31 zones).
///         In 2007-1-31, 2007-2-1 and 2007-4-27 every world reference is held by its own entry, which the game searches
///         first, so no world result there depends on the persistent streams; placed names may (with 2007-1-11's list,
///         2007-1-31 and 2007-2-1 would bind CharTestSix's 31 CLUMP keys and one effect key: a what-if, design D5).
///         2006-6-9 binds all 1,039 of its world references in its loose dictionaries, which stand in for G, the oldest
///         live dictionary: if its executable follows the same rule the game searches them after every persistent stream
///         (binding verifier V5), so its world result depends on its unread persistent list (Assumed: no persistent stream
///         holds those names; 10 warrior references in 1_2_Crypt are also held by the class stream
///         CEnemyBehaviour.PrisonGuard) and, through the '%s-%s.txd' transitions, on the zone it is entered from.
///     </para>
///     <para>
///         <b>Levels.</b> The texture keeps the levels the GE samples (<see cref="OblivionPspWorldSampler" />): the base
///         level, and below it only under a mip min filter, the raster's GE levels (its width's count, at most the stored
///         ones). Retail: the 0x1103 and 0x1104 rasters (38 bound 2007-1-31 materials over 15 rasters) sample 3 or 4 of
///         their 7 or 8 stored levels; every other bound raster has one level. Their texel alpha is classified over those
///         levels (<see cref="OblivionPspWorldAlpha" />).
///     </para>
/// </remarks>
internal static class OblivionPspWorldTextures
{
    /// <summary>The decoded-bytes budget of one raster (the decoder's admission bound, not a memory budget).</summary>
    public const long MaximumDecodedBytes = 64L * 1024 * 1024;

    /// <summary>Reads one of an entry's texture dictionary resources.</summary>
    /// <param name="install">The install (the source identity).</param>
    /// <param name="entry">The entry.</param>
    /// <param name="entryBytes">The entry's bytes.</param>
    /// <param name="resource">The <c>rwID_TEXDICTIONARY</c> resource.</param>
    /// <param name="error">Why it does not read, or null.</param>
    /// <returns>The dictionary, or null.</returns>
    public static RwPspTextureDictionary? ReadDictionary(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry,
        byte[] entryBytes, OblivionPspResourceWrapper resource, out string? error)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(entryBytes);
        ArgumentNullException.ThrowIfNull(resource);
        var origin = new RwPspTextureDictionaryOrigin(install.PackPath, entry.Index, entry.Name, entry.Offset,
            entryBytes.Length, 0, resource.PayloadOffset, resource.AuthoringPath);
        return RwPspTextureDictionaryReader.TryRead(entryBytes.AsSpan(resource.PayloadOffset, resource.PayloadLength),
            origin, OblivionPspWorldZone.MaximumDictionaryBytes, out error);
    }

    /// <summary>Reads a loose dictionary entry: a bare <c>0x0016</c> root at offset 0 filling the entry.</summary>
    /// <param name="install">The install.</param>
    /// <param name="entry">The <c>NAME.txd</c> entry.</param>
    /// <param name="entryBytes">Its bytes.</param>
    /// <param name="error">Why it does not read, or null.</param>
    /// <returns>The dictionary, or null.</returns>
    public static RwPspTextureDictionary? ReadLooseDictionary(OblivionPspWorldInstall install,
        OblivionPspArchiveEntry entry, byte[] entryBytes, out string? error)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(entryBytes);
        var origin = new RwPspTextureDictionaryOrigin(install.PackPath, entry.Index, entry.Name, entry.Offset,
            entryBytes.Length, 0, 0, entry.Name);
        return RwPspTextureDictionaryReader.TryRead(entryBytes, origin, OblivionPspWorldZone.MaximumDictionaryBytes,
            out error);
    }

    /// <summary>Resolves and decodes every material's texture through a zone's resolver (see the type remarks).</summary>
    /// <param name="world">The decoded world.</param>
    /// <param name="textures">The zone's resolver, which the placed objects share.</param>
    /// <param name="cancellationToken">Observed per material.</param>
    /// <returns>One resolution per material, index-aligned with the world's list.</returns>
    public static IReadOnlyList<OblivionPspMaterialTexture> Resolve(RwWorld world, OblivionPspZoneTextures textures,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(textures);
        var result = new OblivionPspMaterialTexture[world.Materials.Count];
        for (var index = 0; index < result.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result[index] = world.Materials[index].Texture is { } reference
                ? textures.Resolve(reference.Name)
                : new OblivionPspMaterialTexture(null, null);
        }

        return result;
    }
}
