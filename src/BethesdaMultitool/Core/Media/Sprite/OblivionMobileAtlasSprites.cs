using System.Globalization;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>
///     Cuts an Oblivion mobile <c>.cml</c> atlas into the sprite frames the game draws from it, each frame through its own
///     image entry: the entry's palette pairs recolor the sheet first
///     (<see cref="OblivionMobileAtlasSheet.ApplyPalettePairs" />, the China 2007-9-10 loader's rule), so two listings of
///     one PNG, one with pairs, give two pictures.
///     <para>
///         The rules, as every build's atlas loader and draw routine apply them (Read in the three builds' own code,
///         as a behavior oracle; docs/formats/reference/travels-mobile.md, "Oblivion mobile: atlases as sprite sets"):
///         entries in file order, sprites and frames in
///         stored order; an entry named <c>/4.png</c> loads nothing and gives no frame; an entry with no sprites is one
///         frame, its whole PNG at the PNG's own size; a sprite frame is a box of its stored width and height whose pixel
///         (c, r) is sheet pixel (sx + c, sy + r), or (sx + w - 1 - c, sy + r) when its mirror flag is set (the placement
///         Read; the column mapping Inferred from the MIDP Sprite and Nokia DirectGraphics contracts, not run on a
///         handset), and a box pixel past the sheet's edge stays transparent. The offsets are the stored draw offsets,
///         which the game adds to the position its caller draws at. A sprite or image whose id an earlier one already has
///         is listed, but the game never draws it (its lookup returns the first). Nothing here animates: the loop flag is
///         only described.
///     </para>
/// </summary>
internal static class OblivionMobileAtlasSprites
{
    /// <summary>The one image name the game's atlas loader skips without loading it.</summary>
    private const string SkippedImageName = "/4.png";

    /// <summary>The most pixels of frames one cut emits: 16,777,216 (2 to the 24th; 64 MiB of RGBA).</summary>
    /// <remarks>
    ///     The bound is for a crafted atlas, in which a frame block of a few bytes asks for up to 255 x 255 pixels of RGBA,
    ///     not for a retail one: the largest retail sprite frame is 147 x 82 = 12,054 pixels and no retail atlas cuts more
    ///     than 78 frames (Measured on the three staged builds' JARs with a walker of our own, not with this code), so
    ///     the sprite frames of one retail atlas hold at most 78 x 12,054 = 940,212 pixels, under a seventeenth of the
    ///     bound. A whole-image frame counts its sheet's pixels. The count is taken before a frame's buffer is
    ///     allocated; a sheet's own PNG decode comes before it and is not bounded here.
    /// </remarks>
    internal const int MaximumCutPixels = 1 << 24;

    /// <summary>
    ///     Cuts every frame of <paramref name="atlas" />, in file order.
    /// </summary>
    /// <param name="atlas">The parsed atlas.</param>
    /// <param name="readResource">
    ///     Returns a sheet's bytes by its resource name relative to the JAR root (the stored name, after the atlas prefix
    ///     for a name without a leading <c>/</c>, without its leading <c>/</c>), or null when the source does not hold it.
    ///     Inferred, not Read: that a prefixed name resolves from the JAR root (the MIDP relative-name rule was not
    ///     traced) and that a lookup ignoring case finds what the game finds (JAR resources are case-sensitive); every
    ///     corpus name is rooted and spelled as stored.
    /// </param>
    /// <returns>The frames, the palette source line and the summary line.</returns>
    /// <exception cref="FileNotFoundException">An entry's sheet is not in the source.</exception>
    /// <exception cref="InvalidDataException">
    ///     An entry's sheet is not a PNG. A sheet that is a PNG but fails to decode raises the PNG decoder's own exception,
    ///     whatever its type.
    /// </exception>
    /// <exception cref="NotSupportedException">
    ///     The atlas holds no frame to draw, or its frames would pass <see cref="MaximumCutPixels" /> pixels.
    /// </exception>
    public static OblivionMobileAtlasCut Cut(OblivionMobileAtlas atlas, Func<string, byte[]?> readResource)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentNullException.ThrowIfNull(readResource);

