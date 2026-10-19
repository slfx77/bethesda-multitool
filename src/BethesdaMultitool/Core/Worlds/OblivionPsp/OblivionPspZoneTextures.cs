using System.Globalization;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The texture names of one Oblivion PSP zone resolved to decoded rasters, for its render world and its placed objects
///     alike: the zone entry's own native texture dictionaries first, in stored order, then the loose <c>NAME.txd</c> entry
///     (the June 2006 build), each name compared as the game compares it (<see cref="OblivionPspTextureNameComparer" />).
/// </summary>
/// <remarks>
///     <para>
///         A name must match ONE raster of the searched set: none is missing (the problem names the other zone entries that
///         hold it, which are never used), more than one is ambiguous; neither is resolved by a first or a cross-entry match.
///         A resolved texture is named by its raster's own name, and each name is resolved and decoded once per zone.
///     </para>
///     <para>
///         <b>Case.</b> The game's dictionary find (0x218E6C -> 0x21963C) compares with 0x218DE0, which folds ASCII a..z on
///         both sides (placed-objects verifier VERDICT.txt claim 14, correction C2, which replaces "exact name" in the world
///         rules too). Folding changes no retail resolution (measured over the six builds, world and placed).
///     </para>
///     <para>
///         <b>Assumed</b> (world rule A10): own-entry binding equals the game's only if the zone's dictionary is the newest
///         live one when the zone loads (the find walks every live dictionary, newest first). The RWS's own PI dictionary
///         (chunk 0x23) is never searched: the game's RWS loader skips it (<see cref="OblivionPspRwsStream" />).
///     </para>
/// </remarks>
internal sealed class OblivionPspZoneTextures
{
    /// <summary>The decoded-bytes budget of one raster (the decoder's admission bound, not a memory budget).</summary>
    public const long MaximumDecodedBytes = OblivionPspWorldTextures.MaximumDecodedBytes;

    private readonly Dictionary<string, OblivionPspMaterialTexture> _cache =
        new(OblivionPspTextureNameComparer.Instance);

    private readonly IReadOnlyList<RwPspTextureDictionary> _dictionaries;
    private readonly Func<string, IReadOnlyList<string>> _elsewhere;
    private readonly RwPspTextureDictionary? _loose;

    /// <summary>Creates the resolver of a zone.</summary>
    /// <param name="dictionaries">The entry's own dictionaries, in stored order.</param>
    /// <param name="loose">The loose dictionary, or null.</param>
    /// <param name="elsewhere">For a missing name, the other zone entries that hold it (may be empty).</param>
    public OblivionPspZoneTextures(IReadOnlyList<RwPspTextureDictionary> dictionaries, RwPspTextureDictionary? loose,
        Func<string, IReadOnlyList<string>> elsewhere)
    {
        ArgumentNullException.ThrowIfNull(dictionaries);
        ArgumentNullException.ThrowIfNull(elsewhere);
        _dictionaries = dictionaries;
        _loose = loose;
        _elsewhere = elsewhere;
    }

    /// <summary>The rasters of a set of dictionaries whose names match, as the game compares them.</summary>
    /// <param name="name">The name a material gives.</param>
    /// <param name="dictionaries">The dictionaries searched.</param>
    /// <returns>The matching rasters, in dictionary then raster order.</returns>
    public static RwPspTextureDictionaryRaster[] Candidates(string name,
        IEnumerable<RwPspTextureDictionary> dictionaries)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(dictionaries);
        return dictionaries.SelectMany(static dictionary => dictionary.Rasters)
            .Where(raster => raster.ExactName is { } exact &&
                             OblivionPspTextureNameComparer.Instance.Equals(exact, name))
            .ToArray();
    }

    /// <summary>Resolves and decodes a name (see the type remarks), once per zone.</summary>
    /// <param name="name">The name a material gives.</param>
    /// <returns>The resolution: a texture, or a problem.</returns>
    public OblivionPspMaterialTexture Resolve(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_cache.TryGetValue(name, out var resolution))
        {
            resolution = ResolveName(name);
            _cache.Add(name, resolution);
        }

        return resolution;
    }

    private OblivionPspMaterialTexture ResolveName(string name)
    {
        var found = Candidates(name, _dictionaries);
        var source = "the entry's texture dictionary";
        if (found.Length == 0 && _loose is not null)
        {
            found = Candidates(name, [_loose]);
            source = _loose.Origin.EntryName;
        }

        if (found.Length == 0)
        {
            var others = _elsewhere(name);
            var where = others.Count == 0
                ? "no other zone entry of the pack holds it either"
                : "only " + string.Join(", ", others) + " (another entry; not used)";
            return new OblivionPspMaterialTexture(null,
                "texture '" + name + "' is not in this zone's own dictionaries; " + where);
        }

        if (found.Length > 1)
        {
            return new OblivionPspMaterialTexture(null, string.Create(CultureInfo.InvariantCulture,
                $"texture '{name}' names {found.Length} rasters in this zone's dictionaries; none is chosen"));
        }

        var raster = found[0];
        var texture = raster.TryDecode(MaximumDecodedBytes, out var error);
        if (texture is null)
        {
            return new OblivionPspMaterialTexture(null, "texture '" + name + "' does not decode: " + error);
        }

        var word = texture.FilterAddressingWord;
        var geLevels = Math.Min(OblivionPspWorldSampler.GeLevels(texture.Width, texture.IsMipmapped), texture.MipCount);
        var sampled = texture.MipLevels.Take(OblivionPspWorldSampler.UsesLevels(word) ? geLevels : 1).ToArray();
        var level = sampled[0];
        return new OblivionPspMaterialTexture(new OblivionPspDecodedTexture(raster.ExactName ?? name, level.Width,
            level.Height, level.Pixels, source, word, texture.IsMipmapped, geLevels, sampled,
            OblivionPspWorldAlpha.Classify(sampled)), null);
    }
}
