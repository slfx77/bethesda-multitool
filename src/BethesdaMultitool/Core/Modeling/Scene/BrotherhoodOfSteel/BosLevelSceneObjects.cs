using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The placed objects of a level (BoS level plan, slices S9, S9b and S9c): each placement whose name keys a record of
///     class 0 (actor), 1 (world object), 2 (weapon), 3 (inventory item) or 13 (trap) places the object document of its
///     record's mesh and texture at <see cref="BosLevelSceneObjectMatrix" />'s transform, an actor's document posed at
///     frame 0 of its rest animation, and every weapon an actor spawns hangs from its hardpoint; the composition places
///     every document once per placement (<see cref="BosLevelSceneComposition" />).
/// </summary>
/// <remarks>
///     <para>
///         Classes: class 1 draws through the base constructor 0x0017FBD8 and the matrix slot 0x00182420 (V-OBJ). Classes 2,
///         3 and 13 are drawn by the same rule (<see cref="BosLevelSceneFormat.ObjectClassesRule" />): their spawn
///         constructors (the jump table at PS2 VA 0x00202F20: 0x001A64E8, 0x00187F28 when the class-3 <c>+0xC0</c> is 0,
///         0x0016DBF0) forward the placement's position and angle unchanged into 0x0017FBD8 and store no position, angle or
///         scale after it (read 2026-10-12, S9 scripts/ctor_args.py and ctor_stores.py), and all 20 base-constructed types
///         share the matrix slot (V-OBJ). Class 0 (actors, slice S9b) is placed by the same rule too: its constructors
///         0x0013BBD8 and 0x00187240 (record flag 0x400) forward the position and angle unchanged into 0x0017FBD8 and store
///         no position, angle, scale, mesh or texture after it (read 2026-10-12, S9b scripts/actor_ctors.py). Class 12
///         (debris sets, whose render function is not traced, spec 20) and every other class stay markers only.
///     </para>
///     <para>
///         Actors (slice S9c, <see cref="BosLevelSceneFormat.ActorPoseRule" />): the rest pose
///         (<see cref="BosLevelSceneActorPose.Resolve" />: the record's animation sets, the spawned weapons and the first
///         one's stance, the stance map, the initial AI state's slot) names a rest animation
///         (<see cref="BosLevelSceneActorAnimations" />), and the actor's document is its (mesh, texture) document skinned
///         at that animation's frame 0 (<see cref="BosMeshPose" />, the PS2 palette quantized as the EE stores it), one
///         document per (mesh, texture, animation) triple. An actor whose slot is 0 or whose tag is in no resident clump
///         has no channel and draws its bind pose, as the engine does; any other failure (the walk, the stance, the state,
///         the animation, a drawn bone past the animation's) draws the bind pose with the reason (the
///         bmt.bos.level.actor-pose-fallback diagnostic). Then, after every placement, every weapon each actor spawns, in
///         slot order (<see cref="Weapons" />; the game draws each one as the actor's child, right after it): the weapon
///         record's (mesh, texture) document hung at object x M_bone x H from the wearer's hardpoint its own mesh's
///         <c>+0x13</c> names (<see cref="BosMeshHardpoint" />, <see cref="BosLevelSceneFormat.ActorWeaponRule" />): the
///         PS2 table at the wearer mesh's <c>+0x22</c> x 16, the Xbox table at its <c>+0xA5</c> x 16, the same entries and
///         the same transform on both consoles.
///     </para>
///     <para>
///         A placement: the record's fields (<see cref="BosLevelSceneObjectRecord" />); a mesh tag of 0 is skipped
///         (the engine draws nothing, 0x001813E4: 293 class-1 and 97 class-2 placements on each disc); a class-3 record
///         whose <c>+0xC0</c> is not 0 is not drawn (spec 15.1; none on retail); otherwise its (mesh tag, texture tag)
///         pair's document (with the rest animation for an actor), built once.
///     </para>
///     <para>
///         A document: the mesh tag and the texture tag (the record's <c>+0x34</c>, the first type-2 slot after the mesh
///         slot, spec 15.1) are searched in the resident clumps (<see cref="BosLevelSceneObjectResidents" />); the mesh
///         section is parsed by the S8 readers' parsers (<see cref="BosPs2Mesh" /> on the PS2, the corrected
///         <see cref="BosXboxMesh" /> on the Xbox) and its submesh arrays built by the S8 builder
///         (<see cref="BosMeshModelGeometry" />: one decode path with <c>bmt.bos.mesh.ps2</c> and <c>bmt.bos.mesh.xbox</c>),
///         the PS2 UVs normalized by the texture's width and height (U / (16 w), V / (16 h), spec 6.5) and the Xbox UVs
///         addressing the power-of-two texture the loader creates (<see cref="BosLevelSceneFormat.ObjectUvRule" />). Only
///         the default-visible submeshes (the complement of the mesh's <c>+0x08</c>, spec 15.2; an actor's activation
///         0x0013EA08 -> 0x00184690 sets its visible mask to exactly that, no variant) that keep a triangle are
///         drawn, with no variant: one root node holding one mesh of one primitive per drawn submesh
///         (<c>submesh:&lt;k&gt;</c>), one material (the texture's image, or the untextured material), the level's units and
///         basis, and no native rows, diagnostics or layer sets (the composer copies those once per placement; the scene
///         keeps the objects' rows once, <see cref="BosLevelSceneObjectNativeState" />). Documents of one (mesh, texture)
///         pair posed by different animations share its texture binding (bound and charged once).
///     </para>
///     <para>
///         Alpha (OBJ-ALPHA, <see cref="BosLevelSceneFormat.ObjectAlphaRule" />): the material's mode is the object rule's
///         (<see cref="BosObjectAlpha" />) for the pair: the mesh's class (PS2 its ALPHA_1 at <c>+0x18</c>; Xbox
///         <see cref="BosObjectAlphaTable.XboxClass" />), whether its drawn batches blend (PS2 the context-1 PRIM ABE bit,
///         <see cref="BosObjectAlpha.CountPrims" />; Xbox the table), and the texture's texels by alpha band
///         (<see cref="BosLevelSceneObjectTextures" />): MASK with cutoff 0.5, BLEND, or OPAQUE. A placement whose record
///         sets <c>+0x08</c> bit 4 draws without a depth write in the game, which a material cannot say: it is counted per
///         document (<see cref="BosLevelSceneObjectDocument.NoDepthWritePlacements" />; a held weapon by its own record's
///         flags). ⚑ Fixed-up records: the class-3 slot fix-up 0x0012F808 skips a class-3 record whose <c>+0xC0</c> is not 0
///         (bnel 0x0012F820), and this pass already refuses such a placement (<see cref="BosLevelSceneObjectKind.ItemTypeNotZero" />;
///         none on retail), so the pairs it draws are fixed-up pairs.
///     </para>
///     <para>
///         Budgets: a document's vertices are charged to the level's <see cref="BosLevelSceneFormat.MaximumVertices" />
///         after the world's, and its texture's texels to <see cref="BosLevelSceneFormat.MaximumTexels" /> after the
///         world's; a document past either is left undrawn or untextured with the reason. The memory pre-pass
///         (<see cref="BosLevelSceneMemory" />) needs no change: it charges the whole texel budget, and the world plus the
///         objects and actors keep at most 0.68 vertex per four bytes of the level clump (PS2 BRDG_2 0.678, Xbox BRDG_2
///         0.570; 0 of 54 PS2 and 0 of 53 Xbox levels pass one per four bytes, the bound it charges; S9
///         scripts/census_objects.py and S9b scripts/census_actors.py); posed duplicates and held weapons add at most 13
///         documents to a level (MILL_2 on both consoles: 5 posed duplicates and 8 weapon documents; S9c
///         scratch/scripts/census_s9c.py, bos-weapons-re-20261014-verify) and at most 0.0111 vertex per four level-clump
///         bytes (PS2 MILL_2 0.01103: 8,238 posed-duplicate and 4,239 weapon-document vertices; Xbox MILL_2 0.0083, the
///         largest weapon-only increment 0.0033 at RESD_1; TestOutput/bos-actor-weapons-20261014/receipts/memory_all.py,
///         which reproduces S9c's first-weapon PS2 0.0105 and the hardpoints verification's Xbox 0.0079), so the S7
///         maximum of 0.715 with the ground stays below one.
///     </para>
/// </remarks>
internal static class BosLevelSceneObjects
{
    /// <summary>Builds the objects of one level (see the type remarks).</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="world">The world document's build (for the vertex and texel budgets).</param>
    /// <param name="purpose">The read's purpose: an inspection read decodes no pixel.</param>
    /// <param name="codec">Every pixel operation.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The outcomes and documents.</returns>
    public static BosLevelSceneObjectsResult Build(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        ModelReadPurpose purpose, IBosLevelSceneTextureCodec codec, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(codec);
        if (inputs.Placements is not { } list)
        {
            return BosLevelSceneObjectsResult.Empty;
        }

        var state = new BuildState(inputs, WorldVertices(world),
            new BosLevelSceneObjectTextures(inputs.Level.Platform, purpose, codec, world.Textures.Texels,
                cancellationToken));
        var markers = new SortedDictionary<uint, int>();
        var outcomes = new List<BosLevelSceneObjectOutcome>();
        foreach (var placement in list.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (placement.Kind != BosPlacementKind.Record || placement.Record is not { } record)
            {
                continue;
            }

            if (!BosLevelSceneObjectRecord.IsDrawnClass(record.Type))
            {
                markers[record.Type] = markers.GetValueOrDefault(record.Type) + 1;
                continue;
            }

            outcomes.Add(Place(state, placement, record));
        }

        var weapons = Weapons(state, outcomes, cancellationToken);
        return new BosLevelSceneObjectsResult
        {
            Outcomes = outcomes,
            Documents = state.Documents,
            MarkerClasses = markers,
            ResidentClumps = state.ResidentsOpened ? state.Residents.Paths.ToArray() : [],
            Vertices = state.Vertices,
            Texels = state.Textures.Texels,
            TexturesDecoded = state.Textures.DecodedCount,
            Weapons = weapons,
            Animations = state.AnimationsOpened ? state.Animations.All : []
        };
    }