        var sheets = new Dictionary<string, (DecodedTexture Texture, bool Recolored)>(StringComparer.Ordinal);
        var ids = new HashSet<byte>();
        var frames = new List<OblivionMobileCutFrame>();
        var notes = new List<string>();
        var drawnEntries = 0;
        var pairedEntries = 0;
        var shadowed = 0;
        var cutPixels = 0L;
        for (var index = 0; index < atlas.Sheets.Count; index++)
        {
            var entry = atlas.Sheets[index];
            var name = entry.Path.StartsWith('/') ? entry.Path : atlas.Prefix + entry.Path;
            if (string.Equals(name, SkippedImageName, StringComparison.Ordinal))
            {
                notes.Add($"entry {index} ({entry.Path}) skipped, as the game skips it");
                continue;
            }

            drawnEntries++;
            if (entry.Pairs.Count > 0)
            {
                pairedEntries++;
            }

            var (sheet, recolored) = LoadSheet(atlas, index, entry, name, readResource, sheets);
            var source = SheetSource(entry, recolored);
            if (entry.IsWholeImage)
            {
                var id = entry.ImageAttributes.Id is { } stored && stored != 0 ? stored : entry.DefaultId;
                var hidden = !ids.Add(id);
                if (hidden)
                {
                    shadowed++;
                }

                cutPixels = CountPixels(atlas, cutPixels, (long)sheet.Width * sheet.Height);
                frames.Add(new OblivionMobileCutFrame(
                    $"e{index:D2}",
                    sheet,
                    entry.ImageAttributes.OffsetX ?? 0,
                    entry.ImageAttributes.OffsetY ?? 0,
                    source,
                    $"entry {index}, whole image, id {id}{HiddenText(hidden, id)}; {source}"));
                continue;
            }

            for (var ordinal = 0; ordinal < entry.Sprites.Count; ordinal++)
            {
                var sprite = entry.Sprites[ordinal];
                var hidden = !ids.Add(sprite.Id);
                if (hidden)
                {
                    shadowed++;
                }

                for (var number = 0; number < sprite.Frames.Count; number++)
                {
                    var frame = sprite.Frames[number];
                    if (frame.Width == 0 || frame.Height == 0)
                    {
                        continue;
                    }

                    cutPixels = CountPixels(atlas, cutPixels, frame.Width * frame.Height);
                    var detail = $"entry {index}, sprite id {sprite.Id}, frame {number + 1} of {sprite.Frames.Count}"
                                 + LoopText(sprite) + MirrorText(frame) + EdgeText(sheet, frame)
                                 + HiddenText(hidden, sprite.Id) + "; " + source;
                    frames.Add(new OblivionMobileCutFrame(
                        $"e{index:D2}_s{ordinal:D3}_id{sprite.Id:D3}_f{number:D2}",
                        CutFrame(sheet, frame),
                        frame.OffsetX,
                        frame.OffsetY,
                        source,
                        detail));
                }
            }
        }

        if (frames.Count == 0)
        {
            throw new NotSupportedException(
                $"'{atlas.Name}' is an atlas with no frame to draw ({atlas.Sheets.Count} image entr(ies)).");
        }

        if (shadowed > 0)
        {
            notes.Add($"{shadowed} never drawn by the game (an earlier sprite or image has the same id)");
        }

