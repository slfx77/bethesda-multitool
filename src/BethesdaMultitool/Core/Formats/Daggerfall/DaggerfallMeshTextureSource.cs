using System.Globalization;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Resolves a mesh's (archive, record) texture references from an ARENA2 directory:
///     <c>TEXTURE.nnn</c> record <c>r</c>, first frame, through <c>ART_PAL.COL</c>, or through <c>PAL.RAW</c> when the
///     directory holds no ART_PAL.COL (<see cref="DaggerfallTexturePalette" />: the 1995 demos). One decode serves
///     two consumers: <see cref="Resolve" /> encodes it to PNG for <c>classic block export</c>'s GLB,
///     and <see cref="ResolveDecoded" /> hands the RGBA to the GUI level pane as a generated texture.
///     Archives are parsed once and cached; a missing archive, record or palette yields null so the
///     material stays untextured.
/// </summary>
/// <remarks>
///     <para>
///         Given a context (<see cref="Variants" />, B5), a reference draws the TEXTURE set FALL.EXE's sub_145CD picks for
///         it in that context, the rule the scene readers apply too (<see cref="DaggerfallTextureVariants" />); without one
///         (a mesh read alone) every reference draws its stored set.
///     </para>
///     <para>
///         Palette (DF1995-TEXTURES): ART_PAL.COL when the directory holds one, read as before (a malformed one throws
///         <see cref="InvalidDataException" /> as it always did); otherwise PAL.RAW through
///         <see cref="DaggerfallPalRaw.Parse" /> (6-bit, promoted by bit replication), and a PAL.RAW that does not read
///         leaves the source without a palette, its reason in <see cref="PaletteRefusal" />. <see cref="PaletteFile" />
///         names the file used, so a consumer can say which. PAL.PAL is never read.
///     </para>
/// </remarks>
internal sealed class DaggerfallMeshTextureSource
{
    private readonly Dictionary<int, DaggerfallTextureFile?> _archives = new();
    private readonly Dictionary<(int Archive, int Record), XnGineTexturePng?> _cache = new();
    private readonly Dictionary<(int Archive, int Record), DecodedTexture?> _decoded = new();
    private readonly string _dataRoot;
    private Palette? _palette;
    private string? _paletteFile;
    private string? _paletteRefusal;
    private bool _paletteResolved;

