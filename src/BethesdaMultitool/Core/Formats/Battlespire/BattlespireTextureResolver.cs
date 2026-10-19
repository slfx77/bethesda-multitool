using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     Resolves a Battlespire mesh material (the (archive, record) pair <see cref="XnGineSubMesh" /> carries, which for
///     this game is the plane's 32-bit texture key split into its high and low words) to the BSI image it names, out of
///     <c>BSI.BSA</c>.
///     <para>
///         The key decodes through <see cref="BattlespireTextureName" /> into a stem (<c>wall35</c>), and the stem finds its
///         entry by GAME.EXE's own rule (<see cref="BattlespireBsiLookup" />, verified 2026-10-09): the FIRST entry, in
///         BSI.BSA's directory order, that the findfirst pattern <c>WALL35*.BSI</c> matches. That is <c>WALL35.BSI</c> for
///         686 of the 701 retail name keys; for 7 it is a longer name (<c>strut0</c> takes <c>STRUT01.BSI</c>, and
///         <c>gold</c> takes <c>GOLD00.BSI</c>, which precedes <c>GOLD.BSI</c>), each listed in <see cref="PrefixMatches" />
///         so that a prefix match is never silent. ⛔ Until 2026-10-09 this asked for <c>STEM.BSI</c> exactly, which found
///         nothing for strut0, presto, keyhol and wwheel and drew the wrong image for gold, kepent and post.
///     </para>
///     <para>
///         The entry's first image's first frame is rendered through its display palette
///         (<see cref="BsiImage.DisplayPalette" />, decided by <see cref="BsiDisplayPalette" />: the <c>HICL</c>, as GAME.EXE
///         draws the texture at full light), the same rule <c>sprite render</c> and the flat billboards follow. ⛔ Until
///         2026-10-08 it was the <c>CMAP</c>, a permutation of the HICL's colors that GAME.EXE never reads. GAME.EXE binds
///         an entry's LAST image; no retail mesh texture holds more than one, so image 0 is that image.
///     </para>
///     <para>
///         Solid planes become a small solid texture, so the GLB and the viewer treat every material alike: a color key (at
///         or above <see cref="BattlespireTextureName.SolidColorThreshold" />) draws its low word, and a stem no entry
///         matches draws GAME.EXE's fill word 0xFFFE (<see cref="BattlespireTextureName.UnresolvedFillWord" />,
///         <c>FUN_00073C6C</c> 0x73E0A), white. Retail has eight such stems, the hand keys <c>hand00</c>, 01, 02, 03, 05,
///         07, 08 and 09 of EPUNCH.3D (144 planes over 3D.BSA and 3D.BS6; the archive's <c>HAND.BSI</c> is shorter than the
///         stem), and each is reported through <see cref="MissingNames" />.
///     </para>
///     <para>
///         Two outputs for the two consumers: <see cref="Resolve" /> hands the GLB exporter a PNG,
///         <see cref="ResolveDecoded" /> hands the native viewer RGBA pixels it registers as a generated texture under
///         <see cref="TexturePathFor" />. Both are cached per key, and each stem's lookup is cached and kept, in first-seen
///         order, in <see cref="Lookups" />.
///     </para>
/// </summary>
internal sealed class BattlespireTextureResolver : IDisposable
{
    /// <summary>Pixel size of the texture stood in for a solid-color plane.</summary>
    public const int SolidColorTextureSize = 4;

    private const string ArchiveName = "BSI.BSA";

    private readonly ArchiveHandle? _archive;
    private readonly Dictionary<uint, DecodedTexture?> _decoded = [];

    /// <summary>The archive's entry names in FILE order, the order GAME.EXE's findfirst walks.</summary>
    private readonly List<string> _directory = [];

    /// <summary>Each directory entry's full path in the archive, at the same index as its name.</summary>
    private readonly List<string> _fullPaths = [];

    private readonly List<BattlespireTextureLookup> _lookupOrder = [];
    private readonly Dictionary<string, (BattlespireTextureLookup Lookup, int Index)> _lookups = new(StringComparer.Ordinal);
    private readonly List<string> _missing = [];
    private readonly HashSet<string> _missingSet = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, XnGineTexturePng?> _pngs = [];
    private readonly List<BattlespireTextureLookup> _prefixMatches = [];

    private BattlespireTextureResolver(ArchiveHandle? archive)
    {
        _archive = archive;
        if (archive is null)
        {
            return;
        }

        foreach (var entry in archive.ListFiles())
        {
            _directory.Add(entry.Name);
            _fullPaths.Add(entry.FullPath);
        }
    }

    /// <summary>Whether <c>BSI.BSA</c> was found; without it only color planes resolve.</summary>
    public bool HasArchive => _archive is not null;

    /// <summary>
    ///     Stems that yield no BSI image, in first-seen order: a stem no entry matches, drawn as GAME.EXE's white fill
    ///     (retail: the eight hand keys), and a stem whose entry does not decode, left untextured (no retail entry).
    /// </summary>
    public IReadOnlyList<string> MissingNames => _missing;

    /// <summary>Every stem looked up so far, with the entry and the rule that answered it, in first-seen order.</summary>
    public IReadOnlyList<BattlespireTextureLookup> Lookups => _lookupOrder;

    /// <summary>
    ///     The lookups a LONGER entry name answered (<see cref="BattlespireBsiMatch.Prefix" />), in first-seen order: the
    ///     stems whose image is not <c>STEM.BSI</c> (retail: strut0, presto, keyhol, wwheel, gold, kepent and post).
    /// </summary>
    public IReadOnlyList<BattlespireTextureLookup> PrefixMatches => _prefixMatches;

    public void Dispose()
    {
        _archive?.Dispose();
    }

    /// <summary>Opens <c>BSI.BSA</c> from a GAMEDATA directory; a missing archive yields a resolver that resolves only color planes.</summary>
    public static BattlespireTextureResolver Open(IArchiveOpener archiveOpener, string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(archiveOpener);

        var path = Path.Combine(dataRoot, ArchiveName);
        return new BattlespireTextureResolver(File.Exists(path) ? archiveOpener.Open(path) : null);
    }

    /// <summary>Reassembles the plane key from the (archive, record) pair a sub-mesh carries.</summary>
    public static uint Key(int archive, int record)
    {
        return ((uint)archive << 16) | ((uint)record & 0xFFFF);
    }

    /// <summary>The BSI stem a material names, or null for a color plane or an undecodable key.</summary>
    public static string? NameOf(int archive, int record)
    {
        return BattlespireTextureName.Decode(Key(archive, record));
    }

    /// <summary>
    ///     The canonical lookup path a viewer scene registers the material's pixels under:
    ///     <c>battlespire/bsi/wall35</c> for a named texture (keyed by the plane's stem, whichever entry its lookup takes,
    ///     or the white fill of a stem no entry matches), <c>battlespire/color/7fff</c> for a color plane (its 15-bit
    ///     color), and null for a key that names nothing.
    /// </summary>
    public static string? TexturePathFor(int archive, int record)
    {
        var key = Key(archive, record);
        if (BattlespireTextureName.IsSolidColor(key))
        {
            return string.Create(CultureInfo.InvariantCulture, $"battlespire/color/{(key & 0xFFFF) >> 1:x4}");
        }

        var name = BattlespireTextureName.Decode(key);
        return name is null ? null : "battlespire/bsi/" + name;
    }

    /// <summary>
    ///     How a named key's stem finds its BSI.BSA entry by GAME.EXE's rule (<see cref="BattlespireBsiLookup" />), looked
    ///     up once per stem and kept in <see cref="Lookups" />; null for a color key, a key that decodes to no name, or
    ///     when <c>BSI.BSA</c> was not found.
    /// </summary>
    public BattlespireTextureLookup? Lookup(int archive, int record)
    {
        return Find(Key(archive, record))?.Lookup;
    }

    /// <summary>The material's PNG, named after its BSI stem, or null when it cannot be resolved.</summary>
    public XnGineTexturePng? Resolve(int archive, int record)
    {
        var key = Key(archive, record);
        if (_pngs.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var texture = ResolveDecoded(archive, record);
        XnGineTexturePng? png = null;
        if (texture is not null)
        {
            png = new XnGineTexturePng(
                PngWriter.EncodeRgba(texture.Pixels, texture.Width, texture.Height),
                texture.Width,
                texture.Height,
                MaterialNameFor(key));
        }

        _pngs[key] = png;
        return png;
    }

    /// <summary>The material's RGBA pixels, or null when it cannot be resolved.</summary>
    public DecodedTexture? ResolveDecoded(int archive, int record)
    {
        var key = Key(archive, record);
        if (_decoded.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var texture = BattlespireTextureName.IsSolidColor(key)
            ? SolidTexture(BattlespireTextureName.SolidColor(key))
            : LoadNamed(key);
        _decoded[key] = texture;
        return texture;
    }

    /// <summary>A material name for the GLB: the BSI stem, or <c>color_7fff</c> for a color plane.</summary>
    private static string MaterialNameFor(uint key)
    {
        if (BattlespireTextureName.IsSolidColor(key))
        {
            return string.Create(CultureInfo.InvariantCulture, $"color_{(key & 0xFFFF) >> 1:x4}");
        }

        return BattlespireTextureName.Decode(key) ?? string.Create(CultureInfo.InvariantCulture, $"key_{key:x8}");
    }

    private static DecodedTexture SolidTexture((byte R, byte G, byte B) color)
    {
        var (r, g, b) = color;
        var pixels = new byte[SolidColorTextureSize * SolidColorTextureSize * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = 255;
        }

        return DecodedTexture.FromBaseLevel(pixels, SolidColorTextureSize, SolidColorTextureSize, false);
    }

    /// <summary>
    ///     The lookup of a named key's stem and the index of the entry that answered it (-1 when none did), looked up once
    ///     per stem; null for a color key, an undecodable key, or without the archive.
    /// </summary>
    private (BattlespireTextureLookup Lookup, int Index)? Find(uint key)
    {
        if (_archive is null || BattlespireTextureName.Decode(key) is not { } stem)
        {
            return null;
        }

        if (_lookups.TryGetValue(stem, out var known))
        {
            return known;
        }

        var index = BattlespireBsiLookup.FindFirst(_directory, BattlespireBsiLookup.PatternFor(stem));
        var lookup = index < 0
            ? new BattlespireTextureLookup(stem, null, BattlespireBsiMatch.Unresolved)
            : new BattlespireTextureLookup(stem, _directory[index], BattlespireBsiLookup.Classify(stem, _directory[index]));
        _lookups[stem] = (lookup, index);
        _lookupOrder.Add(lookup);
        if (lookup.Match == BattlespireBsiMatch.Prefix)
        {
            _prefixMatches.Add(lookup);
        }

        return (lookup, index);
    }

    private DecodedTexture? LoadNamed(uint key)
    {
        if (_archive is null || Find(key) is not { } found)
        {
            return null;
        }

        var (lookup, index) = found;
        if (lookup.Match == BattlespireBsiMatch.Unresolved)
        {
            // GAME.EXE draws a stem no entry matches as the solid fill word 0xFFFE (FUN_00073C6C 0x73E0A): white.
            RecordMissing(lookup.Stem);
            return SolidTexture(BattlespireTextureName.FillColor(BattlespireTextureName.UnresolvedFillWord));
        }

        var entryName = _directory[index];
        try
        {
            var bytes = _archive.ReadFile(_fullPaths[index]);
            if (bytes is null)
            {
                RecordMissing(lookup.Stem);
                return null;
            }

            var file = BsiFile.Parse(bytes, entryName);
            var image = file.Images.Count > 0 ? file.Images[0] : null;
            if (image is null || image.Frames.Count == 0 || image.DisplayPalette is not { } palette)
            {
                RecordMissing(lookup.Stem);
                return null;
            }

            return image.Frames[0].ToDecodedTexture(palette);
        }
        catch (InvalidDataException)
        {
            // An image that will not decode leaves its planes untextured rather than failing the mesh.
            RecordMissing(lookup.Stem);
            return null;
        }
    }

    private void RecordMissing(string name)
    {
        if (_missingSet.Add(name))
        {
            _missing.Add(name);
        }
    }
}
