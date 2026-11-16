using System.Globalization;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>One standing facing of an actor, composed over its shadow (<see cref="OblivionMobileActorPicture.Draw" />).</summary>
/// <param name="Facing">The facing, 1 to 4; the body sprite id is the facing (animation 0 adds 0).</param>
/// <param name="BodyLabel">The body's first-frame label as the cut writes it, null when <see cref="Missing" /> is set.</param>
/// <param name="StoredMirrored">Whether the body frame's mirror flag is set.</param>
/// <param name="Rgba">The picture, <see cref="Width" /> x <see cref="Height" /> x 4 bytes, null when <see cref="Missing" /> is set.</param>
/// <param name="Width">The picture's width in pixels.</param>
/// <param name="Height">The picture's height in pixels.</param>
/// <param name="PointX">The actor's point in picture pixels; it may lie outside the picture.</param>
/// <param name="PointY">The actor's point in picture pixels; it may lie outside the picture.</param>
/// <param name="Missing">Why there is no picture ("no sprite N"), or null.</param>
internal sealed record OblivionMobileFacingPicture(
    byte Facing,
    string? BodyLabel,
    bool StoredMirrored,
    byte[]? Rgba,
    int Width,
    int Height,
    int PointX,
    int PointY,
    string? Missing);

/// <summary>An actor's four standing facings and the line that says what they are.</summary>
/// <param name="Atlas">The atlas's file name.</param>
/// <param name="Facings">Always four, in facing order.</param>
/// <param name="ShadowLabel">The shadow's first-frame label, or null when it is not drawn.</param>
/// <param name="Caption">The caption, built here so that the views show it as it is.</param>
internal sealed record OblivionMobileActorPictures(
    string Atlas,
    IReadOnlyList<OblivionMobileFacingPicture> Facings,
    string? ShadowLabel,
    string Caption);

/// <summary>
///     Draws an Oblivion mobile actor standing: the first frame of each of sprites 1 to 4 (facings 1 to 4 of animation 0)
///     over the first frame of sprite 200, the shadow, each frame cut through its own atlas entry
///     (<see cref="OblivionMobileAtlasSprites.CutFirstFrames" />).
///     <para>
///         The rules (Read in the three builds' actor draw; docs/formats/reference/travels-mobile.md, "Oblivion mobile:
///         actor templates"), with the actor's point at (0, 0), B the first frame of sprite f and S the first frame of
///         sprite 200: the shadow's box starts at x = (B.Width &gt;&gt; 1) - (S.Width &gt;&gt; 1) + S.dx (each width halved by
///         itself) and y = 3 - S.Height + S.dy; the body's at x = B.dx and y = B.dy - B.Height. The shadow is drawn
///         first, then the body. A missing sprite id makes the game's draw fail (Read), so a facing without a sprite
///         has no picture, and without sprite 200 no facing has one. A spawned actor faces 2 (Read). The screen
///         directions of the facings are Read from the game's facing comparisons, with screen y growing downward
///         Inferred. That animation 0 is standing is Inferred (no walk target, no target, no attack: Read); the game
///         steps a standing sprite's frames, this draws the first frame only. Where a body pixel is partly transparent
///         it is blended over the shadow by the usual straight-alpha source-over rule in whole numbers (Inferred; no
///         retail sheet was checked for partial alpha).
///     </para>
///     <para>
///         Bounded by construction: a frame's width and height are bytes and its offsets signed bytes, so a picture
///         spans x -255 to 508 and y -383 to 129 around the point at most, 764 x 513 pixels (391,932, about 1.6 MB of
///         RGBA); the five cut frames are at most 255 x 255 each.
///     </para>
/// </summary>
internal static class OblivionMobileActorPicture
{
    /// <summary>The facing a spawned actor has (Read, all three builds).</summary>
    public const byte SpawnFacing = 2;

    /// <summary>The shadow's sprite id (Read).</summary>
    public const byte ShadowSpriteId = 200;