    /// <summary>Creates the source over a data directory.</summary>
    /// <param name="dataRoot">The directory TEXTURE.nnn and ART_PAL.COL (else PAL.RAW) are read from.</param>
    /// <param name="variants">The context the references are drawn in, or null to keep every stored set.</param>
    public DaggerfallMeshTextureSource(string dataRoot, DaggerfallTextureVariants? variants = null)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        _dataRoot = dataRoot;
        Variants = variants;
    }

    /// <summary>The directory the archives and the palette are read from.</summary>
    public string DataRoot => _dataRoot;

    /// <summary>The context the references are drawn in (B5), or null.</summary>
    public DaggerfallTextureVariants? Variants { get; }

    /// <summary>
    ///     True when <c>ART_PAL.COL</c>, or else a readable <c>PAL.RAW</c>, sits in <see cref="DataRoot" />, so a
    ///     material CAN resolve. Without either every lookup is null, and a consumer that would otherwise show a bare mesh
    ///     in silence can say why instead.
    /// </summary>
    public bool HasPalette => ResolvePalette() is not null;

    /// <summary>
    ///     The file the palette was read from (<see cref="DaggerfallTexturePalette.ColFileName" /> or, in a directory
    ///     holding no ART_PAL.COL, <see cref="DaggerfallTexturePalette.RawFileName" />), or null when there is none.
    /// </summary>
    public string? PaletteFile
    {
        get
        {
            _ = ResolvePalette();
            return _paletteFile;
        }
    }

    /// <summary>
    ///     Why the directory's PAL.RAW, asked for because no ART_PAL.COL is there, does not read (not 768 bytes, or a
    ///     component above 63), or null when it was not asked for or read.
    /// </summary>
    public string? PaletteRefusal
    {
        get
        {
            _ = ResolvePalette();
            return _paletteRefusal;
        }
    }

    /// <summary>
    ///     The canonical lookup path a viewer scene registers the material's pixels under:
    ///     <c>daggerfall/texture/112/3</c>.
    /// </summary>
    public static string TexturePathFor(int archive, int record)
    {
        return string.Create(CultureInfo.InvariantCulture, $"daggerfall/texture/{archive:D3}/{record}");
    }

    /// <summary>
    ///     The PNG for a texture reference, or null when it cannot be resolved. A reference the context draws from another
    ///     set (B5) carries that set's name (<c>TEXTURE.312#0</c>), which names the GLB material, so the material names the
    ///     pixels it holds; a reference drawn from its stored set carries none and is named by the mesh.
    /// </summary>
    public XnGineTexturePng? Resolve(int archive, int record)
    {
        if (_cache.TryGetValue((archive, record), out var cached))
        {
            return cached;
        }

        var decoded = Decode(archive, record);
        var drawn = DrawnArchive(archive, record);
        var drawnName = drawn == archive
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{drawn:D3}#{record}");
        var png = decoded is null
            ? null
            : new XnGineTexturePng(PngWriter.EncodeRgba(decoded.Pixels, decoded.Width, decoded.Height), decoded.Width,
                decoded.Height, drawnName);
        _cache[(archive, record)] = png;
        return png;
    }

    /// <summary>
    ///     The RGBA pixels for a texture reference, or null when it cannot be resolved: the record, frame
    ///     and palette <see cref="Resolve" /> encodes, for a viewer scene that registers generated textures
    ///     rather than reading PNGs. Cached apart from the PNGs, so an export holds no RGBA copies.
    /// </summary>
    public DecodedTexture? ResolveDecoded(int archive, int record)
    {
        if (_decoded.TryGetValue((archive, record), out var cached))
        {
            return cached;
        }

        var texture = Decode(archive, record);
        _decoded[(archive, record)] = texture;
        return texture;
    }

    /// <summary>The TEXTURE set a reference is drawn from: the stored set, or the one the context picks (B5).</summary>
    public int DrawnArchive(int archive, int record)
    {
        return Variants?.Archive(archive, record) ?? archive;
    }

    private DecodedTexture? Decode(int archive, int record)
    {
        var palette = ResolvePalette();
        var file = LoadArchive(DrawnArchive(archive, record));
        if (palette is null || file is null)
        {
            return null;
        }

        var textureRecord = file.Records.FirstOrDefault(r => r.Index == record);
        if (textureRecord is null || textureRecord.Frames.Count == 0)
        {
            return null;
        }

        return textureRecord.Frames[0].ToDecodedTexture(palette);
    }

    private Palette? ResolvePalette()
    {
        if (_paletteResolved)
        {
            return _palette;
        }

        _paletteResolved = true;
        var path = Path.Combine(_dataRoot, DaggerfallTexturePalette.ColFileName);
        if (File.Exists(path))
        {
            _palette = Palette.LoadDaggerfallCol(File.ReadAllBytes(path));
            _paletteFile = DaggerfallTexturePalette.ColFileName;
            return _palette;
        }

        // DF1995-TEXTURES: no ART_PAL.COL (the 1995 demos), so the palette FALL.EXE loads into the VGA DAC.
        var raw = Path.Combine(_dataRoot, DaggerfallTexturePalette.RawFileName);
        if (File.Exists(raw))
        {
            try
            {
                _palette = DaggerfallPalRaw.Parse(File.ReadAllBytes(raw));
                _paletteFile = DaggerfallTexturePalette.RawFileName;
            }
            catch (InvalidDataException refusal)
            {
                _paletteRefusal = refusal.Message;
            }
        }

        return _palette;
    }

    private DaggerfallTextureFile? LoadArchive(int archive)
    {
        if (_archives.TryGetValue(archive, out var cached))
        {
            return cached;
        }

        var name = "TEXTURE." + archive.ToString("D3", CultureInfo.InvariantCulture);
        var path = Path.Combine(_dataRoot, name);
        DaggerfallTextureFile? file = null;
        if (File.Exists(path) && !DaggerfallTextureFile.IsUnsupported(name))
        {
            try
            {
                file = DaggerfallTextureFile.Parse(File.ReadAllBytes(path), name);
            }
            catch (InvalidDataException)
            {
                file = null;
            }
        }

        _archives[archive] = file;
        return file;
    }
}
