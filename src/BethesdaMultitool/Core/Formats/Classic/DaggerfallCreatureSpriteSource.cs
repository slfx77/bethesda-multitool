using System.Globalization;
using BethesdaMultitool.Core.Actors.Preview;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     A Daggerfall creature for the actor view: its TEXTURE.nnn archive decoded once through the shared sprite
///     pipeline (<see cref="SpriteRenderPipeline.DecodeBytes" />, the route Explore &gt; Assets and
///     <c>sprite render</c> take: the install's ART_PAL.COL or PAL.RAW, index 0 see-through because FALL.EXE draws a
///     creature as a flat, each record playing its stored frame period on the game's timer).
///     <para>
///         Where MONSTER.BSA holds the creature's script (<see cref="DaggerfallMonsterScript" />: every install but
///         the 1995 demos), each clip is one way a state of that script plays, named by what the game asks of the
///         state, and drawn in the game's eight directions: record base + view for views 0 to 4 (facing you, then
///         turned toward the viewer's left in 45-degree steps), and views 5 to 7 as records base + 3, + 2 and + 1 with
///         u reversed, as FALL.EXE draws them (0x17B62F and the draw's bit 0x20). The Daedra Seducer's transformed
///         states draw view 0 only, as FALL.EXE forces it once she has transformed. A path that spans two record bases
///         (her transformation) is two clips, one per record, since each record keeps its own frame period.
///     </para>
///     <para>
///         Elsewhere the records are grouped in clips of five views (<see cref="DaggerfallCreatureRecordGroups" />,
///         inferred, said so in the notes) and no view is mirrored.
///     </para>
/// </summary>
internal sealed class DaggerfallCreatureSpriteSource : IActorSpriteSource
{
    /// <summary>The most a palette file the decode asks for may hold.</summary>
    private const long PaletteBound = 64 * 1024;

    /// <summary>The most MONSTER.BSA may hold (the retail archive holds 27,136 bytes).</summary>
    private const long MonsterArchiveBound = 1024 * 1024;

    /// <summary>A creature's archive is TEXTURE.255 + its id, and its script is ASCR + that id.</summary>
    private const int FirstCreatureArchive = 255;

    /// <summary>The views FALL.EXE draws from stored records; views 5 to 7 reuse 3, 2 and 1 mirrored.</summary>
    private const int StoredViews = 5;

    /// <summary>The Daedra Seducer's script, whose transformed states draw view 0 only (0x62855).</summary>
    private const int SeducerScript = 29;

    private static readonly ActorSpriteDirection[] RunViews =
    [
        new("view1", "View 1"),
        new("view2", "View 2"),
        new("view3", "View 3"),
        new("view4", "View 4"),
        new("view5", "View 5")
    ];

    /// <summary>FALL.EXE's views 0 to 7: the creature's facing turned clockwise as seen from above.</summary>
    private static readonly ActorSpriteDirection[] GameViews =
    [
        new("toward", "Facing you"),
        new("toward-left", "Facing left, toward you"),
        new("left", "Facing left"),
        new("away-left", "Facing left, away"),
        new("away", "Facing away"),
        new("away-right", "Facing right, away"),
        new("right", "Facing right"),
        new("toward-right", "Facing right, toward you")
    ];

    private static readonly string[] RunNotes =
    [
        "This install has no animation script for this creature, so records are shown in runs of five, each run's " +
        "records as its views; the grouping is inferred from the record counts.",
        "No view is mirrored: how this FALL.EXE draws a creature's other views is not read.",
        "Each record plays its stored frame period on the game's timer; frames are bottom-centered (ours)."
    ];

    private readonly IReadOnlyList<PlannedClip> _clips;
    private readonly IReadOnlyDictionary<int, ActorSpriteRun> _records;

    private DaggerfallCreatureSpriteSource(IReadOnlyList<PlannedClip> clips,
        IReadOnlyDictionary<int, ActorSpriteRun> records, ActorSpriteCatalog catalog)
    {
        _clips = clips;
        _records = records;
        Catalog = catalog;
    }

    /// <inheritdoc />
    public ActorSpriteCatalog Catalog { get; }

    /// <summary>Reads and decodes a creature's archive and, where the install has it, its monster script.</summary>
    /// <param name="installRoot">The install root or its ARENA2 folder.</param>
    /// <param name="key">The creature's archive name (TEXTURE.255).</param>
    /// <param name="cancellationToken">Checked before and after the decode.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentException">The key is not a creature archive.</exception>
    /// <exception cref="FileNotFoundException">The archive is not installed.</exception>
    /// <exception cref="InvalidDataException">
    ///     The archive exceeds its bound or does not decode, or MONSTER.BSA or the creature's script does not read.
    /// </exception>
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
        var creature = int.Parse(key.AsSpan(key.LastIndexOf('.') + 1), NumberStyles.None,
            CultureInfo.InvariantCulture) - FirstCreatureArchive;
        var script = DaggerfallCreatureActors.TryReadFile(install, DaggerfallMonsterScript.ArchiveName,
            MonsterArchiveBound) is { } monsters
            ? DaggerfallMonsterScript.TryRead(monsters, creature)
            : null;
        var notes = new List<string>();
        var clips = script is null
            ? PlanRuns(recordCount, records, key, notes)
            : PlanScript(script, creature, records, key, notes);
        if (decoded.SpectralNote is { } spectral)
        {
            notes.Add(spectral);
        }

