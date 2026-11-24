using System.Collections.Concurrent;
using System.Collections.Frozen;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>Why one Morrowind actor was not drawn, and the path or id it names.</summary>
/// <param name="Kind">The refusal.</param>
/// <param name="Subject">The path or id; null when none.</param>
internal sealed record MorrowindActorRefusalReport(MorrowindActorRefusal Kind, string? Subject);

/// <summary>
///     The Actors of a Morrowind record collection (TES3) for the actor service (<see cref="NpcBrowserService" />): the
///     list of NPC_ and CREA definitions and, per actor, the scene of its plan (<see cref="MorrowindActorComposer" />,
///     <see cref="MorrowindActorSceneBuilder" />). Morrowind's actors never enter the TES4-family appearance index or
///     planners. The last refusal, plan notes and skipped parts of each actor are kept for the view's status line and
///     the command line (MW-ACTORS-VIEW fix B2: every skip is counted and shown).
/// </summary>
internal sealed class MorrowindActorSource
{
    private const string NpcType = "NPC_";
    private const string CreatureType = "CREA";
    private const uint FemaleFlag = 0x1;
    private static readonly Logger Log = Logger.Instance;

    /// <summary>The record types a carried item's id resolves in for its display name (FNAM).</summary>
    private static readonly string[] ItemTypes = ["ARMO", "CLOT", "WEAP", "LIGH", "LEVI", "MISC"];

    /// <summary>Definitions used for actor selection, appearance, carried items and auto-equipment.</summary>
    internal static FrozenSet<string> DefinitionTypes { get; } =
        ItemTypes.Concat([NpcType, CreatureType, "BODY", "RACE", "GMST"]).ToFrozenSet(StringComparer.Ordinal);

    private readonly RecordCollection _records;
    private readonly List<GenericEsmRecord> _actors = [];
    private readonly ConcurrentDictionary<uint, MorrowindActorRefusalReport> _refusals = new();
    private readonly ConcurrentDictionary<uint, IReadOnlyList<MorrowindActorNote>> _notes = new();
    private readonly ConcurrentDictionary<uint, IReadOnlyList<MorrowindSceneSkip>> _skips = new();

    /// <summary>Indexes the winning actor definitions of TES3 <paramref name="records" />.</summary>
    /// <exception cref="ArgumentException">The collection is not a TES3 collection.</exception>
    internal MorrowindActorSource(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (!records.IsTes3)
        {
            throw new ArgumentException("A Morrowind actor source needs TES3 records.", nameof(records));
        }

        _records = records;
        var ids = Tes3IdIndex.For(records);
        foreach (var record in records.GenericRecords)
        {
            // The winning definition of each NAME id (the last loaded, as Tes3IdIndex picks), not deleted.
            if (record.RecordType is not (NpcType or CreatureType) ||
                record.Tes3 is not { Deleted: false, Actor: not null } ||
                ids.Resolve(record.EditorId, Tes3ReferenceFields.Actors).FormId != record.FormId)
            {
                continue;
            }

            _actors.Add(record);
        }

        NpcCount = _actors.Count(record => record.RecordType == NpcType);
        CreatureCount = _actors.Count - NpcCount;
    }

    /// <summary>The winning NPC_ definitions.</summary>
    internal int NpcCount { get; }

    /// <summary>The winning CREA definitions.</summary>
    internal int CreatureCount { get; }

