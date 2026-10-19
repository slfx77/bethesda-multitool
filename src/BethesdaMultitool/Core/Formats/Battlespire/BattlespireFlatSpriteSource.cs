using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     Resolves a <c>FLAT</c>'s <c>FILN</c> sprite name to a decoded PNG out of <c>BSI.BSA</c>, and
///     hands out the record index a <see cref="Bs6FlatBillboard" /> is keyed by.
///     <para>
///         ⚑ This is what makes flats renderable without the undecoded mesh-texture mapping: a flat
///         NAMES its sprite, so it needs no numeric texture reference at all. 27 of the 28 distinct
///         retail names resolve, covering 2,272 of 2,319 references (2026-09-06). Only the 18 FILNs of
///         the 90 FLADs GAME.EXE draws are asked for since 2026-10-07; the rest are markers
///         (<see cref="Bs6FlatRules" />).
///     </para>
///     <para>
///         ⚠ Names arrive WITHOUT an extension (<c>monster1</c>, <c>flmw00</c>) while the archive
///         stores <c>MONSTER1.BSI</c>, so the lookup appends the extension and is case-insensitive.
///         GAME.EXE keys a name by its first six characters and loads the first entry matching
///         <c>key*.BSI</c>, which for every FLAD it draws is this same entry (<see cref="Bs6FlatRules" />).
///     </para>
///     <para>
///         The image bound is the entry's LAST (<see cref="Bs6FlatRules.BoundImage" />; the only one on
///         every retail flat sprite), and its BHDR +22 sizes the billboard (<see cref="SizeOf" />).
///     </para>
///     <para>
///         Rendered through the image's display palette (<see cref="BsiImage.DisplayPalette" />, decided by
///         <see cref="BsiDisplayPalette" />): the <c>HICL</c>, as GAME.EXE draws a FLAT at full light (its <c>HTBL</c>
///         row 31 is <c>HICL &gt;&gt; 1</c>). ⛔ Until 2026-10-08 this drew the <c>CMAP</c>, which holds the HICL's
///         colours in another order and which GAME.EXE never reads, so every flat was a permutation of its picture.
///     </para>
/// </summary>
internal sealed class BattlespireFlatSpriteSource : IDisposable
{
    private readonly ArchiveHandle? _archive;
    private readonly List<string> _byRecord = [];
    private readonly Dictionary<string, string> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BsiImage?> _images = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, XnGineTexturePng?> _pngs = [];
    private readonly Dictionary<string, int> _records = new(StringComparer.OrdinalIgnoreCase);

    private BattlespireFlatSpriteSource(ArchiveHandle? archive)
    {
        _archive = archive;
        if (archive is null)
        {
            return;
        }

        foreach (var entry in archive.ListFiles())
        {
            _entries[entry.Name] = entry.FullPath;
        }
    }

    /// <summary>Sprite names registered so far, in record order.</summary>
    public IReadOnlyList<string> RegisteredNames => _byRecord;

    public void Dispose()
    {
        _archive?.Dispose();
    }

    /// <summary>Opens <c>BSI.BSA</c> from a GAMEDATA directory; a missing archive yields a source that resolves nothing.</summary>
    public static BattlespireFlatSpriteSource Open(IArchiveOpener archiveOpener, string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(archiveOpener);

        var path = Path.Combine(dataRoot, "BSI.BSA");
        return new BattlespireFlatSpriteSource(File.Exists(path) ? archiveOpener.Open(path) : null);
    }

    /// <summary>The record index for a sprite name, assigning one on first use.</summary>
    public int Register(string spriteName)
    {
        ArgumentNullException.ThrowIfNull(spriteName);

        if (_records.TryGetValue(spriteName, out var existing))
        {
            return existing;
        }

        var record = _byRecord.Count;
        _records[spriteName] = record;
        _byRecord.Add(spriteName);
        return record;
    }

    /// <summary>
    ///     The bound image's pixel size and BHDR +22 draw scale, or null when the archive has no such image or its draw
    ///     scale is not positive (GAME.EXE would draw it zero-sized or turned a half turn; no retail flat sprite is either).
    /// </summary>
    public Bs6FlatSpriteSize? SizeOf(string spriteName)
    {
        var image = LoadImage(spriteName);
        return image is null || image.DrawScale <= 0
            ? null
            : new Bs6FlatSpriteSize(image.Width, image.Height, image.DrawScale);
    }

    /// <summary>The PNG for a registered flat material, or null when it cannot be resolved.</summary>
    public XnGineTexturePng? Resolve(int archive, int record)
    {
        if (archive != Bs6FlatBillboard.FlatTextureArchive || record < 0 || record >= _byRecord.Count)
        {
            return null;
        }

        if (_pngs.TryGetValue(record, out var cached))
        {
            return cached;
        }

        var png = Decode(_byRecord[record]);
        _pngs[record] = png;
        return png;
    }

    /// <summary>The RGBA pixels for a registered flat material, for a viewer that takes generated textures.</summary>
    public DecodedTexture? ResolveDecoded(int archive, int record)
    {
        if (archive != Bs6FlatBillboard.FlatTextureArchive || record < 0 || record >= _byRecord.Count)
        {
            return null;
        }

        var image = LoadImage(_byRecord[record]);
        return image is null || image.Frames.Count == 0 || image.DisplayPalette is not { } palette
            ? null
            : image.Frames[0].ToDecodedTexture(palette);
    }

    /// <summary>The lookup path a viewer scene registers a registered flat's pixels under, or null for an unknown record.</summary>
    public string? TexturePathFor(int record)
    {
        return record < 0 || record >= _byRecord.Count ? null : "battlespire/flat/" + _byRecord[record].ToLowerInvariant();
    }

    private XnGineTexturePng? Decode(string spriteName)
    {
        var image = LoadImage(spriteName);
        if (image is null || image.Frames.Count == 0 || image.DisplayPalette is not { } palette)
        {
            return null;
        }

        var decoded = image.Frames[0].ToDecodedTexture(palette);
        return new XnGineTexturePng(
            PngWriter.EncodeRgba(decoded.Pixels, decoded.Width, decoded.Height), decoded.Width, decoded.Height,
            spriteName.ToLowerInvariant());
    }

    private BsiImage? LoadImage(string spriteName)
    {
        if (_images.TryGetValue(spriteName, out var cached))
        {
            return cached;
        }

        BsiImage? image = null;
        if (_archive is not null && _entries.TryGetValue(spriteName + ".BSI", out var fullPath))
        {
            try
            {
                var bytes = _archive.ReadFile(fullPath);
                if (bytes is not null)
                {
                    var file = BsiFile.Parse(bytes, spriteName);
                    image = file.Images.Count > 0 ? file.Images[Bs6FlatRules.BoundImage(file.Images.Count)] : null;
                }
            }
            catch (InvalidDataException)
            {
                // A sprite that will not decode leaves its flat untextured rather than failing the level.
                image = null;
            }
        }

        _images[spriteName] = image;
        return image;
    }
}
