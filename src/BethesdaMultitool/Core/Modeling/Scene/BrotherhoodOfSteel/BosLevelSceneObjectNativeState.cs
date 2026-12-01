using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The placed objects' native rows (BoS level plan, slices S9, S9b and S9c), added after the S4/S5 rows only when the
///     level has a placement of a drawn-class record: <see cref="ObjectsKind" />, every such placement with its record's
///     fields, its outcome and its helper node, and for an actor its rest pose, its stance weapon (the first it spawns) in
///     the weapon columns and every later spawned weapon in <c>laterWeapons</c> (one entry per weapon, in slot order, in
///     the columns the row's <c>laterWeaponColumns</c> names), paged;
///     <see cref="DocumentsKind" />, every distinct (mesh, texture, animation) triple with where its sections were found,
///     what was drawn of it, its composed image and its texture's alpha decision (OBJ-ALPHA: the mesh's class and
///     blending, the uploaded texels by band, the mode, the placements without a depth write);
///     <see cref="ActorAnimationsKind" /> (S9c, only when a class-0 placement's rest pose was resolved), what the posed documents do not draw: every
///     placed actor record's animation sets (all 68 slot tags of each, the extras' counts, the trailing tables' counts and
///     the stance map) and every rest animation asked for (where it lies, its header, and the palette at the frame drawn).
///     Node and image indices are the composed document's. No raw bytes: the mesh, texture and animation sections stay
///     addressable through the <c>.CLP</c> archive and the S8 mesh readers (<c>mesh info --entry '#XXXXXXXX'</c>), whose
///     rows keep their skin weights, variants and tables.
/// </summary>
internal static class BosLevelSceneObjectNativeState
{
    /// <summary>The object rows: every placement of a class 0, 1, 2, 3 or 13 record, paged.</summary>
    public const string ObjectsKind = "bmt.bos.level.objects";

    /// <summary>The object document row: every distinct (mesh tag, texture tag, animation tag) triple.</summary>
    public const string DocumentsKind = "bmt.bos.level.object-documents";

    /// <summary>The actors' animation row (slice S9c): the placed actor records' sets and the rest animations.</summary>
    public const string ActorAnimationsKind = "bmt.bos.level.actor-animations";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>Placements per object row.</summary>
    public const int Page = 512;

    private static readonly string[] ObjectColumns =
    [
        "placement", "name", "class", "record", "recordIndex", "outcome", "node", "document", "angle", "phiDegrees",
        "position", "storedScale", "scale", "jitter", "flags", "meshTag", "textureTag", "itemType", "anomaly", "reason",
        "pose", "poseReason", "animation", "animationClump", "stance", "set", "idle", "slot", "weaponSlot", "weapon",
        "weaponFromProperty", "weaponOutcome", "weaponNode", "weaponDocument", "hardpoint", "hardpointBone", "weaponReason",
        "laterWeapons"
    ];

    /// <summary>The columns of one later spawned weapon in the objects row's <c>laterWeapons</c> column.</summary>
    private static readonly string[] LaterWeaponColumns =
    [
        "weaponSlot", "weapon", "weaponFromProperty", "weaponOutcome", "weaponNode", "weaponDocument", "hardpoint",
        "hardpointBone", "weaponReason"
    ];

    private static readonly string[] DocumentColumns =
    [
        "document", "name", "outcome", "meshTag", "meshClump", "meshOffset", "meshSize", "meshHomes", "submeshes",
        "hiddenMask", "drawnMask", "triangles", "vertices", "agreed", "flipped", "zeroArea", "zeroNormalSum",
        "perpendicular", "zeroNormals", "shortNormals", "repairedNormals", "fallbackNormals", "textureTag",
        "textureClump", "textureOffset", "textureSize", "width", "height", "image", "palette", "placements",
        "untexturedReason", "problem", "alphaClass", "alpha1", "alpha2Fix", "meshFlags", "alphaClassSource",
        "blendedTags", "unblendedTags", "unblended", "additiveTexture", "alphaTexels", "alphaLow", "alphaGraded",
        "alphaHoles", "alphaMode", "alphaRule", "alphaMeaning", "noDepthWritePlacements", "animation", "highestBone",
        "hardpointIndex"
    ];