        var directions = script is null ? RunViews : GameViews;
        var catalog = clips.Count == 0
            ? ActorSpriteCatalog.Empty($"{key} holds no record with a picture.")
            : new ActorSpriteCatalog([.. clips.Select(static clip => clip.Entry)], directions, ["All"], null, 0, 0,
                notes);
        return new DaggerfallCreatureSpriteSource(clips, records, catalog);
    }

    /// <inheritdoc />
    public ActorSpriteClip LoadClip(int clip, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(clip);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(clip, _clips.Count);
        cancellationToken.ThrowIfCancellationRequested();
        var plan = _clips[clip];
        var runs = plan.Views.Select(view => view is null ? null : Build(view)).ToArray();
        var clipEntry = Catalog.Clips[clip];
        var loaded = new ActorSpriteClip(clipEntry, runs, plan.ActionFrame);
        if (loaded.ByteCount > ActorSpriteCanvas.MaximumClipBytes)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{clipEntry.Label} of {clipEntry.Detail} needs over {ActorSpriteCanvas.MaximumClipBytes:N0} bytes."));
        }

        return loaded;
    }

    /// <summary>The name of a state as FALL.EXE 1.07 asks for it (docs/formats/reference/daggerfall.md).</summary>
    /// <param name="state">The state.</param>
    /// <returns>Move, Melee attack, Hurt and so on; "State N" for one the game never names.</returns>
    internal static string StateName(int state) => state switch
    {
        0 => "Move",
        8 => "Melee attack",
        16 => "Hurt",
        24 => "Ranged attack",
        32 => "Spell",
        40 => "After an attack",
        48 => "Idle",
        56 => "Attack, transformed",
        57 => "Transform",
        59 => "Move, transformed",
        _ => string.Create(CultureInfo.InvariantCulture, $"State {state}")
    };

    /// <summary>The clips of the runs of five, for an install without monster scripts.</summary>
    private static List<PlannedClip> PlanRuns(int recordCount, Dictionary<int, ActorSpriteRun> records,
        string key, List<string> notes)
    {
        notes.AddRange(RunNotes);
        var clips = new List<PlannedClip>();
        foreach (var group in DaggerfallCreatureRecordGroups.For(recordCount))
        {
            if (!Enumerable.Range(group.FirstRecord, group.RecordCount).Any(records.ContainsKey))
            {
                continue;
            }

            var views = new PlannedRun?[RunViews.Length];
            for (var view = 0; view < group.RecordCount; view++)
            {
                var record = group.FirstRecord + view;
                views[view] = records.ContainsKey(record) ? new PlannedRun(record, null, false) : null;
            }

            var entry = new ActorSpriteClipEntry(
                string.Create(CultureInfo.InvariantCulture, $"records-{group.FirstRecord:D2}"),
                group.RecordCount == 1
                    ? string.Create(CultureInfo.InvariantCulture, $"Record {group.FirstRecord}")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"Records {group.FirstRecord} to {group.FirstRecord + group.RecordCount - 1}"),
                key, 0);
            clips.Add(new PlannedClip(entry, views, null));
        }

        return clips;
    }

    /// <summary>
    ///     The clips of a monster script: for each state in state order, each way it plays that draws a frame (a path
    ///     that jumps away at once draws none), split where its record base changes. A clip whose records or frames the
    ///     archive does not hold in any direction is left out with a note.
    /// </summary>
    private static List<PlannedClip> PlanScript(DaggerfallMonsterScript script, int creature,
        Dictionary<int, ActorSpriteRun> records, string key, List<string> notes)
    {
        notes.Add($"Animations are FALL.EXE's script {script.Name} (MONSTER.BSA), named by what the game asks of " +
                  "each; a state with random branches is listed once for each way.");
        notes.Add("Facing right is facing left drawn mirrored, as the game draws it.");
        if (creature == SeducerScript)
        {
            notes.Add("Once transformed, she is drawn facing you only, as the game draws her.");
        }

        notes.Add("Each step lasts its record's stored frame period on the game's timer; frames are bottom-centered " +
                  "(ours).");
        var clips = new List<PlannedClip>();
        foreach (var state in script.States)
        {
            var ways = state.Paths.Where(static path => path.Steps.Count > 0).ToArray();
            var frontOnly = creature == SeducerScript && state.Number is 56 or 57 or 59;
            for (var way = 0; way < ways.Length; way++)
            {
                var label = ways.Length == 1
                    ? StateName(state.Number)
                    : string.Create(CultureInfo.InvariantCulture, $"{StateName(state.Number)} {way + 1}");
                var keyText = ways.Length == 1
                    ? string.Create(CultureInfo.InvariantCulture, $"state-{state.Number:D2}")
                    : string.Create(CultureInfo.InvariantCulture, $"state-{state.Number:D2}-{way + 1}");
                var parts = Parts(ways[way].Steps);
                for (var part = 0; part < parts.Count; part++)
                {
                    var partLabel = parts.Count == 1
                        ? label
                        : string.Create(CultureInfo.InvariantCulture, $"{label}, part {part + 1}");
                    var partKey = parts.Count == 1
                        ? keyText
                        : string.Create(CultureInfo.InvariantCulture, $"{keyText}-part-{part + 1}");
                    var steps = parts[part];
                    var views = Views(steps, frontOnly, records);
                    if (views.All(static view => view is null))
                    {
                        notes.Add($"{partLabel} is left out: {key} lacks records or frames its script names.");
                        continue;
                    }

                    var struck = Enumerable.Range(0, steps.Count).Where(step => steps[step].Flags != 0).ToArray();
                    var entry = new ActorSpriteClipEntry(partKey, partLabel, $"{script.Name} and {key}", 0);
                    clips.Add(new PlannedClip(entry, views, struck.Length == 1 ? struck[0] : null));
                }
            }
        }

        var named = script.States.SelectMany(static state => state.Paths).SelectMany(static path => path.Steps)
            .SelectMany(static step => Enumerable.Range(step.RecordBase, StoredViews)).ToHashSet();
        var unnamed = records.Keys.Where(record => !named.Contains(record)).Order().ToArray();
        if (unnamed.Length > 0)
        {
            notes.Add($"{key} {Ranges(unnamed)} {(unnamed.Length == 1 ? "is" : "are")} in no state of the script.");
        }

        return clips;
    }

    /// <summary>Records as "record 7", "records 15 to 19" or "records 3, 15 to 19".</summary>
    private static string Ranges(int[] records)
    {
        var parts = new List<string>();
        for (var start = 0; start < records.Length;)
        {
            var end = start;
            while (end + 1 < records.Length && records[end + 1] == records[end] + 1)
            {
                end++;
            }

            parts.Add(end == start
                ? records[start].ToString(CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{records[start]} to {records[end]}"));
            start = end + 1;
        }

        return (records.Length == 1 ? "record " : "records ") + string.Join(", ", parts);
    }

    /// <summary>A path's steps cut where the record base changes.</summary>
    private static List<List<DaggerfallMonsterStep>> Parts(IReadOnlyList<DaggerfallMonsterStep> steps)
    {
        var parts = new List<List<DaggerfallMonsterStep>>();
        foreach (var step in steps)
        {
            if (parts.Count == 0 || parts[^1][0].RecordBase != step.RecordBase)
            {
                parts.Add([]);
            }

            parts[^1].Add(step);
        }

        return parts;
    }

    /// <summary>
    ///     Each of the eight directions: record base + view, views 5 to 7 drawn from 3, 2 and 1 mirrored; null where
    ///     the archive lacks that record or one of the frames the steps name, and for every direction but the first
    ///     when the state is drawn facing you only.
    /// </summary>
    private static PlannedRun?[] Views(List<DaggerfallMonsterStep> steps, bool frontOnly,
        Dictionary<int, ActorSpriteRun> records)
    {
        var frames = steps.Select(static step => step.Frame).ToArray();
        var recordBase = steps[0].RecordBase;
        var views = new PlannedRun?[GameViews.Length];
        for (var direction = 0; direction < views.Length; direction++)
        {
            if (frontOnly && direction > 0)
            {
                continue;
            }

            var mirrored = direction >= StoredViews;
            var record = recordBase + (mirrored ? GameViews.Length - direction : direction);
            if (records.TryGetValue(record, out var stored) && frames.All(frame => frame < stored.Frames.Count))
            {
                views[direction] = new PlannedRun(record, frames, mirrored);
            }
        }

        return views;
    }

    /// <summary>A planned run's frames: the record's own, in the script's order where it names one.</summary>
    private ActorSpriteRun Build(PlannedRun plan)
    {
        var stored = _records[plan.Record];
        if (plan.Frames is null)
        {
            return stored;
        }

        var frames = plan.Frames.Select(frame => stored.Frames[frame]).ToArray();
        var rate = frames.Length > 1 && !stored.Rate.IsPlayable ? SpriteAnimation.OursUnread : stored.Rate;
        return new ActorSpriteRun(frames, rate, plan.Mirrored, stored.Source);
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

                var frames = stored.Frames.Select(index => ActorSpriteFrame.From(decoded.Frames[index].Texture))
                    .ToArray();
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

    /// <summary>A clip as planned when the source opens: its entry, a run per direction, its strike step.</summary>
    private sealed record PlannedClip(ActorSpriteClipEntry Entry, IReadOnlyList<PlannedRun?> Views, int? ActionFrame);

    /// <summary>One direction of a planned clip: its record and frames in play order (null: all, as stored).</summary>
    private sealed record PlannedRun(int Record, IReadOnlyList<int>? Frames, bool Mirrored);
}