        var head = $"Oblivion mobile atlas: {atlas.Sheets.Count} image entr(ies), {atlas.SpriteCount} sprite(s), "
                   + $"{frames.Count} frame(s) cut";
        var paletteSource = pairedEntries == 0
            ? "embedded (PNG sheets, as stored)"
            : $"embedded (PNG sheets; palette pairs applied to {pairedEntries} of {drawnEntries} entries)";
        return new OblivionMobileAtlasCut(frames, paletteSource, string.Join("; ", notes.Prepend(head)));
    }

    /// <summary>
    ///     The game's sprite lookup (docs/formats/reference/travels-mobile.md, "Oblivion mobile: actor templates"):
    ///     entries in file order, an entry whose resolved name is <c>/4.png</c> skipped as <see cref="Cut" /> skips it, then
    ///     the first sprite whose id matches. A whole-image entry takes the cut's id rule (the stored id unless absent or 0,
    ///     then the entry's default id).
    /// </summary>
    /// <param name="atlas">The parsed atlas.</param>
    /// <param name="id">The sprite id.</param>
    /// <returns>The sprite's place, or null when no entry matches or the first match is a whole-image entry.</returns>
    public static OblivionMobileSpriteLocation? FindSprite(OblivionMobileAtlas atlas, byte id)
    {
        ArgumentNullException.ThrowIfNull(atlas);

        for (var index = 0; index < atlas.Sheets.Count; index++)
        {
            var entry = atlas.Sheets[index];
            var name = entry.Path.StartsWith('/') ? entry.Path : atlas.Prefix + entry.Path;
            if (string.Equals(name, SkippedImageName, StringComparison.Ordinal))
            {
                continue;
            }

            if (entry.IsWholeImage)
            {
                var wholeId = entry.ImageAttributes.Id is { } stored && stored != 0 ? stored : entry.DefaultId;
                if (wholeId == id)
                {
                    return null;
                }

                continue;
            }

            for (var ordinal = 0; ordinal < entry.Sprites.Count; ordinal++)
            {
                if (entry.Sprites[ordinal].Id == id)
                {
                    return new OblivionMobileSpriteLocation(index, ordinal, entry, entry.Sprites[ordinal]);
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     Cuts the FIRST frame of each id in <paramref name="ids" />, in the same order, each through its own entry's
    ///     palette pairs, decoding each sheet once for the whole call. An element is null when
    ///     <see cref="FindSprite" /> gives null or the sprite has no first frame of a nonzero width and height (the cut
    ///     skips such frames). Bounded: one frame per id, each at most 255 x 255 pixels (a frame's width and height are
    ///     bytes); a sheet's own PNG decode is not bounded here.
    /// </summary>
    /// <param name="atlas">The parsed atlas.</param>
    /// <param name="ids">The sprite ids.</param>
    /// <param name="readResource">The sheet reader, as for <see cref="Cut" />.</param>
    /// <returns>One element per id.</returns>
    /// <exception cref="FileNotFoundException">A needed entry's sheet is not in the source.</exception>
    /// <exception cref="InvalidDataException">
    ///     A needed entry's sheet is not a PNG. A sheet that is a PNG but fails to decode raises the PNG decoder's own
    ///     exception.
    /// </exception>
    public static IReadOnlyList<OblivionMobileFirstFrame?> CutFirstFrames(
        OblivionMobileAtlas atlas, IReadOnlyList<byte> ids, Func<string, byte[]?> readResource)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(readResource);

        var sheets = new Dictionary<string, (DecodedTexture Texture, bool Recolored)>(StringComparer.Ordinal);
        var frames = new OblivionMobileFirstFrame?[ids.Count];
        for (var i = 0; i < ids.Count; i++)
        {
            if (FindSprite(atlas, ids[i]) is not { HasFirstFrame: true } location)
            {
                continue;
            }

            var entry = location.Entry;
            var frame = location.Sprite.Frames[0];
            var name = entry.Path.StartsWith('/') ? entry.Path : atlas.Prefix + entry.Path;
            var (sheet, recolored) = LoadSheet(atlas, location.EntryIndex, entry, name, readResource, sheets);
            frames[i] = new OblivionMobileFirstFrame(location, frame, CutFrame(sheet, frame),
                SheetSource(entry, recolored));
        }

        return frames;
    }

    /// <summary>
    ///     Reads and decodes an entry's sheet through the entry's palette pairs once per
    ///     <see cref="OblivionMobileAtlasSheet.ImageKey" /> (never by path alone: one atlas lists a PNG with and without
    ///     pairs), and says whether the pairs changed it.
    /// </summary>
    private static (DecodedTexture Texture, bool Recolored) LoadSheet(
        OblivionMobileAtlas atlas,
        int index,
        OblivionMobileAtlasSheet entry,
        string name,
        Func<string, byte[]?> readResource,
        Dictionary<string, (DecodedTexture Texture, bool Recolored)> sheets)
    {
        if (sheets.TryGetValue(entry.ImageKey, out var cached))
        {
            return cached;
        }

        var bytes = readResource(name.StartsWith('/') ? name[1..] : name)
                    ?? throw new FileNotFoundException(
                        $"'{atlas.Name}' entry {index} names the sheet '{entry.Path}', which is not in this source.",
                        entry.Path);
        if (!PngImageDecoder.HasPngSignature(bytes))
        {
            throw new InvalidDataException(
                $"'{atlas.Name}' entry {index} names the sheet '{entry.Path}', which is not a PNG.");
        }

        var paired = entry.ApplyPalettePairs(bytes);
        var loaded = (PngImageDecoder.Decode(paired), !ReferenceEquals(paired, bytes));
        sheets.Add(entry.ImageKey, loaded);
        return loaded;
    }

    /// <summary>
    ///     Adds one frame's pixels to the cut's running total and refuses a total that would pass
    ///     <see cref="MaximumCutPixels" />.
    /// </summary>
    private static long CountPixels(OblivionMobileAtlas atlas, long total, long framePixels)
    {
        var sum = total + framePixels;
        if (sum > MaximumCutPixels)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{atlas.Name}' cuts more than {MaximumCutPixels:N0} pixels of frames; this view stops there."));
        }

        return sum;
    }

    /// <summary>One frame's box, mirrored as the game mirrors it; a pixel past the sheet's edge stays transparent.</summary>
    private static DecodedTexture CutFrame(DecodedTexture sheet, OblivionMobileFrame frame)
    {
        var width = frame.Width;
        var height = frame.Height;
        var pixels = sheet.Pixels;
        var rgba = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            var sourceY = frame.SourceY + row;
            if (sourceY >= sheet.Height)
            {
                break;
            }

            for (var column = 0; column < width; column++)
            {
                var sourceX = frame.Mirror ? frame.SourceX + width - 1 - column : frame.SourceX + column;
                if (sourceX >= sheet.Width)
                {
                    continue;
                }

                Array.Copy(pixels, (sourceY * sheet.Width + sourceX) * 4, rgba, (row * width + column) * 4, 4);
            }
        }

        return DecodedTexture.FromBaseLevel(rgba, width, height, generateMipChain: false);
    }

    /// <summary>Where a frame's colors come from: the sheet as stored, or through its entry's pairs.</summary>
    private static string SheetSource(OblivionMobileAtlasSheet entry, bool recolored)
    {
        var pairs = entry.Pairs.Count / OblivionMobileAtlas.PairLength;
        if (pairs == 0)
        {
            return $"{entry.Path} as stored";
        }

        return recolored
            ? $"{entry.Path} with {pairs} palette pair(s) applied"
            : $"{entry.Path} as stored: its {pairs} palette pair(s) match no palette entry";
    }

    /// <summary>
    ///     The stored loop flag, said only for a sprite of more than one frame; what it does depends on the routine that
    ///     steps the sprite (actors read it, effects do not), so only the flag is said.
    /// </summary>
    private static string LoopText(OblivionMobileSprite sprite)
    {
        if (sprite.Frames.Count < 2)
        {
            return string.Empty;
        }

        return sprite.Loops ? ", loop flag set" : ", loop flag not set";
    }

    private static string MirrorText(OblivionMobileFrame frame)
    {
        return frame.Mirror ? ", mirrored" : string.Empty;
    }

    private static string EdgeText(DecodedTexture sheet, OblivionMobileFrame frame)
    {
        return frame.SourceX + frame.Width > sheet.Width || frame.SourceY + frame.Height > sheet.Height
            ? ", reaches past the sheet's edge"
            : string.Empty;
    }

    private static string HiddenText(bool hidden, byte id)
    {
        return hidden ? $", never drawn by the game (an earlier sprite or image has id {id})" : string.Empty;
    }
}