    /// <summary>The shadow's drop below the point in animation 0 (Read; animations 2 and 3 add 3 more, not drawn here).</summary>
    public const int ShadowDrop = 3;

    /// <summary>The standing facings.</summary>
    public const int FacingCount = 4;

    /// <summary>The ids cut for one actor: the four facings, then the shadow.</summary>
    private static readonly byte[] FacingAndShadowIds = [1, 2, 3, 4, ShadowSpriteId];

    /// <summary>The screen direction of facings 1 to 4.</summary>
    private static readonly string[] Directions = ["down-left", "up-right", "down-right", "up-left"];

    /// <summary>The screen direction a facing looks in: down-left, up-right, down-right or up-left.</summary>
    /// <param name="facing">The facing, 1 to 4.</param>
    /// <returns>The direction.</returns>
    public static string Direction(byte facing)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(facing, (byte)1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(facing, (byte)FacingCount);
        return Directions[facing - 1];
    }

    /// <summary>A facing's accessible name: "Facing 2, up-right".</summary>
    /// <param name="facing">The facing, 1 to 4.</param>
    /// <returns>The name.</returns>
    public static string FacingName(byte facing)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Facing {facing}, {Direction(facing)}");
    }

    /// <summary>Draws the four standing facings of an atlas (see the type remarks).</summary>
    /// <param name="atlas">The parsed atlas.</param>
    /// <param name="readResource">The sheet reader, as for <see cref="OblivionMobileAtlasSprites.Cut" />.</param>
    /// <returns>The pictures.</returns>
    /// <exception cref="FileNotFoundException">A needed sheet is not in the source.</exception>
    /// <exception cref="InvalidDataException">A needed sheet is not a PNG.</exception>
    public static OblivionMobileActorPictures Draw(OblivionMobileAtlas atlas, Func<string, byte[]?> readResource)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentNullException.ThrowIfNull(readResource);

        var frames = OblivionMobileAtlasSprites.CutFirstFrames(atlas, FacingAndShadowIds, readResource);
        if (frames[FacingCount] is not { } shadow)
        {
            return NoPicture(atlas.Name, "no sprite 200", string.Create(CultureInfo.InvariantCulture,
                $"No picture: {atlas.Name} has no sprite 200 (the game's draw fails for a missing sprite id)."));
        }

        var facings = new OblivionMobileFacingPicture[FacingCount];
        var mirrored = false;
        var missing = new List<string>();
        for (var index = 0; index < FacingCount; index++)
        {
            var facing = (byte)(index + 1);
            if (frames[index] is not { } body)
            {
                var text = string.Create(CultureInfo.InvariantCulture, $"no sprite {facing}");
                facings[index] = new OblivionMobileFacingPicture(facing, null, false, null, 0, 0, 0, 0, text);
                missing.Add(string.Create(CultureInfo.InvariantCulture, $" No sprite {facing}."));
                continue;
            }

            mirrored |= body.Frame.Mirror;
            facings[index] = Compose(facing, body, shadow);
        }

        var caption = string.Create(CultureInfo.InvariantCulture,
                          $"Standing, facings 1 to 4 ({string.Join(", ", Directions)}); a spawned actor faces {SpawnFacing}. {atlas.Name}.")
                      + (mirrored ? " Mirrored frames placed by an inferred rule." : string.Empty)
                      + string.Concat(missing);
        return new OblivionMobileActorPictures(atlas.Name, facings, shadow.Location.FirstFrameLabel, caption);
    }

    /// <summary>Four facings without a picture and a caption that says why.</summary>
    /// <param name="atlas">The atlas's name.</param>
    /// <param name="caption">The caption.</param>
    /// <returns>The pictures.</returns>
    public static OblivionMobileActorPictures NoPicture(string atlas, string caption)
    {
        return NoPicture(atlas, "no picture", caption);
    }

    /// <summary>
    ///     The top offset of each facing's picture that puts the actor's points on one row: the largest
    ///     <see cref="OblivionMobileFacingPicture.PointY" /> of the drawn facings less the facing's own; 0 for a facing
    ///     without a picture.
    /// </summary>
    /// <param name="facings">The facings.</param>
    /// <returns>One offset per facing, in pixels of the pictures.</returns>
    public static IReadOnlyList<int> TopOffsets(IReadOnlyList<OblivionMobileFacingPicture> facings)
    {
        ArgumentNullException.ThrowIfNull(facings);

        var top = facings.Where(static facing => facing.Rgba is not null)
            .Select(static facing => facing.PointY)
            .DefaultIfEmpty(0)
            .Max();
        var offsets = new int[facings.Count];
        for (var i = 0; i < facings.Count; i++)
        {
            offsets[i] = facings[i].Rgba is null ? 0 : top - facings[i].PointY;
        }

        return offsets;
    }

    private static OblivionMobileActorPictures NoPicture(string atlas, string missing, string caption)
    {
        var facings = new OblivionMobileFacingPicture[FacingCount];
        for (var index = 0; index < FacingCount; index++)
        {
            facings[index] = new OblivionMobileFacingPicture((byte)(index + 1), null, false, null, 0, 0, 0, 0, missing);
        }

        return new OblivionMobileActorPictures(atlas, facings, null, caption);
    }

    /// <summary>One facing: the shadow and then the body on a canvas that holds both boxes (see the type remarks).</summary>
    private static OblivionMobileFacingPicture Compose(byte facing, OblivionMobileFirstFrame body,
        OblivionMobileFirstFrame shadow)
    {
        var bodyFrame = body.Frame;
        var shadowFrame = shadow.Frame;
        var shadowX = (bodyFrame.Width >> 1) - (shadowFrame.Width >> 1) + shadowFrame.OffsetX;
        var shadowY = -shadowFrame.Height + ShadowDrop + shadowFrame.OffsetY;
        var bodyX = (int)bodyFrame.OffsetX;
        var bodyY = -bodyFrame.Height + bodyFrame.OffsetY;

        var minX = Math.Min(bodyX, shadowX);
        var minY = Math.Min(bodyY, shadowY);
        var maxX = Math.Max(bodyX + bodyFrame.Width - 1, shadowX + shadowFrame.Width - 1);
        var maxY = Math.Max(bodyY + bodyFrame.Height - 1, shadowY + shadowFrame.Height - 1);
        var width = maxX - minX + 1;
        var height = maxY - minY + 1;

        var rgba = new byte[width * height * 4];
        Blend(rgba, width, shadow.Texture, shadowX - minX, shadowY - minY);
        Blend(rgba, width, body.Texture, bodyX - minX, bodyY - minY);
        return new OblivionMobileFacingPicture(facing, body.Location.FirstFrameLabel, bodyFrame.Mirror, rgba, width,
            height, -minX, -minY, null);
    }

    /// <summary>
    ///     Draws a frame over the canvas, source-over with straight alpha: an opaque pixel replaces, a transparent one
    ///     leaves what is below.
    /// </summary>
    private static void Blend(byte[] canvas, int canvasWidth, DecodedTexture source, int left, int top)
    {
        var pixels = source.Pixels;
        for (var row = 0; row < source.Height; row++)
        {
            for (var column = 0; column < source.Width; column++)
            {
                var from = (row * source.Width + column) * 4;
                var alpha = pixels[from + 3];
                if (alpha == 0)
                {
                    continue;
                }

                var to = ((top + row) * canvasWidth + left + column) * 4;
                var below = canvas[to + 3];
                if (alpha == 255 || below == 0)
                {
                    Array.Copy(pixels, from, canvas, to, 4);
                    continue;
                }

                var kept = below * (255 - alpha) / 255;
                var outAlpha = alpha + kept;
                for (var channel = 0; channel < 3; channel++)
                {
                    canvas[to + channel] = (byte)((pixels[from + channel] * alpha + canvas[to + channel] * kept) / outAlpha);
                }

                canvas[to + 3] = (byte)outAlpha;
            }
        }
    }
}