    /// <summary>
    ///     The winning NPC_ and CREA definitions, sorted by display name; optionally the named ones only.
    /// </summary>
    internal List<NpcListItem> GetActorList(bool namedOnly)
    {
        var ids = Tes3IdIndex.For(_records);
        var list = new List<NpcListItem>(_actors.Count);
        foreach (var record in _actors)
        {
            if (namedOnly && string.IsNullOrEmpty(record.FullName))
            {
                continue;
            }

            var actor = record.Tes3!.Actor!;
            if (record.RecordType == NpcType)
            {
                list.Add(new NpcListItem(record.FormId, record.EditorId, record.FullName,
                    (actor.Flags.GetValueOrDefault() & FemaleFlag) != 0,
                    ids.Resolve(actor.Race, Tes3ReferenceFields.Races).FormId));
            }
            else
            {
                list.Add(new NpcListItem(record.FormId, record.EditorId, record.FullName,
                    string.IsNullOrEmpty(actor.Model) ? null : MorrowindActorComposer.MeshPath(actor.Model),
                    Tes3RecordLabels.CreatureType(actor.CreatureType ?? 0)));
            }
        }

        list.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    /// <summary>
    ///     Plans and builds one actor's scene for the native viewer, or null with its refusal kept
    ///     (<see cref="LastRefusal" />). <paramref name="creature" /> is the list row's kind; an actor of the other
    ///     kind is refused as not found. An NPC whose rig and head and chest parts resolve exactly carries its
    ///     portrait binding (<see cref="MorrowindActorPortraitPolicy" />).
    /// </summary>
    internal BethesdaViewerScene? BuildScene(uint formId, bool creature, MeshArchiveSet meshArchives,
        IReadOnlyList<string> textureSourcePaths, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(meshArchives);
        ArgumentNullException.ThrowIfNull(textureSourcePaths);
        cancellationToken.ThrowIfCancellationRequested();
        _refusals.TryRemove(formId, out _);
        _skips.TryRemove(formId, out _);
        var plan = MorrowindActorComposer.Compose(_records, formId);
        _notes[formId] = plan.Notes;
        if (plan.Refusal == MorrowindActorRefusal.None && plan.IsCreature != creature)
        {
            return Refuse(formId, MorrowindActorRefusal.ActorNotFound, plan.ActorId);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var build = MorrowindActorSceneBuilder.Build(plan, meshArchives);
        cancellationToken.ThrowIfCancellationRequested();
        _skips[formId] = build.Skips;
        foreach (var skip in build.Skips)
        {
            Log.Info("Morrowind actor 0x{0:X8} '{1}': left out {2} ({3}, {4}).", formId, plan.ActorId, skip.Label,
                skip.Kind, skip.Subject);
        }

        if (build.Scene is null)
        {
            return Refuse(formId, build.Refusal, build.RefusalSubject);
        }

        var label = string.IsNullOrEmpty(plan.Name) ? plan.ActorId : plan.ActorId + " (" + plan.Name + ")";
        var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(build.Scene, label,
            plan.IsCreature ? BethesdaViewerScenePurpose.CreatureAppearance : BethesdaViewerScenePurpose.NpcAppearance,
            game: BethesdaGame.Morrowind, textureSourcePaths: textureSourcePaths);

        // The adapter keeps the mesh-part order, so the builder's owners address the viewer scene's parts. A creature
        // or an unresolved rig gets no binding and keeps the complete-actor frame.
        scene.ActorPortrait = BethesdaActorPortraitPolicy.Bind(scene, build.PartOwners);
        return scene;
    }

    /// <summary>The last refusal of <paramref name="formId" />, or null when it was built or never asked.</summary>
    internal MorrowindActorRefusalReport? LastRefusal(uint formId) => _refusals.GetValueOrDefault(formId);

    /// <summary>The plan notes of the last build of <paramref name="formId" />; empty when never asked.</summary>
    internal IReadOnlyList<MorrowindActorNote> LastNotes(uint formId) =>
        _notes.TryGetValue(formId, out var notes) ? notes : [];

    /// <summary>The parts and shapes the last build of <paramref name="formId" /> left out; empty when none.</summary>
    internal IReadOnlyList<MorrowindSceneSkip> LastSkips(uint formId) =>
        _skips.TryGetValue(formId, out var skips) ? skips : [];

    /// <summary>
    ///     The "not drawn" line of the last build of <paramref name="formId" />: its notes and its skipped parts by
    ///     kind, each item named by its display name (<see cref="ItemName" />).
    /// </summary>
    internal List<MorrowindNotDrawnGroup> LastNotDrawn(uint formId) =>
        MorrowindNotDrawnLine.Groups(LastNotes(formId), LastSkips(formId), ItemName);

    /// <summary>
    ///     The display name (FNAM) of the item <paramref name="id" /> names (the winning ARMO, CLOT, WEAP, LIGH, LEVI
    ///     or MISC definition), else the id itself (MW-ACTORS-VIEW fix B10: a person reads the name, not the record
    ///     id). A text that names no item (a slot node's name) comes back unchanged.
    /// </summary>
    internal string ItemName(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var ids = Tes3IdIndex.For(_records);
        return ids.Resolve(id, ItemTypes).FormId is { } formId && ids.NameOf(formId) is { Length: > 0 } name
            ? name
            : id;
    }

    private BethesdaViewerScene? Refuse(uint formId, MorrowindActorRefusal refusal, string? subject)
    {
        _refusals[formId] = new MorrowindActorRefusalReport(refusal, subject);
        Log.Info("Morrowind actor 0x{0:X8} not drawn: {1} {2}.", formId, refusal, subject ?? "");
        return null;
    }
}