    /// <summary>The name of a (mesh, texture) document: <c>#MESH</c>, or <c>#MESH/#TEXTURE</c> with a texture tag.</summary>
    /// <param name="meshTag">The mesh tag.</param>
    /// <param name="textureTag">The texture tag, or 0.</param>
    /// <returns>The name.</returns>
    public static string DocumentName(uint meshTag, uint textureTag)
    {
        return textureTag == 0
            ? string.Create(CultureInfo.InvariantCulture, $"#{meshTag:X8}")
            : string.Create(CultureInfo.InvariantCulture, $"#{meshTag:X8}/#{textureTag:X8}");
    }

    /// <summary>
    ///     The name of a (mesh, texture, animation) document: <see cref="DocumentName(uint, uint)" />, followed by
    ///     <c>@#ANIMATION</c> when the document is posed (slice S9c).
    /// </summary>
    /// <param name="meshTag">The mesh tag.</param>
    /// <param name="textureTag">The texture tag, or 0.</param>
    /// <param name="animationTag">The rest animation's tag, or 0 for the stored pose.</param>
    /// <returns>The name.</returns>
    public static string DocumentName(uint meshTag, uint textureTag, uint animationTag)
    {
        var name = DocumentName(meshTag, textureTag);
        return animationTag == 0 ? name : string.Create(CultureInfo.InvariantCulture, $"{name}@#{animationTag:X8}");
    }

