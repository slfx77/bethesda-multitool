using System.Globalization;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Resolves a mesh's (archive, record) texture references from an ARENA2 directory:
///     <c>TEXTURE.nnn</c> record <c>r</c>, first frame, through <c>ART_PAL.COL</c>. One decode serves
///     two consumers: <see cref="Resolve" /> encodes it to PNG for <c>classic block export</c>'s GLB,
///     and <see cref="ResolveDecoded" /> hands the RGBA to the GUI level pane as a generated texture.
///     Archives are parsed once and cached; a missing archive, record or palette yields null so the
///     material stays untextured.
/// </summary>
internal sealed class DaggerfallMeshTextureSource
{
    private readonly Dictionary<int, DaggerfallTextureFile?> _archives = new();
    private readonly Dictionary<(int Archive, int Record), XnGineTexturePng?> _cache = new();
    private readonly Dictionary<(int Archive, int Record), DecodedTexture?> _decoded = new();
    private readonly string _dataRoot;
    private Palette? _palette;
    private bool _paletteResolved;

    public DaggerfallMeshTextureSource(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        _dataRoot = dataRoot;
    }

    /// <summary>The directory the archives and the palette are read from.</summary>
    public string DataRoot => _dataRoot;

    /// <summary>
    ///     True when <c>ART_PAL.COL</c> sits in <see cref="DataRoot" />, so a material CAN resolve. Without
    ///     it every lookup is null, and a consumer that would otherwise show a bare mesh in silence can say
    ///     why instead.
    /// </summary>
    public bool HasPalette => ResolvePalette() is not null;

    /// <summary>
    ///     The canonical lookup path a viewer scene registers the material's pixels under:
    ///     <c>daggerfall/texture/112/3</c>.
    /// </summary>
    public static string TexturePathFor(int archive, int record)
    {
        return string.Create(CultureInfo.InvariantCulture, $"daggerfall/texture/{archive:D3}/{record}");
    }

    /// <summary>The PNG for a texture reference, or null when it cannot be resolved.</summary>
    public XnGineTexturePng? Resolve(int archive, int record)
    {
        if (_cache.TryGetValue((archive, record), out var cached))
        {
            return cached;
        }

        var decoded = Decode(archive, record);
        var png = decoded is null
            ? null
            : new XnGineTexturePng(PngWriter.EncodeRgba(decoded.Pixels, decoded.Width, decoded.Height), decoded.Width,
                decoded.Height);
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

    private DecodedTexture? Decode(int archive, int record)
    {
        var palette = ResolvePalette();
        var file = LoadArchive(archive);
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
        var path = Path.Combine(_dataRoot, "ART_PAL.COL");
        if (File.Exists(path))
        {
            _palette = Palette.LoadDaggerfallCol(File.ReadAllBytes(path));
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
