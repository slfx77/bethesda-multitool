using System.Globalization;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>A world texture decoded to RGBA: the base level of the raster a material names.</summary>
/// <param name="Name">The raster name, which the material names exactly.</param>
/// <param name="Width">The base level's width.</param>
/// <param name="Height">The base level's height.</param>
/// <param name="Rgba">The base level, row-major RGBA, row 0 the top (v = 0).</param>
/// <param name="HasTransparency">Whether any texel's alpha is below 255.</param>
/// <param name="Source">Where it was found: the entry's dictionary or the loose <c>NAME.txd</c>.</param>
internal sealed record OblivionPspDecodedTexture(
    string Name,
    int Width,
    int Height,
    byte[] Rgba,
    bool HasTransparency,
    string Source);

/// <summary>What one world material draws with: its decoded texture, or why it has none.</summary>
/// <param name="Texture">The texture, or null.</param>
/// <param name="Problem">Why a named texture is not drawn, or null (also null for an untextured material).</param>
internal sealed record OblivionPspMaterialTexture(OblivionPspDecodedTexture? Texture, string? Problem);

/// <summary>
///     The texture side of an Oblivion PSP zone world: reading the zone's own texture dictionaries
///     (<see cref="RwPspTextureDictionaryReader" />) and resolving each material's texture by exact name in them, decoded by
///     <see cref="RwPspTexture" /> (which unswizzles the PSP GE block order; every retail raster is swizzled).
/// </summary>
/// <remarks>
///     <para>
///         <b>Lookup.</b> The entry's own dictionaries first, in stored order, then the loose <c>NAME.txd</c> entry. A name
///         must match ONE raster: none is <c>missing</c> (and the catalog says which other zone entries hold it), more than
///         one in the searched set is <c>ambiguous</c>. Neither is resolved by a first or a cross-entry match; the material
///         is drawn untextured in its own color and the model document carries a diagnostic naming the problem (the
///         census's rule for 2006-11-21 and 2007-1-11, where 1,483 and 30 render-world references resolve only in another
///         entry).
///     </para>
///     <para>
///         Only the base level is kept: the world view samples one level, and the 15 multi-level retail rasters carry their
///         lower levels as authored, which a later document could retain.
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

    /// <summary>Resolves and decodes every material's texture (see the type remarks).</summary>
    /// <param name="world">The decoded world.</param>
    /// <param name="dictionaries">The entry's own dictionaries, in stored order.</param>
    /// <param name="loose">The loose dictionary, or null.</param>
    /// <param name="elsewhere">For a missing name, the other zone entries that hold it (may be empty).</param>
    /// <param name="cancellationToken">Observed per texture.</param>
    /// <returns>One resolution per material, index-aligned with the world's list.</returns>
    public static IReadOnlyList<OblivionPspMaterialTexture> Resolve(RwWorld world,
        IReadOnlyList<RwPspTextureDictionary> dictionaries, RwPspTextureDictionary? loose,
        Func<string, IReadOnlyList<string>> elsewhere, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(dictionaries);
        ArgumentNullException.ThrowIfNull(elsewhere);
        var byName = new Dictionary<string, OblivionPspMaterialTexture>(StringComparer.Ordinal);
        var result = new OblivionPspMaterialTexture[world.Materials.Count];
        for (var index = 0; index < result.Length; index++)
        {
            if (world.Materials[index].Texture is not { } reference)
            {
                result[index] = new OblivionPspMaterialTexture(null, null);
                continue;
            }

            if (!byName.TryGetValue(reference.Name, out var resolution))
            {
                cancellationToken.ThrowIfCancellationRequested();
                resolution = ResolveName(reference.Name, dictionaries, loose, elsewhere);
                byName.Add(reference.Name, resolution);
            }

            result[index] = resolution;
        }

        return result;
    }

    private static OblivionPspMaterialTexture ResolveName(string name, IReadOnlyList<RwPspTextureDictionary> dictionaries,
        RwPspTextureDictionary? loose, Func<string, IReadOnlyList<string>> elsewhere)
    {
        var found = Candidates(name, dictionaries);
        var source = "the entry's texture dictionary";
        if (found.Count == 0 && loose is not null)
        {
            found = Candidates(name, [loose]);
            source = loose.Origin.EntryName;
        }

        if (found.Count == 0)
        {
            var others = elsewhere(name);
            var where = others.Count == 0
                ? "no other zone entry of the pack holds it either"
                : "only " + string.Join(", ", others) + " (another entry; not used)";
            return new OblivionPspMaterialTexture(null,
                "texture '" + name + "' is not in this zone's own dictionaries; " + where);
        }

        if (found.Count > 1)
        {
            return new OblivionPspMaterialTexture(null, string.Create(CultureInfo.InvariantCulture,
                $"texture '{name}' names {found.Count} rasters in this zone's dictionaries; none is chosen"));
        }

        var texture = found[0].TryDecode(MaximumDecodedBytes, out var error);
        if (texture is null)
        {
            return new OblivionPspMaterialTexture(null, "texture '" + name + "' does not decode: " + error);
        }

        var level = texture.MipLevels[0];
        var transparent = false;
        for (var alpha = 3; alpha < level.Pixels.Length; alpha += 4)
        {
            if (level.Pixels[alpha] != 255)
            {
                transparent = true;
                break;
            }
        }

        return new OblivionPspMaterialTexture(
            new OblivionPspDecodedTexture(name, level.Width, level.Height, level.Pixels, transparent, source), null);
    }

    private static List<RwPspTextureDictionaryRaster> Candidates(string name,
        IReadOnlyList<RwPspTextureDictionary> dictionaries)
    {
        var found = new List<RwPspTextureDictionaryRaster>();
        foreach (var dictionary in dictionaries)
        {
            found.AddRange(dictionary.FindExactName(name).Occurrences);
        }

        return found;
    }
}
