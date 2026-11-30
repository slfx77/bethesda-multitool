using System.Globalization;
using BethesdaMultitool.Core.Actors.Preview;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Media.Sprite;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     A Fallout or Fallout 2 critter for the actor view: one clip per animation file its install holds
///     (<see cref="FalloutCritterClipCatalog" />), its weapon codes as variants, the six FRM directions in the game's
///     order (0 north-east, clockwise), opening on the unarmed stand facing south-east, the view in which a critter faces
///     the viewer (<see cref="FalloutArtId.SouthEast" />). Frames decode through the critter mount the portraits use
///     (<see cref="FalloutCritterPictures" />, COLOR.PAL with index 0 transparent) and play at each file's stored rate as
///     the game waits it (<see cref="SpriteAnimation.FalloutRate" />). Nothing is mirrored: every direction is stored.
/// </summary>
internal sealed class FalloutCritterSpriteSource : IActorSpriteSource
{
    private static readonly ActorSpriteDirection[] Directions =
    [
        new("ne", "North-east"),
        new("e", "East"),
        new("se", "South-east"),
        new("sw", "South-west"),
        new("w", "West"),
        new("nw", "North-west")
    ];

    private static readonly string[] Notes =
    [
        "Six directions, clockwise from north-east, as the game stores them; the view opens facing south-east.",
        "Each animation plays at its file's stored rate as the game waits it; frames are bottom-centered (ours).",
        "Animation names follow the community format documentation; the letters are the game's file names."
    ];

    private readonly FalloutCritterPictures _pictures;
    private readonly IReadOnlyList<FalloutCritterClip> _clips;

    private FalloutCritterSpriteSource(FalloutCritterPictures pictures, IReadOnlyList<FalloutCritterClip> clips,
        ActorSpriteCatalog catalog)
    {
        _pictures = pictures;
        _clips = clips;
        Catalog = catalog;
    }

    /// <inheritdoc />
    public ActorSpriteCatalog Catalog { get; }

    /// <summary>Lists a critter's animations through the tab's critter mount.</summary>
    /// <param name="pictures">The install's critter reader; the source borrows it and never disposes it.</param>
    /// <param name="key">The critter's art id as its picture key.</param>
    /// <param name="cancellationToken">Handed to the listing.</param>
    /// <returns>The source; an empty catalog when the install holds no art for the critter.</returns>
    internal static FalloutCritterSpriteSource Open(FalloutCritterPictures pictures, string key,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        var clips = pictures.ReadClips(key, cancellationToken);
        if (clips.Count == 0)
        {
            return new FalloutCritterSpriteSource(pictures, clips,
                ActorSpriteCatalog.Empty($"The install holds no critter art for {key}."));
        }

        var weapons = clips.Select(static clip => clip.Weapon).Distinct().Order().ToArray();
        var entries = clips.Select(clip => new ActorSpriteClipEntry(
                string.Create(CultureInfo.InvariantCulture, $"{clip.First}{clip.Second}"),
                FalloutCritterAnimationNames.Label(clip.Animation, clip.First, clip.Second),
                clip.Files.First(static file => file is not null)!.ToUpperInvariant(),
                Array.IndexOf(weapons, clip.Weapon)))
            .ToArray();
        var standing = clips.ToList().FindIndex(static clip => clip is { Animation: 0, Weapon: 0 });
        var variants = weapons.Select(FalloutCritterAnimationNames.Weapon).ToArray();
        var catalog = new ActorSpriteCatalog(entries, Directions, variants, variants.Length > 1 ? "Weapon" : null,
            standing >= 0 ? standing : 0, FalloutArtId.SouthEast, Notes);
        return new FalloutCritterSpriteSource(pictures, clips, catalog);
    }

    /// <inheritdoc />
    public ActorSpriteClip LoadClip(int clip, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(clip);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(clip, _clips.Count);
        var source = _clips[clip];
        var (palette, sprites) = _pictures.ReadSprites(source.ArtIds.OfType<uint>(), cancellationToken);
        var runs = new ActorSpriteRun?[Directions.Length];
        int? actionFrame = null;
        long bytes = 0;
        for (var direction = 0; direction < runs.Length; direction++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (source.ArtIds[direction] is not { } id || sprites[id] is not { } sprite ||
                direction >= sprite.Directions.Count)
            {
                continue;
            }

            var frames = new ActorSpriteFrame[sprite.Directions[direction].Frames.Count];
            for (var index = 0; index < frames.Length; index++)
            {
                var bitmap = sprite.Directions[direction].Frames[index].Bitmap;
                if (bitmap.Width == 0 || bitmap.Height == 0)
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"{Path.GetFileName(sprite.Name)} direction {direction} frame {index} is empty."));
                }

                if ((long)bitmap.Width * bitmap.Height > AssetImagePreviewSource.MaximumFramePixels)
                {
                    throw new InvalidDataException($"{Path.GetFileName(sprite.Name)} exceeds the picture preview limit.");
                }

                frames[index] = ActorSpriteFrame.From(bitmap.ToDecodedTexture(palette));
                bytes += frames[index].ByteCount;
            }

            if (bytes > ActorSpriteCanvas.MaximumClipBytes)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{Catalog.Clips[clip].Detail} needs more than {ActorSpriteCanvas.MaximumClipBytes:N0} bytes."));
            }

            actionFrame ??= sprite.ActionFrame;
            runs[direction] = new ActorSpriteRun(frames, SpriteAnimation.FalloutRate(sprite.FramesPerSecond), false,
                Path.GetFileName(sprite.Name).ToUpperInvariant());
        }

        if (runs.All(static run => run is null))
        {
            throw new InvalidDataException($"No readable sprite for {Catalog.Clips[clip].Detail}.");
        }

        return new ActorSpriteClip(Catalog.Clips[clip], runs, actionFrame);
    }
}