    private static readonly string[] RecordColumns =
    [
        "record", "key", "walk", "sets", "tableCounts", "stanceMap", "stancesOutsideMap"
    ];

    private static readonly string[] SetColumns = ["set", "stance", "offset", "extras", "slots"];

    private static readonly string[] AnimationColumns =
    [
        "animation", "clump", "offset", "size", "homes", "bones", "duration", "keys", "maxDepth", "soundTables",
        "lastKeyFrame", "placements", "problem", "frame", "palette"
    ];

    /// <summary>The rows, or none when the level has no placement of a drawn-class record.</summary>
    /// <param name="objects">The placed objects.</param>
    /// <param name="composed">The composition (its maps give the composed indices).</param>
    /// <param name="platform">The level's console: the documents row's alpha rule list and basis are its own.</param>
    /// <returns>The rows.</returns>
    public static List<SceneNativeState> All(BosLevelSceneObjectsResult objects, ModelCompositionResult composed,
        BosPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(composed);
        var rows = new List<SceneNativeState>();
        if (objects.IsEmpty)
        {
            return rows;
        }

        var maps = composed.Placements.ToDictionary(static map => map.Placement.Identity, StringComparer.Ordinal);
        var weapons = objects.Weapons.GroupBy(static weapon => weapon.Actor.Placement.Index)
            .ToDictionary(static group => group.Key, static group => group.ToList());
        var outcomes = objects.Outcomes;
        for (var first = 0; first < outcomes.Count; first += Page)
        {
            var entries = new JsonArray();
            var last = Math.Min(outcomes.Count, first + Page);
            for (var i = first; i < last; i++)
            {
                entries.Add((JsonNode)ObjectRow(outcomes[i], maps, weapons.GetValueOrDefault(outcomes[i].Placement.Index)));
            }

            rows.Add(Row(ObjectsKind, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = outcomes.Count,
                ["columns"] = Columns(ObjectColumns),
                ["laterWeaponColumns"] = Columns(LaterWeaponColumns),
                ["rule"] = BosLevelSceneFormat.ObjectMatrixRule,
                ["markerClasses"] = MarkerClasses(objects),
                ["objects"] = entries
            }));
        }

        var documents = new JsonArray();
        foreach (var document in objects.Documents)
        {
            documents.Add((JsonNode)DocumentRow(document, objects, maps));
        }

        rows.Add(Row(DocumentsKind, new JsonObject
        {
            ["residentClumps"] = new JsonArray(objects.ResidentClumps.Select(static path => (JsonNode?)path).ToArray()),
            ["levelVertices"] = objects.Vertices,
            ["levelTexels"] = objects.Texels,
            ["texturesDecoded"] = objects.TexturesDecoded,
            ["note"] = string.Create(CultureInfo.InvariantCulture,
                $"levelVertices and levelTexels are the world's and the drawn object documents' together, charged to " +
                $"the level's budgets ({BosLevelSceneFormat.MaximumVertices} vertices, " +
                $"{BosLevelSceneFormat.MaximumTexels} texels)"),
            ["columns"] = Columns(DocumentColumns),
            ["alphaRules"] = new JsonArray(AlphaRules(platform).Select(static id => (JsonNode?)id).ToArray()),
            ["alphaBasis"] = AlphaBasis(platform),
            ["alphaState"] = BosLevelSceneFormat.ObjectAlphaStateRule,
            ["documents"] = documents
        }));
        if (objects.Outcomes.Any(static outcome => outcome.Pose is not null))
        {
            rows.Add(Row(ActorAnimationsKind, ActorAnimations(objects)));
        }

