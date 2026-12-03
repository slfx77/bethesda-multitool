using System.Globalization;
using BethesdaMultitool.Core.Actors.Preview;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     A Daggerfall creature for the actor view: its TEXTURE.nnn archive decoded once through the shared sprite pipeline
///     (<see cref="SpriteRenderPipeline.DecodeBytes" />, the route Explore &gt; Assets and <c>sprite render</c> take: the
///     install's ART_PAL.COL or PAL.RAW, index 0 see-through because FALL.EXE draws a creature as a flat, each record playing its
///     stored frame period on the game's timer), its records grouped into clips of five views
///     (<see cref="DaggerfallCreatureRecordGroups" />, inferred, said so in the notes). No view is mirrored until the
///     game's monster draw is read.
/// </summary>
internal sealed class DaggerfallCreatureSpriteSource : IActorSpriteSource
{
    /// <summary>The most a palette file the decode asks for may hold.</summary>
    private const long PaletteBound = 64 * 1024;

    private static readonly ActorSpriteDirection[] Views =
    [
        new("view1", "View 1"),
        new("view2", "View 2"),
        new("view3", "View 3"),
        new("view4", "View 4"),
        new("view5", "View 5")
    ];

    private static readonly string[] Notes =
    [
        "Records are shown in runs of five, each run's records as its views; the grouping is inferred from the record " +
        "counts, not read from FALL.EXE.",
        "FALL.EXE also draws a moving creature's other views mirrored; which records, and what each run animates, are " +
        "not read, so no view here is mirrored.",
        "Each record plays its stored frame period on the game's timer; frames are bottom-centered (ours)."
    ];

    private readonly IReadOnlyList<DaggerfallCreatureRecordGroup> _groups;
    private readonly IReadOnlyDictionary<int, ActorSpriteRun> _records;

    private DaggerfallCreatureSpriteSource(IReadOnlyList<DaggerfallCreatureRecordGroup> groups,
        IReadOnlyDictionary<int, ActorSpriteRun> records, ActorSpriteCatalog catalog)
    {
        _groups = groups;
        _records = records;
        Catalog = catalog;
    }

    /// <inheritdoc />
    public ActorSpriteCatalog Catalog { get; }

    /// <summary>Reads and decodes a creature's archive.</summary>
    /// <param name="installRoot">The install root or its ARENA2 folder.</param>
    /// <param name="key">The creature's archive name (TEXTURE.255).</param>
    /// <param name="cancellationToken">Checked before and after the decode.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentException">The key is not a creature archive.</exception>
    /// <exception cref="FileNotFoundException">The archive is not installed.</exception>
    /// <exception cref="InvalidDataException">The archive exceeds its bound or does not decode.</exception>
    internal static DaggerfallCreatureSpriteSource Open(string installRoot, string key,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentNullException.ThrowIfNull(key);
        if (!DaggerfallCreatureActors.IsCreatureArchive(key))
        {
            throw new ArgumentException("Expected a Daggerfall creature texture archive.", nameof(key));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var install = DaggerfallWorldInstall.LocateActorData(installRoot);
        var bytes = DaggerfallCreatureActors.ReadFile(install, key, DaggerfallSceneMemory.TextureFileBound);
        var recordCount = DaggerfallTextureFile.ReadSetHeader(bytes, key).RecordCount;
        var decoded = SpriteRenderPipeline.DecodeBytes(bytes, key,
            name => DaggerfallCreatureActors.TryReadFile(install, name, PaletteBound),
            ClassicSpriteGame.Daggerfall, ClassicSpriteGame.Daggerfall, isDaggerfall1995Demo: () => !install.HasMaps);
        cancellationToken.ThrowIfCancellationRequested();
        var records = Runs(decoded, key);
        var groups = DaggerfallCreatureRecordGroups.For(recordCount)
            .Where(group => Enumerable.Range(group.FirstRecord, group.RecordCount).Any(records.ContainsKey))
            .ToArray();
        if (groups.Length == 0)
        {
            return new DaggerfallCreatureSpriteSource(groups, records,
                ActorSpriteCatalog.Empty($"{key} holds no record with a picture."));
        }

        var entries = groups.Select(group => new ActorSpriteClipEntry(
                string.Create(CultureInfo.InvariantCulture, $"records-{group.FirstRecord:D2}"),
                group.RecordCount == 1
                    ? string.Create(CultureInfo.InvariantCulture, $"Record {group.FirstRecord}")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"Records {group.FirstRecord} to {group.FirstRecord + group.RecordCount - 1}"),
                key, 0))
            .ToArray();
        var catalog = new ActorSpriteCatalog(entries, Views, ["All"], null, 0, 0,
            decoded.SpectralNote is { } note ? [.. Notes, note] : Notes);
        return new DaggerfallCreatureSpriteSource(groups, records, catalog);
    }

    /// <inheritdoc />
    public ActorSpriteClip LoadClip(int clip, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(clip);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(clip, _groups.Count);
        cancellationToken.ThrowIfCancellationRequested();
        var group = _groups[clip];
        var runs = new ActorSpriteRun?[Views.Length];
        for (var view = 0; view < group.RecordCount; view++)
        {
            runs[view] = _records.GetValueOrDefault(group.FirstRecord + view);
        }

        var clipEntry = Catalog.Clips[clip];
        var loaded = new ActorSpriteClip(clipEntry, runs, null);
        if (loaded.ByteCount > ActorSpriteCanvas.MaximumClipBytes)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{clipEntry.Label} of {clipEntry.Detail} needs over {ActorSpriteCanvas.MaximumClipBytes:N0} bytes."));
        }

        return loaded;
    }

    /// <summary>
    ///     One run per record that decoded to frames: each sequence of the decode's animation (one per record, its own
    ///     rate); a decode with no animation (every record a single frame) takes each frame's record from the label the
    ///     pipeline gives it (<c>rNN</c>, its record-major flattening).
    /// </summary>
    private static Dictionary<int, ActorSpriteRun> Runs(SpriteRenderPipeline.DecodedFrames decoded, string key)
    {
        var runs = new Dictionary<int, ActorSpriteRun>();
        if (decoded.Animation is { } animation)
        {
            for (var sequence = 0; sequence < animation.Sequences.Count; sequence++)
            {
                var stored = animation.Sequences[sequence];
                if (stored.Key.Kind != SpriteSequenceKind.Record || stored.Frames.Count == 0)
                {
                    continue;
                }

                var frames = stored.Frames.Select(index => ActorSpriteFrame.From(decoded.Frames[index].Texture)).ToArray();
                runs[stored.Key.Index] = new ActorSpriteRun(frames, animation.RateOf(sequence), false,
                    RecordSource(key, stored.Key.Index));
            }

            return runs;
        }

        foreach (var frame in decoded.Frames)
        {
            if (RecordOfLabel(frame.Label) is { } record)
            {
                runs.TryAdd(record, new ActorSpriteRun([ActorSpriteFrame.From(frame.Texture)],
                    SpriteAnimation.OursUnread, false, RecordSource(key, record)));
            }
        }

        return runs;
    }

    private static string RecordSource(string key, int record) =>
        string.Create(CultureInfo.InvariantCulture, $"{key.ToUpperInvariant()} record {record}");

    /// <summary>The record of a pipeline label <c>rNN</c> or <c>rNN_fMM</c>, or null.</summary>
    internal static int? RecordOfLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (label.Length < 2 || label[0] != 'r')
        {
            return null;
        }

        var end = label.IndexOf('_', StringComparison.Ordinal);
        var digits = label.AsSpan(1, (end < 0 ? label.Length : end) - 1);
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var record) ? record : null;
    }
}