    /// <summary>The world document's vertices, as its build charged them (a water quad counts 4).</summary>
    private static long WorldVertices(BosLevelSceneWorldResult world)
    {
        long vertices = 0;
        foreach (var outcome in world.Elements)
        {
            if (outcome.Node is null)
            {
                continue;
            }

            vertices += outcome.Kind == BosLevelSceneElementKind.Water ? 4 : outcome.Arrays?.Vertices.Length ?? 0;
        }

        return vertices;
    }

    /// <summary>
    ///     The record checks a drawn-class placement passes before its document is sought (bos-level-instances, design
    ///     3.B.2): its fields read (<see cref="BosLevelSceneObjectKind.RecordTooShort" /> otherwise), its <c>+0x30</c> mesh
    ///     tag is not 0 (<see cref="BosLevelSceneObjectKind.Meshless" />: the engine draws nothing, 0x001813E4) and a class-3
    ///     record's <c>+0xC0</c> is 0 (<see cref="BosLevelSceneObjectKind.ItemTypeNotZero" />, spec 15.1). The placed-object
    ///     pass runs it first for every placement, and the 2D map's object and actor markers are the placements it passes, so
    ///     one rule decides both (design R14: on retail exactly the placed outcomes pass it). A placement that passes can still
    ///     be left undrawn by its document (an unresolved or refused mesh, no visible triangle, the vertex budget).
    /// </summary>
    /// <param name="dataFile">The level <c>.DDF</c>'s bytes.</param>
    /// <param name="record">The drawn-class record the placement names.</param>
    /// <param name="fields">The record's fields, or null when they do not read.</param>
    /// <param name="reason">Why the placement is not drawn, or null when it passes.</param>
    /// <returns>Null when the placement passes, else what it became.</returns>
    internal static BosLevelSceneObjectKind? Precheck(ReadOnlySpan<byte> dataFile, BosDataRecord record,
        out BosLevelSceneObjectRecord? fields, out string? reason)
    {
        if (!BosLevelSceneObjectRecord.TryRead(dataFile, record, out var read, out var error))
        {
            fields = null;
            reason = error;
            return BosLevelSceneObjectKind.RecordTooShort;
        }

        fields = read;
        if (read.MeshTag == 0)
        {
            reason = "the record's +0x30 mesh tag is 0: the engine draws nothing (0x001813E4)";
            return BosLevelSceneObjectKind.Meshless;
        }

        if (read.Class == BosLevelSceneObjectRecord.ItemClass && read.ItemType != 0)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"class 3 with +0xC0 = {read.ItemType}: the spawn switch builds another object type " +
                $"(0x0012B020) and the class-3 slot table applies only when it is 0 (spec 15.1)");
            return BosLevelSceneObjectKind.ItemTypeNotZero;
        }

        reason = null;
        return null;
    }

    /// <summary>One placement of a drawn-class record.</summary>
    private static BosLevelSceneObjectOutcome Place(BuildState state, BosPlacement placement, BosDataRecord record)
    {
        var anomaly = BosLevelSceneObjectAnomalies.Of(placement.Name);
        if (Precheck(state.Inputs.DataFileBytes, record, out var checkedFields, out var reason) is { } refused)
        {
            return new BosLevelSceneObjectOutcome
            {
                Placement = placement,
                Record = checkedFields,
                Kind = refused,
                Reason = reason,
                Anomaly = anomaly
            };
        }

        var fields = checkedFields!;
        var pose = fields.IsActor ? state.Pose(placement, record) : null;
        var document = state.Document(fields.MeshTag, fields.TextureTag, pose is { IsPosed: true } ? pose.Animation : null,
            out var poseProblem);
        if (pose is not null && poseProblem is not null)
        {
            pose = pose with { Kind = BosLevelSceneActorPoseKind.BindPose, Reason = poseProblem };
        }

        if (document.Document is null)
        {
            return new BosLevelSceneObjectOutcome
            {
                Placement = placement,
                Record = fields,
                Kind = document.Kind,
                Document = document,
                Anomaly = anomaly,
                Reason = document.Problem,
                Pose = pose
            };
        }

        document.Placements++;
        if ((fields.Flags & BosObjectAlpha.NoDepthWriteRecordFlag) != 0)
        {
            document.NoDepthWritePlacements++;
        }

        if (pose is { IsPosed: true })
        {
            pose.Animation!.Placements++;
        }

        return new BosLevelSceneObjectOutcome
        {
            Placement = placement,
            Record = fields,
            Kind = BosLevelSceneObjectKind.Placed,
            Document = document,
            Anomaly = anomaly,
            Transform = BosLevelSceneObjectMatrix.Of(placement.Angle, fields.Scale,
                new Vector3(placement.X, placement.Y, placement.Z)),
            Pose = pose
        };
    }

    /// <summary>
    ///     Every weapon each placed actor spawns (see the type remarks and <see cref="BosLevelSceneFormat.ActorWeaponRule" />),
    ///     in the actors' placement-list order and each actor's slot order, the stance weapon first: the weapon record's
    ///     (mesh, texture) document, hung from the wearer's hardpoint named by that weapon's own mesh's <c>+0x13</c> at
    ///     object x M_bone x H, on both consoles (M_bone the drawn palette's bone; the identity for an actor in its bind
    ///     pose, which on the Xbox is the 64 identities 0x00065060 writes at 0x00114CC8, and, as a choice, for a bone outside
    ///     0..63, which neither console guards and no retail entry names; H the entry's [X | Y | Z | T] as columns).
    /// </summary>
    private static List<BosLevelSceneActorWeapon> Weapons(BuildState state, List<BosLevelSceneObjectOutcome> outcomes,
        CancellationToken cancellationToken)
    {
        var weapons = new List<BosLevelSceneActorWeapon>();
        foreach (var actor in outcomes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!actor.IsPlaced || actor.Pose is not { } pose)
            {
                continue;
            }

            for (var i = 0; i < pose.Weapons.Count; i++)
            {
                weapons.Add(Weapon(state, actor, pose.Weapons[i], i == 0));
            }
        }

        return weapons;
    }

    /// <summary>
    ///     One weapon a placed actor spawns (<paramref name="stance" /> for the first, the one that sets the stance). The
    ///     gates run before the weapon's document is built, so a weapon that is not drawn adds no document: the record,
    ///     the weapon mesh's <c>+0x13</c>, the wearer's entry (the console's table) and its bone, then the (mesh, texture)
    ///     document.
    /// </summary>
    private static BosLevelSceneActorWeapon Weapon(BuildState state, BosLevelSceneObjectOutcome actor,
        BosActorWeaponChoice choice, bool stance)
    {
        var culture = CultureInfo.InvariantCulture;
        var weapon = new BosLevelSceneActorWeapon
        {
            Actor = actor, Choice = choice, IsStanceWeapon = stance, Kind = BosLevelSceneActorWeaponKind.RecordTooShort
        };
        if (!BosLevelSceneObjectRecord.TryRead(state.Inputs.DataFileBytes, choice.Record, out var fields, out var error))
        {
            return Carry(weapon, BosLevelSceneActorWeaponKind.RecordTooShort, error);
        }

        weapon = Carry(weapon, BosLevelSceneActorWeaponKind.Meshless, string.Empty, record: fields);
        if (fields.MeshTag == 0)
        {
            return Carry(weapon, BosLevelSceneActorWeaponKind.Meshless,
                "the weapon record's +0x30 mesh tag is 0: nothing is drawn");
        }

        if (!state.TryReadHardpointIndex(fields.MeshTag, out var index, out error))
        {
            return Carry(weapon, BosLevelSceneActorWeaponKind.DocumentNotDrawn, error);
        }

        weapon = Carry(weapon, BosLevelSceneActorWeaponKind.NoHardpointIndex, string.Empty, index: index);
        if (index == BosMeshHardpoint.NoIndex)
        {
            return Carry(weapon, BosLevelSceneActorWeaponKind.NoHardpointIndex,
                "the weapon mesh's +0x13 is 0xFF: it names no hardpoint");
        }

        if (!state.TryReadHardpoint(actor.Document!, index, out var hardpoint, out error))
        {
            return Carry(weapon, BosLevelSceneActorWeaponKind.NoHardpoint, error);
        }

        weapon = Carry(weapon, BosLevelSceneActorWeaponKind.EmptyHardpoint, string.Empty, hardpoint: hardpoint);
        if (hardpoint.IsEmpty)
        {
            return Carry(weapon, BosLevelSceneActorWeaponKind.EmptyHardpoint, string.Create(culture,
                $"hardpoint {index} of the wearer's table is all zero: H = 0 would collapse the weapon to a point"));
        }

        var palette = actor.Pose!.Palette;
        var bone = BosBoneMatrix.Identity;
        if (!hardpoint.UsesIdentity && palette is not null)
        {
            if (hardpoint.Bone >= palette.Count)
            {
                return Carry(weapon, BosLevelSceneActorWeaponKind.BonePastAnimation, string.Create(culture,
                    $"hardpoint {index}'s bone {hardpoint.Bone} is past the rest animation's {palette.Count} bones"));
            }

            bone = palette[hardpoint.Bone];
        }

        var document = state.Document(fields.MeshTag, fields.TextureTag, null, out _);
        if (document.Document is null)
        {
            return Carry(weapon, BosLevelSceneActorWeaponKind.DocumentNotDrawn, document.Problem!, document);
        }

        document.Placements++;
        if ((fields.Flags & BosObjectAlpha.NoDepthWriteRecordFlag) != 0)
        {
            document.NoDepthWritePlacements++;
        }

        return new BosLevelSceneActorWeapon
        {
            Actor = actor,
            Choice = choice,
            IsStanceWeapon = stance,
            Record = fields,
            Document = document,
            HardpointIndex = index,
            Hardpoint = hardpoint,
            Transform = bone.Compose(hardpoint.Frame).ToRowVector() * actor.Transform!.Value,
            Kind = BosLevelSceneActorWeaponKind.Drawn
        };
    }

    /// <summary>A weapon outcome carried forward with a new kind and reason, and any field the latest gate learned.</summary>
    private static BosLevelSceneActorWeapon Carry(BosLevelSceneActorWeapon weapon, BosLevelSceneActorWeaponKind kind,
        string reason, BosLevelSceneObjectDocument? document = null, BosLevelSceneObjectRecord? record = null,
        int? index = null, BosMeshHardpoint? hardpoint = null)
    {
        return new BosLevelSceneActorWeapon
        {
            Actor = weapon.Actor,
            Choice = weapon.Choice,
            IsStanceWeapon = weapon.IsStanceWeapon,
            Record = record ?? weapon.Record,
            Document = document ?? weapon.Document,
            HardpointIndex = index ?? weapon.HardpointIndex,
            Hardpoint = hardpoint ?? weapon.Hardpoint,
            Kind = kind,
            Reason = reason.Length == 0 ? null : reason
        };
    }

    /// <summary>The collections one build fills and the documents it builds once per (mesh, texture, animation) triple.</summary>
    private sealed class BuildState(BosLevelSceneInputs inputs, long worldVertices, BosLevelSceneObjectTextures textures)
    {
        private readonly Dictionary<(uint Mesh, uint Texture), BosLevelSceneObjectTexture> _bindings = new();
        private readonly Dictionary<(uint Mesh, uint Texture, uint Animation), BosLevelSceneObjectDocument> _byTags = new();
        private readonly Dictionary<(uint Mesh, uint Texture, uint Animation), string> _poseProblems = new();
        private readonly Dictionary<uint, (byte? Index, string Error)> _hardpointIndices = new();
        private readonly Dictionary<uint, byte[]?> _wearers = new();
        private BosLevelSceneActorAnimations? _animations;
        private Dictionary<uint, BosDataRecord>? _records;
        private BosLevelSceneObjectResidents? _residents;

        public BosLevelSceneInputs Inputs { get; } = inputs;

        public BosLevelSceneObjectTextures Textures { get; } = textures;

        public List<BosLevelSceneObjectDocument> Documents { get; } = [];

        /// <summary>The level's vertices so far: the world's, then every drawn object document's.</summary>
        public long Vertices { get; private set; } = worldVertices;

        /// <summary>The resident clumps, opened on first need.</summary>
        public BosLevelSceneObjectResidents Residents => _residents ??= new BosLevelSceneObjectResidents(Inputs);

        public bool ResidentsOpened => _residents is not null;

        /// <summary>The level's rest animations, loaded on first need.</summary>
        public BosLevelSceneActorAnimations Animations =>
            _animations ??= new BosLevelSceneActorAnimations(Residents, Inputs.Level.Platform);

        public bool AnimationsOpened => _animations is not null;

        /// <summary>An actor placement's rest pose (<see cref="BosLevelSceneActorPose.Resolve" />).</summary>
        public BosLevelSceneActorPose Pose(BosPlacement placement, BosDataRecord record)
        {
            var bytes = Inputs.DataFileBytes;
            return BosLevelSceneActorPose.Resolve(placement.Properties, BosDataFile.Read(bytes, record), bytes, Lookup,
                Animations);
        }

        /// <summary>
        ///     The document of a (mesh, texture) pair, posed by <paramref name="animation" /> when given, built once. A pose
        ///     the mesh refuses falls back to the pair's stored-pose document, and <paramref name="poseProblem" /> says why.
        /// </summary>
        public BosLevelSceneObjectDocument Document(uint meshTag, uint textureTag, BosLevelSceneActorAnimation? animation,
            out string? poseProblem)
        {
            var key = (meshTag, textureTag, animation?.Tag ?? 0u);
            if (!_byTags.TryGetValue(key, out var document))
            {
                document = BuildDocument(meshTag, textureTag, animation, out var problem);
                if (document is null)
                {
                    _poseProblems.Add(key, problem!);
                    document = Document(meshTag, textureTag, null, out _);
                }
                else
                {
                    Documents.Add(document);
                }

                _byTags.Add(key, document);
            }

            poseProblem = _poseProblems.GetValueOrDefault(key);
            return document;
        }

        /// <summary>A weapon mesh's <c>+0x13</c> (its hardpoint index), read from the section before any document is built.</summary>
        public bool TryReadHardpointIndex(uint meshTag, out byte index, out string error)
        {
            if (!_hardpointIndices.TryGetValue(meshTag, out var known))
            {
                var home = Residents.Find(meshTag);
                if (home is null)
                {
                    known = (null, string.Create(CultureInfo.InvariantCulture,
                        $"weapon mesh tag 0x{meshTag:X8} is in no resident clump ({string.Join(", ", Residents.Paths)})"));
                }
                else if (!Residents.TryRead(home, BosLevelSceneFormat.MaximumObjectSectionBytes, out var bytes,
                             out var readError))
                {
                    known = (null, readError);
                }
                else
                {
                    known = bytes.Length > BosMeshHardpoint.IndexOffset
                        ? (bytes[BosMeshHardpoint.IndexOffset], string.Empty)
                        : (null, "the weapon mesh section is too short for its +0x13");
                }

                _hardpointIndices.Add(meshTag, known);
            }

            index = known.Index ?? 0;
            error = known.Error;
            return known.Index is not null;
        }

        /// <summary>Entry <paramref name="index" /> of a placed actor document's mesh hardpoint table (PS2).</summary>
        public bool TryReadHardpoint(BosLevelSceneObjectDocument wearer, int index, out BosMeshHardpoint hardpoint,
            out string error)
        {
            hardpoint = null!;
            if (!_wearers.TryGetValue(wearer.MeshTag, out var bytes))
            {
                bytes = wearer.MeshHome is { } home &&
                        Residents.TryRead(home, BosLevelSceneFormat.MaximumObjectSectionBytes, out var read, out _)
                    ? read
                    : null;
                _wearers.Add(wearer.MeshTag, bytes);
            }

            if (bytes is null)
            {
                error = "the wearer's mesh section does not read";
                return false;
            }

            return BosMeshHardpoint.TryRead(Inputs.Level.Platform, bytes, index, out hardpoint, out error);
        }

        /// <summary>The level record a hash names (first in directory order), as 0x0012FD20 looks a weapon up.</summary>
        private BosDataRecord? Lookup(uint hash)
        {
            if (_records is null)
            {
                _records = new Dictionary<uint, BosDataRecord>();
                foreach (var record in Inputs.DataFile.Records)
                {
                    _records.TryAdd(record.Hash, record);
                }
            }

            return _records.TryGetValue(hash, out var found) ? found : null;
        }

        /// <summary>
        ///     Builds one document, or returns null with the pose problem when <paramref name="animation" /> is given and the
        ///     mesh refuses it (nothing charged or bound then).
        /// </summary>
        private BosLevelSceneObjectDocument? BuildDocument(uint meshTag, uint textureTag,
            BosLevelSceneActorAnimation? animation, out string? poseProblem)
        {
            var culture = CultureInfo.InvariantCulture;
            poseProblem = null;
            var index = Documents.Count;
            var animationTag = animation?.Tag ?? 0u;
            var name = DocumentName(meshTag, textureTag, animationTag);
            var meshHome = Residents.Find(meshTag);
            if (meshHome is null)
            {
                return Refused(index, meshTag, textureTag, BosLevelSceneObjectKind.MeshUnresolved, null,
                    string.Create(culture,
                        $"mesh tag 0x{meshTag:X8} is in no resident clump ({string.Join(", ", Residents.Paths)})"));
            }

            if (!Residents.TryRead(meshHome, BosLevelSceneFormat.MaximumObjectSectionBytes, out var meshBytes,
                    out var readError))
            {
                return Refused(index, meshTag, textureTag, BosLevelSceneObjectKind.MeshRefused, meshHome, readError);
            }

            var ps2 = Inputs.Level.Platform == BosPlatform.Ps2;
            BosPs2Mesh? ps2Mesh = null;
            BosXboxMesh? xboxMesh = null;
            string parseError;
            if (ps2 ? !BosPs2Mesh.TryParse(meshBytes, name, out ps2Mesh, out parseError)
                    : !BosXboxMesh.TryParse(meshBytes, name, out xboxMesh, out parseError))
            {
                var shape = ps2 ? "a PS2 object mesh (spec 15.2)" : "an Xbox object mesh (spec 15.3)";
                return Refused(index, meshTag, textureTag, BosLevelSceneObjectKind.MeshRefused, meshHome,
                    "it does not read as " + shape + ": " + parseError);
            }

            BosMeshPose? pose = null;
            if (animation is not null && !TryPose(animation.Palette!, ps2Mesh, xboxMesh, out pose, out var problem))
            {
                poseProblem = string.Create(culture,
                    $"animation 0x{animationTag:X8} cannot pose mesh 0x{meshTag:X8}: {problem}");
                return null;
            }

            var (textureHome, textureBytes, header, untextured) = TextureSection(textureTag);
            var parts = Parts(ps2Mesh, xboxMesh, meshBytes, header.Width, header.Height, pose);
            var drawn = parts.Where(static part => part.VisibleByDefault && part.Triangles > 0).ToList();
            var submeshes = ps2Mesh?.SubmeshCount ?? xboxMesh!.SegmentCount;
            var hidden = ps2Mesh?.HiddenMask ?? xboxMesh!.HiddenMask;
            var hardpointIndex = ps2Mesh?.Hardpoint ?? xboxMesh!.Hardpoint;
            var drawnMask = drawn.Aggregate(0UL, static (mask, part) => mask | (1UL << part.Index));
            if (drawn.Count == 0)
            {
                return new BosLevelSceneObjectDocument
                {
                    Index = index,
                    MeshTag = meshTag,
                    TextureTag = textureTag,
                    AnimationTag = animationTag,
                    HighestBone = pose?.HighestBone,
                    HardpointIndex = hardpointIndex,
                    MeshHome = meshHome,
                    TextureHome = textureHome,
                    Submeshes = submeshes,
                    HiddenMask = hidden,
                    Kind = BosLevelSceneObjectKind.NoVisibleTriangle,
                    Problem = string.Create(culture,
                        $"none of its {submeshes} submesh(es) is visible by default (+0x08 = 0x{hidden:X16}) and " +
                        $"keeps a triangle")
                };
            }

            var vertices = drawn.Sum(static part => (long)part.Vertices.Length);
            if (Vertices + vertices > BosLevelSceneFormat.MaximumVertices)
            {
                return new BosLevelSceneObjectDocument
                {
                    Index = index,
                    MeshTag = meshTag,
                    TextureTag = textureTag,
                    AnimationTag = animationTag,
                    HighestBone = pose?.HighestBone,
                    HardpointIndex = hardpointIndex,
                    MeshHome = meshHome,
                    TextureHome = textureHome,
                    Submeshes = submeshes,
                    HiddenMask = hidden,
                    Kind = BosLevelSceneObjectKind.OverBudget,
                    Problem = string.Create(culture,
                        $"its {vertices} vertices would pass the level's {BosLevelSceneFormat.MaximumVertices}-vertex " +
                        $"budget ({Vertices} held)")
                };
            }

            var texture = Binding(meshTag, textureTag, textureHome, textureBytes, untextured, ps2Mesh, xboxMesh, drawnMask);
            if (!texture.IsBound && header.Width > 0)
            {
                // The UVs were normalized by a texture that did not bind: rebuild them in their stored units.
                parts = Parts(ps2Mesh, xboxMesh, meshBytes, 0, 0, pose);
                drawn = parts.Where(static part => part.VisibleByDefault && part.Triangles > 0).ToList();
            }
            else if (texture.IsBound && !ps2)
            {
                drawn = drawn.Select(part => ScaleXbox(part, texture.Width, texture.Height)).ToList();
            }

            Vertices += vertices;
            return new BosLevelSceneObjectDocument
            {
                Index = index,
                MeshTag = meshTag,
                TextureTag = textureTag,
                AnimationTag = animationTag,
                HighestBone = pose?.HighestBone,
                HardpointIndex = hardpointIndex,
                MeshHome = meshHome,
                TextureHome = textureHome,
                Submeshes = submeshes,
                HiddenMask = hidden,
                DrawnMask = drawnMask,
                Parts = drawn,
                Texture = texture,
                Document = Model(name, drawn, texture),
                Kind = BosLevelSceneObjectKind.Placed
            };
        }

        /// <summary>
        ///     The texture binding of a (mesh, texture) pair, bound once: documents of the pair posed by different
        ///     animations share it (the same image, alpha and texel charge).
        /// </summary>
        private BosLevelSceneObjectTexture Binding(uint meshTag, uint textureTag, BosLevelSceneObjectHome? textureHome,
            byte[]? textureBytes, string? untextured, BosPs2Mesh? ps2Mesh, BosXboxMesh? xboxMesh, ulong drawnMask)
        {
            if (_bindings.TryGetValue((meshTag, textureTag), out var known))
            {
                return known;
            }

            var alphaContext = ps2Mesh is not null
                ? Ps2AlphaContext(ps2Mesh, drawnMask)
                : XboxAlphaContext(meshTag, xboxMesh!);
            var texture = textureBytes is not null && textureHome is not null
                ? Textures.Bind(textureTag, textureBytes, Residents.Source(textureHome), alphaContext)
                : new BosLevelSceneObjectTexture { UntexturedReason = untextured };
            _bindings.Add((meshTag, textureTag), texture);
            return texture;
        }

        /// <summary>
        ///     The texture section and its header size (no pixel decoded), or why the document will be untextured.
        /// </summary>
        private (BosLevelSceneObjectHome? Home, byte[]? Bytes, (int Width, int Height) Header, string? Untextured)
            TextureSection(uint textureTag)
        {
            if (textureTag == 0)
            {
                return (null, null, (0, 0), "the record's +0x34 texture tag is 0");
            }

            var home = Residents.Find(textureTag);
            if (home is null)
            {
                return (null, null, (0, 0), string.Create(CultureInfo.InvariantCulture,
                    $"texture tag 0x{textureTag:X8} is in no resident clump"));
            }

            if (!Residents.TryRead(home, BosLevelSceneFormat.MaximumObjectSectionBytes, out var bytes, out var error))
            {
                return (home, null, (0, 0), error);
            }

            var ps2 = Inputs.Level.Platform == BosPlatform.Ps2;
            var shaped = ps2 ? BosTexture.IsTexture(bytes) : BosXboxTexture.IsTexture(bytes);
            var header = shaped
                ? ((int)BinaryPrimitives.ReadUInt16LittleEndian(bytes),
                    (int)BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)))
                : (0, 0);
            return (home, bytes, header, null);
        }

        /// <summary>The skinning of the console's mesh by a palette (<see cref="BosMeshPose" />), or why not.</summary>
        private static bool TryPose(IReadOnlyList<BosBoneMatrix> palette, BosPs2Mesh? ps2Mesh, BosXboxMesh? xboxMesh,
            out BosMeshPose? pose, out string problem)
        {
            BosMeshPose created;
            var ok = ps2Mesh is not null
                ? BosMeshPose.TryCreate(ps2Mesh, palette, out created, out problem)
                : BosMeshPose.TryCreate(xboxMesh!, palette, out created, out problem);
            pose = ok ? created : null;
            return ok;
        }

        /// <summary>Every submesh's arrays through the S8 builder (texel units when no texture size is given), posed or not.</summary>
        private static List<BosMeshPart> Parts(BosPs2Mesh? ps2Mesh, BosXboxMesh? xboxMesh, byte[] meshBytes, int width,
            int height, BosMeshPose? pose)
        {
            return ps2Mesh is not null
                ? BosMeshModelGeometry.BuildPs2(ps2Mesh, width, height, pose)
                : BosMeshModelGeometry.BuildXbox(xboxMesh!, meshBytes, pose);
        }

        private static BosLevelSceneObjectDocument Refused(int index, uint meshTag, uint textureTag,
            BosLevelSceneObjectKind kind, BosLevelSceneObjectHome? meshHome, string problem)
        {
            return new BosLevelSceneObjectDocument
            {
                Index = index,
                MeshTag = meshTag,
                TextureTag = textureTag,
                MeshHome = meshHome,
                Kind = kind,
                Problem = problem
            };
        }

        /// <summary>The PS2 binding mesh's alpha context: its ALPHA_1 class and its drawn batches' blending.</summary>
        private static BosLevelSceneObjectAlphaContext Ps2AlphaContext(BosPs2Mesh mesh, ulong drawnMask)
        {
            var (blended, unblended) = BosObjectAlpha.CountPrims(mesh, drawnMask);
            return new BosLevelSceneObjectAlphaContext
            {
                Class = BosObjectAlpha.Classify(mesh.Alpha1),
                ClassSource = BosLevelSceneObjectAlphaContext.Ps2ClassSource,
                Alpha1 = mesh.Alpha1,
                Alpha2Fix = mesh.Alpha2Fix,
                MeshFlags = mesh.Flags,
                Unblended = unblended > 0 && blended == 0,
                BlendedTags = blended,
                UnblendedTags = unblended
            };
        }

        /// <summary>The Xbox binding mesh's alpha context: the PS2 twin's class and blending through the measured table.</summary>
        private static BosLevelSceneObjectAlphaContext XboxAlphaContext(uint meshTag, BosXboxMesh mesh)
        {
            var alphaClass = BosObjectAlphaTable.XboxClass(meshTag, mesh.RenderFlags, out var fromTable);
            return new BosLevelSceneObjectAlphaContext
            {
                Class = alphaClass,
                ClassSource = fromTable
                    ? BosLevelSceneObjectAlphaContext.XboxTableClassSource
                    : BosLevelSceneObjectAlphaContext.XboxFlagsClassSource,
                MeshFlags = mesh.RenderFlags,
                Unblended = BosObjectAlphaTable.IsUnblendedOnPs2(meshTag)
            };
        }

        /// <summary>The material's alpha mode: the object rule's for a textured document, opaque otherwise.</summary>
        private static SceneAlphaMode AlphaMode(BosLevelSceneObjectTexture texture)
        {
            return texture.Alpha?.Mode switch
            {
                BosObjectAlphaMode.Mask => SceneAlphaMode.Mask,
                BosObjectAlphaMode.Blend => SceneAlphaMode.Blend,
                BosObjectAlphaMode.Additive => SceneAlphaMode.Additive,
                _ => SceneAlphaMode.Opaque
            };
        }

        /// <summary>
        ///     A double-sided, lit material (metallic 0, roughness 1), white, bound to image 0 or none, in the given alpha
        ///     mode (cutoff 0.5: a MASK's tRNS is 0 or 255).
        /// </summary>
        private static SceneMaterial Material(string name, bool textured, SceneAlphaMode alphaMode)
        {
            var texture = textured ? new SceneTextureBinding(0, 0) : (SceneTextureBinding?)null;
            return new SceneMaterial(name, Vector4.One, texture, alphaMode, BosLevelSceneFormat.CutoutCutoff,
                doubleSided: true, unlit: false)
            {
                LightingModel = SceneLightingModel.MetallicRoughness,
                MetallicFactor = 0f,
                RoughnessFactor = 1f
            };
        }

        /// <summary>
        ///     The placement document of a drawn (mesh, texture, animation) triple (see the remarks of
        ///     <see cref="BosLevelSceneObjects" />).
        /// </summary>
        private static ModelDocument Model(string name, IReadOnlyList<BosMeshPart> parts,
            BosLevelSceneObjectTexture texture)
        {
            var primitives = parts.Select(part =>
                new ScenePrimitive(BosMeshModelDocument.SubmeshName(part.Index), part.Vertices, part.Indices, 0)
                {
                    NormalProvenance = part.NormalProvenance
                });
            var textured = texture.Image is not null;
            SceneImage[] images = texture.Image is { } image ? [image] : [];
            ScenePalette[] palettes = texture.Palette is { } palette ? [palette] : [];
            var samplers = textured ? BosLevelSceneTextures.Samplers : Array.Empty<SceneSampler>();
            return new ModelDocument(BosLevelSceneFormat.ObjectFormatId, name, [new SceneDefinition(name, [0])],
                [new SceneNode(name, Matrix4x4.Identity, meshIndex: 0) { Role = SceneNodeRole.Transform }],
                [new SceneMesh(name, primitives)],
                [Material(textured ? name : BosLevelSceneWorld.UntexturedMaterialName, textured, AlphaMode(texture))],
                images, samplers,
                units: BosLevelSceneUnits.Units, sourceBasis: BosLevelSceneUnits.Basis, palettes: palettes);
        }

        /// <summary>
        ///     An Xbox part's UVs scaled from the power-of-two texture the loader creates to the document's image
        ///     of the real size (<see cref="BosLevelSceneFormat.ObjectUvRule" />).
        /// </summary>
        private static BosMeshPart ScaleXbox(BosMeshPart part, int width, int height)
        {
            var su = (float)((double)BosLevelSceneObjectTextures.PowerOfTwo(width) / width);
            var sv = (float)((double)BosLevelSceneObjectTextures.PowerOfTwo(height) / height);
            var vertices = new SceneVertex[part.Vertices.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var vertex = part.Vertices[i];
                vertices[i] = vertex with { TexCoord = new Vector2(vertex.TexCoord.X * su, vertex.TexCoord.Y * sv) };
            }

            return new BosMeshPart
            {
                Index = part.Index,
                VisibleByDefault = part.VisibleByDefault,
                Vertices = vertices,
                Indices = part.Indices,
                Counts = part.Counts
            };
        }
    }
}