        return rows;
    }

    /// <summary>
    ///     The documents row's alpha rule ids for a console. The PS2's list is the one it had before BOS-XBOX-LIGHT, byte for
    ///     byte (it names the retired <see cref="BosLevelSceneFormat.ObjectXboxAlphaRetiredRuleId" />), so the PS2 output
    ///     stays identical; the Xbox's names the Xbox's own draw, <see cref="BosLevelSceneFormat.ObjectXboxAlphaRuleId" />.
    /// </summary>
    /// <param name="platform">The console.</param>
    /// <returns>The ids, in row order.</returns>
    public static string[] AlphaRules(BosPlatform platform)
    {
        return
        [
            BosLevelSceneFormat.ObjectAlphaRuleId,
            platform == BosPlatform.Xbox
                ? BosLevelSceneFormat.ObjectXboxAlphaRuleId
                : BosLevelSceneFormat.ObjectXboxAlphaRetiredRuleId,
            BosLevelSceneFormat.ObjectAlphaStateRuleId
        ];
    }

    /// <summary>The documents row's alpha basis for a console (the PS2's as before BOS-XBOX-LIGHT; the Xbox's own).</summary>
    /// <param name="platform">The console.</param>
    /// <returns>The basis text.</returns>
    public static string AlphaBasis(BosPlatform platform)
    {
        return platform == BosPlatform.Xbox
            ? BosLevelSceneFormat.ObjectXboxAlphaBasis
            : BosLevelSceneFormat.ObjectAlphaBasis;
    }

    /// <summary>The composed helper node of a placed object (named after its identity), or null.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <param name="maps">The composition maps by placement identity.</param>
    /// <returns>The node index, or null when the placement is not composed.</returns>
    public static int? HelperNode(BosLevelSceneObjectOutcome outcome,
        IReadOnlyDictionary<string, ModelCompositionMap> maps)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(maps);
        return outcome.IsPlaced && maps.TryGetValue(outcome.Identity, out var map)
            ? map.NodeOffset + map.Placement.Model.Nodes.Count
            : null;
    }

    private static JsonArray ObjectRow(BosLevelSceneObjectOutcome outcome,
        Dictionary<string, ModelCompositionMap> maps, List<BosLevelSceneActorWeapon>? weapons)
    {
        var placement = outcome.Placement;
        var record = outcome.Record;
        var weapon = weapons is { Count: > 0 } ? weapons[0] : null;
        var phi = BosLevelSceneObjectMatrix.Phi(placement.Angle) * 180.0 / Math.PI;
        return new JsonArray(
            placement.Index,
            placement.Name,
            placement.Record?.Type,
            placement.Record is { } stored ? Hex(stored.Hash) : null,
            placement.Record?.Index,
            outcome.Kind.ToString(),
            HelperNode(outcome, maps),
            outcome.Document?.Index,
            (int)placement.Angle,
            Math.Round(phi, 6),
            new JsonArray(placement.X, placement.Y, placement.Z),
            record?.StoredScale,
            record?.Scale,
            record?.Jitter,
            record is null ? null : Hex(record.Flags),
            record is null ? null : Hex(record.MeshTag),
            record is null ? null : Hex(record.TextureTag),
            record?.ItemType,
            outcome.Anomaly?.Pattern,
            outcome.Reason,
            outcome.Pose?.Kind.ToString(),
            outcome.Pose?.Reason,
            outcome.Pose is { AnimationTag: not 0 } tagged ? Hex(tagged.AnimationTag) : null,
            outcome.Pose?.Animation?.Home?.ClumpPath,
            outcome.Pose?.Stance,
            outcome.Pose?.Set,
            outcome.Pose?.IdleState,
            outcome.Pose?.Slot,
            outcome.Pose?.Weapon?.Slot,
            outcome.Pose?.Weapon is { } choice ? Hex(choice.Hash) : null,
            outcome.Pose?.Weapon?.FromProperty,
            weapon?.Kind.ToString(),
            WeaponNode(weapon, maps),
            weapon?.Document?.Index,
            weapon?.HardpointIndex,
            weapon?.Hardpoint?.Bone,
            weapon?.Reason,
            LaterWeapons(weapons, maps));
    }

    /// <summary>
    ///     The <c>laterWeapons</c> column: every spawned weapon after the stance weapon, in slot order, each in
    ///     <see cref="LaterWeaponColumns" />; null when the actor spawns at most one.
    /// </summary>
    private static JsonArray? LaterWeapons(List<BosLevelSceneActorWeapon>? weapons,
        Dictionary<string, ModelCompositionMap> maps)
    {
        if (weapons is not { Count: > 1 })
        {
            return null;
        }

        var later = new JsonArray();
        for (var i = 1; i < weapons.Count; i++)
        {
            var weapon = weapons[i];
            later.Add((JsonNode)new JsonArray(
                weapon.Choice.Slot,
                Hex(weapon.Choice.Hash),
                weapon.Choice.FromProperty,
                weapon.Kind.ToString(),
                WeaponNode(weapon, maps),
                weapon.Document?.Index,
                weapon.HardpointIndex,
                weapon.Hardpoint?.Bone,
                weapon.Reason));
        }

        return later;
    }

    /// <summary>The composed helper node of a drawn weapon (named after its identity), or null.</summary>
    private static int? WeaponNode(BosLevelSceneActorWeapon? weapon, Dictionary<string, ModelCompositionMap> maps)
    {
        return weapon is { IsDrawn: true } && maps.TryGetValue(weapon.Identity, out var held)
            ? held.NodeOffset + held.Placement.Model.Nodes.Count
            : null;
    }

    private static JsonArray DocumentRow(BosLevelSceneObjectDocument document, BosLevelSceneObjectsResult objects,
        Dictionary<string, ModelCompositionMap> maps)
    {
        var first = objects.Outcomes.FirstOrDefault(outcome =>
            outcome.IsPlaced && ReferenceEquals(outcome.Document, document));
        ModelCompositionMap? map = null;
        if (first is not null)
        {
            maps.TryGetValue(first.Identity, out map);
        }

        var counts = document.Counts;
        var texture = document.Texture;
        var alpha = texture?.Alpha;
        var context = alpha?.Context;
        BosObjectAlphaCounts? counted = alpha is { Counted: true } ? alpha.Counts : null;
        return new JsonArray(
            document.Index,
            BosLevelSceneObjects.DocumentName(document.MeshTag, document.TextureTag, document.AnimationTag),
            document.Kind.ToString(),
            Hex(document.MeshTag),
            document.MeshHome?.ClumpPath,
            document.MeshHome?.Section.Offset,
            document.MeshHome?.Section.Size,
            document.MeshHome?.Homes,
            document.Submeshes,
            Hex(document.HiddenMask),
            Hex(document.DrawnMask),
            document.Triangles,
            document.Vertices,
            counts.Agreed,
            counts.Flipped,
            counts.ZeroArea,
            counts.ZeroNormalSum,
            counts.Perpendicular,
            counts.ZeroNormals,
            counts.ShortNormals,
            counts.RepairedNormals,
            counts.FallbackNormals,
            document.TextureTag == 0 ? null : Hex(document.TextureTag),
            document.TextureHome?.ClumpPath,
            document.TextureHome?.Section.Offset,
            document.TextureHome?.Section.Size,
            texture?.Width,
            texture?.Height,
            texture?.IsBound == true && map is not null ? map.ImageOffset : (int?)null,
            texture?.Palette is not null && map is not null ? map.PaletteOffset : (int?)null,
            document.Placements,
            texture?.UntexturedReason,
            document.Problem,
            context?.Class.ToString(),
            context?.Alpha1 is { } alpha1 ? Hex(alpha1) : null,
            context?.Alpha2Fix,
            context?.MeshFlags,
            context?.ClassSource,
            context?.BlendedTags,
            context?.UnblendedTags,
            context?.Unblended,
            alpha?.AdditiveTexture,
            counted?.Texels,
            counted?.Low,
            counted?.Graded,
            counted?.Holes,
            alpha?.Mode.ToString(),
            alpha?.RuleId,
            AlphaMeaning(alpha, context),
            document.NoDepthWritePlacements,
            document.AnimationTag == 0 ? null : Hex(document.AnimationTag),
            document.HighestBone,
            document.HardpointIndex);
    }

    /// <summary>
    ///     What the bound texture's alpha means in the document's draw: the PS2 class's meaning, or on the Xbox the Xbox's
    ///     own draw's (<see cref="BosLevelSceneFormat.ObjectXboxAlphaMeaning" />); null when untextured.
    /// </summary>
    private static string? AlphaMeaning(BosLevelSceneObjectAlpha? alpha, BosLevelSceneObjectAlphaContext? context)
    {
        if (alpha is null || context is null)
        {
            return null;
        }

        return alpha.XboxDiscarded is null
            ? BosLevelSceneFormat.ObjectAlphaMeaning(context.Class)
            : BosLevelSceneFormat.ObjectXboxAlphaMeaning(context.MeshFlags);
    }

    /// <summary>The actors' animation row (see the type summary).</summary>
    private static JsonObject ActorAnimations(BosLevelSceneObjectsResult objects)
    {
        var records = new JsonArray();
        var seen = new HashSet<int>();
        foreach (var outcome in objects.Outcomes)
        {
            if (outcome.Pose is not { } pose || outcome.Record is not { } record || !seen.Add(record.Index))
            {
                continue;
            }

            var sets = pose.Sets;
            records.Add((JsonNode)new JsonArray(
                record.Index,
                Hex(record.Key),
                sets is null ? pose.Reason : "read",
                sets is null ? null : new JsonArray(sets.Sets.Select(static set => (JsonNode?)SetRow(set)).ToArray()),
                sets is null ? null : new JsonArray(sets.TableCounts.Select(static count => (JsonNode?)count).ToArray()),
                sets is null ? null : new JsonArray(sets.StanceMap().Select(static set => (JsonNode?)set).ToArray()),
                sets is null ? null : new JsonArray(sets.FindStancesOutsideMap().Select(static set => (JsonNode?)set).ToArray())));
        }

        var animations = new JsonArray();
        foreach (var animation in objects.Animations)
        {
            animations.Add((JsonNode)AnimationRow(animation));
        }

        return new JsonObject
        {
            ["columns"] = Columns(RecordColumns),
            ["setColumns"] = Columns(SetColumns),
            ["records"] = records,
            ["animationColumns"] = Columns(AnimationColumns),
            ["animations"] = animations,
            ["palette"] = "PS2: the s16 words the EE stores, 12 per bone (rows R00 R01 R02 T0 x 64, ...); Xbox: the 12 " +
                          "doubles per bone, rounded to 6 decimals",
            ["rules"] = new JsonArray(BosLevelSceneFormat.ActorPoseRuleId, BosLevelSceneFormat.ActorPoseAssumedRuleId,
                BosLevelSceneFormat.ActorWeaponRuleId)
        };
    }

    private static JsonArray SetRow(BosActorAnimationSet set)
    {
        return new JsonArray(
            set.Index,
            set.Stance,
            set.Offset,
            set.ExtraCount,
            new JsonArray(set.Slots.Select(static tag => (JsonNode?)(tag == 0 ? null : Hex(tag))).ToArray()));
    }

    private static JsonArray AnimationRow(BosLevelSceneActorAnimation animation)
    {
        var anm = animation.Animation;
        JsonArray? palette = null;
        if (animation.Words.Count > 0)
        {
            palette = new JsonArray(animation.Words.Select(static word => (JsonNode?)word).ToArray());
        }
        else if (animation.Palette is { } bones)
        {
            palette = new JsonArray(bones.SelectMany(static bone => new[]
            {
                bone.R00, bone.R01, bone.R02, bone.T0, bone.R10, bone.R11, bone.R12, bone.T1, bone.R20, bone.R21,
                bone.R22, bone.T2
            }).Select(static value => (JsonNode?)Math.Round(value, 6)).ToArray());
        }

        return new JsonArray(
            Hex(animation.Tag),
            animation.Home?.ClumpPath,
            animation.Home?.Section.Offset,
            animation.Home?.Section.Size,
            animation.Home?.Homes,
            anm?.BoneCount,
            anm?.Duration,
            anm?.Keys.Count,
            anm?.MaximumDepth,
            anm?.HasSoundTables,
            anm?.LastKeyFrame,
            animation.Placements,
            animation.Problem,
            animation.Sample?.SampledFrame,
            palette);
    }

    private static JsonObject MarkerClasses(BosLevelSceneObjectsResult objects)
    {
        var classes = new JsonObject();
        foreach (var (type, count) in objects.MarkerClasses)
        {
            classes[type.ToString(CultureInfo.InvariantCulture)] = count;
        }

        return classes;
    }

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), kind, PayloadVersion,
            payload.ToJsonString());
    }

    private static JsonArray Columns(string[] names)
    {
        return new JsonArray(names.Select(static name => (JsonNode?)name).ToArray());
    }

    private static string Hex(uint value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}");
    }

    private static string Hex(ulong value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X16}");
    }
}