/// <summary>An atlas cut into frames (<see cref="OblivionMobileAtlasSprites.Cut" />).</summary>
/// <param name="Frames">The frames in file order.</param>
/// <param name="PaletteSource">The line the sprite pipeline reports as the palette source.</param>
/// <param name="Summary">The line <c>sprite info</c> prints above its table.</param>
internal sealed record OblivionMobileAtlasCut(
    IReadOnlyList<OblivionMobileCutFrame> Frames,
    string PaletteSource,
    string Summary);

/// <summary>One cut frame.</summary>
/// <param name="Label">The file-name label: <c>eKK</c>, or <c>eKK_sSSS_idIII_fFF</c>.</param>
/// <param name="Texture">The frame's RGBA.</param>
/// <param name="OffsetX">The stored draw offset x.</param>
/// <param name="OffsetY">The stored draw offset y.</param>
/// <param name="PaletteSource">The sheet and whether its entry's pairs recolored it.</param>
/// <param name="Detail">The <c>sprite info</c> detail column.</param>
internal sealed record OblivionMobileCutFrame(
    string Label,
    DecodedTexture Texture,
    int OffsetX,
    int OffsetY,
    string PaletteSource,
    string Detail);

/// <summary>Where a sprite sits in an atlas (<see cref="OblivionMobileAtlasSprites.FindSprite" />).</summary>
/// <param name="EntryIndex">The image entry's index, in file order.</param>
/// <param name="Ordinal">The sprite's ordinal in its entry.</param>
/// <param name="Entry">The entry.</param>
/// <param name="Sprite">The sprite.</param>
internal sealed record OblivionMobileSpriteLocation(
    int EntryIndex,
    int Ordinal,
    OblivionMobileAtlasSheet Entry,
    OblivionMobileSprite Sprite)
{
    /// <summary>The label <see cref="OblivionMobileAtlasSprites.Cut" /> gives this sprite's first frame: <c>eKK_sSSS_idIII_f00</c>.</summary>
    public string FirstFrameLabel =>
        string.Create(CultureInfo.InvariantCulture, $"e{EntryIndex:D2}_s{Ordinal:D3}_id{Sprite.Id:D3}_f00");

    /// <summary>Whether the sprite has a first frame of a nonzero width and height, which the cut gives a frame.</summary>
    public bool HasFirstFrame => Sprite.Frames.Count > 0 && Sprite.Frames[0].Width > 0 && Sprite.Frames[0].Height > 0;
}

/// <summary>A sprite's first frame, cut (<see cref="OblivionMobileAtlasSprites.CutFirstFrames" />).</summary>
/// <param name="Location">Where the sprite sits.</param>
/// <param name="Frame">The stored frame.</param>
/// <param name="Texture">Its RGBA, mirrored as the game mirrors it.</param>
/// <param name="PaletteSource">The sheet and whether its entry's pairs recolored it.</param>
internal sealed record OblivionMobileFirstFrame(
    OblivionMobileSpriteLocation Location,
    OblivionMobileFrame Frame,
    DecodedTexture Texture,
    string PaletteSource);
