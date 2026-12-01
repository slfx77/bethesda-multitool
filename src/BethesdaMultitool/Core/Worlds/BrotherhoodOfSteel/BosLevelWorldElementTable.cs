using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>One scene element's Inspection text (<see cref="BosLevelWorldElementTable" />).</summary>
/// <param name="Id">The element identity (<see cref="BosLevelWorldIds" />).</param>
/// <param name="Kind">What it is.</param>
/// <param name="Placement">The placement's index (a weapon's: its actor's), or -1 for the ground.</param>
/// <param name="Title">The Inspection panel's title: the placement's name, else the record key in hex.</param>
/// <param name="Properties">The Inspection panel's rows, in order.</param>
internal sealed record BosLevelWorldElement(
    ulong Id,
    BosLevelWorldElementKind Kind,
    int Placement,
    string Title,
    IReadOnlyList<KeyValuePair<string, string>> Properties);

/// <summary>What the placed-object pass made of one drawn-class placement (<see cref="BosLevelWorldElementTable" />).</summary>
/// <param name="Placement">The placement's index.</param>
/// <param name="Class">The record's class (0, 1, 2, 3 or 13).</param>
/// <param name="Kind">What it became.</param>
/// <param name="ElementId">Its scene element's identity when placed, else null.</param>
/// <param name="Reason">Why it is not drawn, or null.</param>
internal sealed record BosLevelWorldPlacementOutcome(
    int Placement,
    uint Class,
    BosLevelSceneObjectKind Kind,
    ulong? ElementId,
    string? Reason)
{
    /// <summary>True when the placement has a 3D instance.</summary>
    public bool IsDrawn => Kind == BosLevelSceneObjectKind.Placed;
}

/// <summary>
///     The per-element Inspection table of a Brotherhood of Steel level's scene (bos-level-instances, design 3.B.7): for the
///     ground and every placed object, actor and drawn held weapon (the scene's instances other than the world), the rows
///     the Inspection panel shows, copied out of the scene reader's parts when the level's parts are read, and for every
///     drawn-class placement what the placed-object pass made of it; never the documents.
/// </summary>
/// <remarks>
///     <para>
///         <b>Rows</b> (design in-13, the fields the parts carry, Read): the class and its name
///         (<see cref="BosDataFile.DescribeType" />), the record's key and index, the placement's index, name, stored
///         position, angle (and the drawn angle, the stored one plus a quarter turn, <see cref="BosLevelSceneObjectMatrix" />),
///         the record's scale and jitter (the jitter is not applied), the mesh and texture tags with the clump each was
///         found in, the submesh count and the hidden and drawn masks, the alpha class with its source (the PS2 mesh's
///         ALPHA_1, or the Xbox flags or table) and the mode drawn, the depth write in two halves
///         (<see cref="DepthWriteText(BosPlatform, int?, ulong, BosObjectAlphaMode)" />: what the viewer draws, from the
///         document's alpha mode, and what the game does, on the PS2 from the record's +0x08 bit 4, on the Xbox from the
///         mesh's render flags), an actor's rest pose (the animation at frame 0, or why the bind pose) and every
///         weapon it spawns (drawn, with its hardpoint and bone and its element identity, or why not: the 5 CRB_2 weapons on
///         empty hardpoints get no instance and no marker, owner call O-7, and are listed here with the reason), a weapon's
///         wearer and slot, and how the element is lit (<see cref="BosLevelWorldInspection.ObjectLighting" />).
///     </para>
///     <para>
///         <b>Size.</b> One entry per instance (at most 516 a level, WARE_2's 515 placements and its ground: design V-4) and
///         one outcome per drawn-class placement, a few hundred short strings each; the source keeps one table per loaded
///         level (<see cref="BosLevelWorldLevel.Elements" />).
///     </para>
/// </remarks>
internal sealed class BosLevelWorldElementTable
{
    private readonly Dictionary<ulong, BosLevelWorldElement> _byId;
    private readonly Dictionary<int, BosLevelWorldPlacementOutcome> _byPlacement;

    private BosLevelWorldElementTable(IReadOnlyList<BosLevelWorldElement> elements,
        IReadOnlyList<BosLevelWorldPlacementOutcome> outcomes)
    {
        Elements = elements;
        Outcomes = outcomes;
        _byId = elements.ToDictionary(static element => element.Id);
        _byPlacement = outcomes.ToDictionary(static outcome => outcome.Placement);
    }

    /// <summary>The described elements, in the scene's instance order (the world excepted).</summary>
    public IReadOnlyList<BosLevelWorldElement> Elements { get; }

    /// <summary>Every drawn-class placement's outcome, in placement-list order.</summary>
    public IReadOnlyList<BosLevelWorldPlacementOutcome> Outcomes { get; }

    /// <summary>Builds the table of one read's parts (see the type remarks).</summary>
    /// <param name="parts">The level's parts.</param>
    /// <param name="cancellationToken">Checked between placements.</param>
    /// <returns>The table.</returns>
    public static BosLevelWorldElementTable Build(BosLevelSceneParts parts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var elements = new List<BosLevelWorldElement>();
        var outcomes = new List<BosLevelWorldPlacementOutcome>(parts.Objects.Outcomes.Count);
        var weaponsByActor = parts.Objects.Weapons.ToLookup(static weapon => weapon.Actor.Placement.Index);
        var platform = parts.Inputs.Level.Platform;
        foreach (var outcome in parts.Objects.Outcomes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = outcome.Placement.Index;
            var type = outcome.Placement.Record is { } record ? record.Type : outcome.Record?.Class ?? 0;
            if (!outcome.IsPlaced)
            {
                outcomes.Add(new BosLevelWorldPlacementOutcome(index, type, outcome.Kind, null, outcome.Reason));
                continue;
            }

            var id = ElementOf(outcome);
            outcomes.Add(new BosLevelWorldPlacementOutcome(index, type, outcome.Kind, id, null));
            elements.Add(Placed(outcome, id, weaponsByActor[index], platform));
        }

        foreach (var weapon in parts.Objects.DrawnWeapons)
        {
            cancellationToken.ThrowIfCancellationRequested();
            elements.Add(Weapon(weapon, platform));
        }

        if (parts.Ground.Document is not null)
        {
            elements.Add(Ground(parts.Ground));
        }

        return new BosLevelWorldElementTable(elements, outcomes);
    }

    /// <summary>An element's description by its identity.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="element">The element on success.</param>
    /// <returns>False for the world and for any identity the scene does not place.</returns>
    public bool TryGetElement(ulong elementId, [NotNullWhen(true)] out BosLevelWorldElement? element)
    {
        return _byId.TryGetValue(elementId, out element);
    }

    /// <summary>What the placed-object pass made of a drawn-class placement.</summary>
    /// <param name="placementIndex">The placement's index.</param>
    /// <param name="outcome">The outcome on success.</param>
    /// <returns>False for a placement of no drawn class.</returns>
    public bool TryGetOutcome(int placementIndex,
        [NotNullWhen(true)] out BosLevelWorldPlacementOutcome? outcome)
    {
        return _byPlacement.TryGetValue(placementIndex, out outcome);
    }

    /// <summary>A placed outcome's element identity: the actor family for class 0, the object family otherwise.</summary>
    /// <param name="outcome">A placed outcome.</param>
    /// <returns>The identity.</returns>
    public static ulong ElementOf(BosLevelSceneObjectOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.Record is { IsActor: true }
            ? BosLevelWorldIds.ActorElement(outcome.Placement.Index)
            : BosLevelWorldIds.ObjectElement(outcome.Placement.Index);
    }

    /// <summary>A placement's title: its name (the name its record is keyed by), else the record's key in hex.</summary>
    /// <param name="placement">The placement.</param>
    /// <param name="key">The record's key.</param>
    /// <returns>The title.</returns>
    public static string Title(BosPlacement placement, uint key)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return placement.Name is { Length: > 0 } name
            ? name
            : string.Create(CultureInfo.InvariantCulture, $"record 0x{key:X8}");
    }

    /// <summary>A record class with its name.</summary>
    /// <param name="type">The class.</param>
    /// <returns>The text.</returns>
    public static string ClassText(uint type)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{type} ({BosDataFile.DescribeType(type) ?? "unknown"})");
    }

    /// <summary>A placement's stored position.</summary>
    /// <param name="placement">The placement.</param>
    /// <returns>The text.</returns>
    public static string PositionText(BosPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return string.Create(CultureInfo.InvariantCulture,
            $"{placement.X:0.###}, {placement.Y:0.###}, {placement.Z:0.###}");
    }

    /// <summary>A placed object's stored angle and the angle it is drawn at (a quarter turn more).</summary>
    /// <param name="angle">The stored s16 binary angle.</param>
    /// <returns>The text.</returns>
    public static string AngleText(short angle)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{angle} stored, drawn at {BosLevelSceneObjectMatrix.Phi(angle) * 180.0 / Math.PI:0.##} degrees (the stored angle plus 0x4000, 0x00182420)");
    }

    private static BosLevelWorldElement Placed(BosLevelSceneObjectOutcome outcome, ulong id,
        IEnumerable<BosLevelSceneActorWeapon> weapons, BosPlatform platform)
    {
        var culture = CultureInfo.InvariantCulture;
        var record = outcome.Record!;
        var placement = outcome.Placement;
        var actor = record.IsActor;
        var rows = new List<KeyValuePair<string, string>>(20)
        {
            Row("Category", actor ? "Actor" : "Placed object"),
            Row("Class", ClassText(record.Class)),
            Row("Record", string.Create(culture, $"key 0x{record.Key:X8}, record {record.Index} of the level file")),
            Row("Placement", placement.Index.ToString(culture)),
            Row("Position (x, y, z)", PositionText(placement)),
            Row("Angle", AngleText(placement.Angle)),
            Row("Scale", ScaleText(record))
        };
        if (placement.Properties.Count > 0)
        {
            rows.Add(Row("Properties", string.Join("; ", placement.Properties)));
        }

        AddDocument(rows, outcome.Document!, record, platform);
        if (actor)
        {
            rows.Add(Row("Pose", PoseText(outcome.Pose)));
            var spawned = weapons.ToList();
            rows.Add(Row("Weapons", spawned.Count == 0 ? "none spawned" : string.Join("; ", spawned.Select(WeaponText))));
        }

        if (outcome.Anomaly is { } anomaly)
        {
            rows.Add(Row("Note", anomaly.Note));
        }

        rows.Add(Row("Lit", BosLevelWorldInspection.ObjectLighting));
        rows.Add(Row("Element ID", Hex(id)));
        return new BosLevelWorldElement(id, actor ? BosLevelWorldElementKind.Actor : BosLevelWorldElementKind.Object,
            placement.Index, Title(placement, record.Key), rows);
    }

    private static BosLevelWorldElement Weapon(BosLevelSceneActorWeapon weapon, BosPlatform platform)
    {
        var culture = CultureInfo.InvariantCulture;
        var actor = weapon.Actor;
        var record = weapon.Record!;
        var id = BosLevelWorldIds.WeaponElement(actor.Placement.Index, weapon.Choice.Slot);
        var wearer = ElementOf(actor);
        var rows = new List<KeyValuePair<string, string>>(16)
        {
            Row("Category", "Held weapon"),
            Row("Class", ClassText(record.Class)),
            Row("Record", string.Create(culture, $"key 0x{record.Key:X8}, record {record.Index} of the level file")),
            Row("Wearer", string.Create(culture,
                $"{Title(actor.Placement, actor.Record!.Key)} (placement {actor.Placement.Index}, element {Hex(wearer)})")),
            Row("Slot", string.Create(culture,
                $"{weapon.Choice.Slot}{(weapon.IsStanceWeapon ? ", the stance weapon (the first spawned)" : string.Empty)}")),
            Row("Hardpoint", HardpointText(weapon))
        };
        AddDocument(rows, weapon.Document!, record, platform);
        rows.Add(Row("Lit", BosLevelWorldInspection.ObjectLighting));
        rows.Add(Row("Element ID", Hex(id)));
        var title = string.Create(culture, $"{Title(actor.Placement, actor.Record!.Key)}: weapon 0x{record.Key:X8}");
        return new BosLevelWorldElement(id, BosLevelWorldElementKind.Weapon, actor.Placement.Index, title, rows);
    }

    private static BosLevelWorldElement Ground(BosLevelSceneGroundResult ground)
    {
        var culture = CultureInfo.InvariantCulture;
        var rows = new List<KeyValuePair<string, string>>(6)
        {
            Row("Category", "Ground (collision terraces)"),
            Row("Records", string.Create(culture,
                $"{ground.Records.Count} ground records, {ground.Drawn.Count()} drawn")),
            Row("Triangles", ground.GroundTriangles.ToString(culture)),
            Row("Shown", "the terraces the ground tables hold, one node per drawn record, in the scene.collision set, " +
                         "turned off by default (the Layers settings turn it on); the walk uses the engine's floor " +
                         "search and wall sweep over the same tables, not these meshes"),
            Row("Element ID", Hex(BosLevelWorldIds.GroundElement))
        };
        return new BosLevelWorldElement(BosLevelWorldIds.GroundElement, BosLevelWorldElementKind.Ground, -1,
            "Ground (collision terraces)", rows);
    }

    private static void AddDocument(List<KeyValuePair<string, string>> rows, BosLevelSceneObjectDocument document,
        BosLevelSceneObjectRecord record, BosPlatform platform)
    {
        var culture = CultureInfo.InvariantCulture;
        rows.Add(Row("Mesh", string.Create(culture, $"0x{document.MeshTag:X8} in {Home(document.MeshHome)}")));
        rows.Add(Row("Texture", document.TextureTag == 0
            ? "none (the record's +0x34 is 0)"
            : string.Create(culture, $"0x{document.TextureTag:X8} in {Home(document.TextureHome)}")));
        rows.Add(Row("Submeshes", string.Create(culture,
            $"{document.Submeshes}, hidden mask 0x{document.HiddenMask:X16} (+0x08), drawn mask 0x{document.DrawnMask:X16}")));
        rows.Add(Row("Alpha", AlphaText(document.Texture)));
        var alpha = document.Texture?.Alpha;
        rows.Add(Row("Depth write",
            DepthWriteText(platform, alpha?.Context.MeshFlags, record.Flags, alpha?.Mode ?? BosObjectAlphaMode.Opaque)));
    }

    /// <summary>
    ///     The "Depth write" row on either console: the PS2's (<see cref="DepthWriteText(ulong, BosObjectAlphaMode)" />,
    ///     from the record's <c>+0x08</c> bit 4), or the Xbox's (<see cref="XboxDepthWriteText" />, from the mesh's render
    ///     flags: the Xbox object draw 0x00077EA0 sets DEPTH_MASK 0 for flags &amp; 0x88, whatever bit 4 says).
    /// </summary>
    /// <param name="platform">The level's console.</param>
    /// <param name="renderFlags">
    ///     The Xbox mesh's <c>+0x10</c> render flags (the alpha context's), or null when the document has no texture binding.
    /// </param>
    /// <param name="flags">The record's u64 <c>+0x08</c>.</param>
    /// <param name="drawn">The alpha mode the document's material is drawn with.</param>
    /// <returns>The row's text.</returns>
    internal static string DepthWriteText(BosPlatform platform, int? renderFlags, ulong flags, BosObjectAlphaMode drawn)
    {
        return platform == BosPlatform.Xbox
            ? XboxDepthWriteText(renderFlags, flags, drawn)
            : DepthWriteText(flags, drawn);
    }

    /// <summary>
    ///     The Xbox's "Depth write" row: the viewer's half as on the PS2; the game's from the mesh's render flags. Flags
    ///     &amp; 0x88 draw with DEPTH_MASK 0 (default.xbe 0x0007814B..0x00078185), whatever the record's <c>+0x08</c> bit 4
    ///     says; any other mesh is drawn with the depth write the draw leaves on (Assumed: whether bit 4 reaches the Xbox's
    ///     draw is not read, <see cref="BosLevelSceneFormat.ObjectXboxAlphaRuleId" />). Without a texture binding the
    ///     render flags are not carried here, and the row says so.
    /// </summary>
    /// <param name="renderFlags">The Xbox mesh's render flags, or null.</param>
    /// <param name="flags">The record's u64 <c>+0x08</c>.</param>
    /// <param name="drawn">The alpha mode the document's material is drawn with.</param>
    /// <returns>The row's text.</returns>
    internal static string XboxDepthWriteText(int? renderFlags, ulong flags, BosObjectAlphaMode drawn)
    {
        var viewerWrites = drawn is BosObjectAlphaMode.Opaque or BosObjectAlphaMode.Mask;
        var viewer = viewerWrites
            ? "written: the " + drawn + " material writes depth"
            : "not written: the " + drawn + " material draws with no depth write";
        var bit4 = (flags & BosObjectAlpha.NoDepthWriteRecordFlag) == 0 ? "clear" : "set";
        if (renderFlags is not { } render)
        {
            return viewer + "; the game's follows the mesh's render flags (& 0x88: DEPTH_MASK 0), not carried for a " +
                   "document without a texture binding; +0x08 bit 4 " + bit4 + ", not read on the Xbox";
        }

        var hex = render.ToString("X2", CultureInfo.InvariantCulture);
        var gameWrites = !BosObjectAlpha.IsXboxAdditive(render);
        var game = gameWrites
            ? "the game writes it (Assumed: render flags 0x" + hex + " without 0x88 leave the depth write on; +0x08 " +
              "bit 4 " + bit4 + ", not read on the Xbox)"
            : "the game writes none (render flags 0x" + hex + " & 0x88: DEPTH_MASK 0, whatever +0x08 bit 4 says)";
        return viewer + "; " + game + (viewerWrites == gameWrites
            ? string.Empty
            : "; they differ, and a material cannot carry the game's depth write");
    }

    /// <summary>
    ///     The "Depth write" row: what the viewer draws, then what the game does. The drawn half follows the document's alpha
    ///     mode, because Shared writes depth for an Opaque or Mask material and none for a Blend or Additive one
    ///     (ScenePipelineResources: DepthWriteMask Zero for SceneAlphaMode.Blend or Additive, Shared pin 7cd2f98c); an
    ///     untextured document draws Opaque. The game's half is the record's <c>+0x08</c> bit 4
    ///     (<see cref="BosObjectAlpha.NoDepthWriteRecordFlag" />): set, the object draw writes no depth. A material carries
    ///     no depth-write state of its own, so where the halves differ the row says so (the 44 depth-writing Glowing
    ///     Radscorpion placements are Additive and drawn without one; a bit-4 record drawn Opaque or Mask is drawn with one).
    /// </summary>
    /// <param name="flags">The record's u64 <c>+0x08</c>.</param>
    /// <param name="drawn">The alpha mode the document's material is drawn with.</param>
    /// <returns>The row's text.</returns>
    internal static string DepthWriteText(ulong flags, BosObjectAlphaMode drawn)
    {
        var viewerWrites = drawn is BosObjectAlphaMode.Opaque or BosObjectAlphaMode.Mask;
        var gameWrites = (flags & BosObjectAlpha.NoDepthWriteRecordFlag) == 0;
        var viewer = viewerWrites
            ? "written: the " + drawn + " material writes depth"
            : "not written: the " + drawn + " material draws with no depth write";
        var game = gameWrites
            ? "the game writes it (+0x08 bit 4 clear)"
            : "the game writes none (+0x08 bit 4 set)";
        return viewer + "; " + game + (viewerWrites == gameWrites
            ? string.Empty
            : "; they differ, and a material cannot carry the game's depth write");
    }

    private static string ScaleText(BosLevelSceneObjectRecord record)
    {
        var culture = CultureInfo.InvariantCulture;
        var jitter = record.Jitter == 0f
            ? "no jitter"
            : string.Create(culture, $"jitter {record.Jitter:0.####} (not applied)");
        return string.Create(culture, $"{record.Scale:0.####} (stored {record.StoredScale:0.####}), {jitter}");
    }

    private static string AlphaText(BosLevelSceneObjectTexture? texture)
    {
        if (texture?.Alpha is not { } alpha)
        {
            return "untextured, drawn opaque" + (texture?.UntexturedReason is { } why ? " (" + why + ")" : string.Empty);
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"class {alpha.Context.Class} from {alpha.Context.ClassSource}, drawn {alpha.Mode}");
    }

    private static string PoseText(BosLevelSceneActorPose? pose)
    {
        var culture = CultureInfo.InvariantCulture;
        if (pose is null)
        {
            return "the bind pose (no rest pose resolved)";
        }

        if (pose.IsPosed)
        {
            var set = pose.Set?.ToString(culture) ?? "none";
            var slot = pose.Slot?.ToString(culture) ?? "none";
            return string.Create(culture,
                $"frame 0 of its rest animation 0x{pose.AnimationTag:X8} (stance {pose.Stance}, set {set}, slot {slot})");
        }

        if (pose.Kind == BosLevelSceneActorPoseKind.NoChannel)
        {
            return "the bind pose: the engine pushes no animation channel (the rest slot's tag is 0 or in no resident " +
                   "clump)" + (pose.Reason is { } reason ? "; " + reason : string.Empty);
        }

        return "the bind pose (fallback): " + (pose.Reason ?? "no reason recorded");
    }

    private static string WeaponText(BosLevelSceneActorWeapon weapon)
    {
        var culture = CultureInfo.InvariantCulture;
        var head = string.Create(culture, $"slot {weapon.Choice.Slot} record 0x{weapon.Choice.Hash:X8}");
        if (weapon.IsDrawn)
        {
            var id = BosLevelWorldIds.WeaponElement(weapon.Actor.Placement.Index, weapon.Choice.Slot);
            return head + ": drawn, " + HardpointText(weapon) + ", element " + Hex(id);
        }

        var reason = weapon.Reason ?? weapon.Kind.ToString();
        return weapon.Kind == BosLevelSceneActorWeaponKind.EmptyHardpoint
            ? head + ": not drawn, no instance and no marker (owner call O-7): " + reason
            : head + ": not drawn (" + weapon.Kind + "): " + reason;
    }

    private static string HardpointText(BosLevelSceneActorWeapon weapon)
    {
        var culture = CultureInfo.InvariantCulture;
        if (weapon.Hardpoint is not { } hardpoint)
        {
            return "none";
        }

        return hardpoint.UsesIdentity
            ? string.Create(culture, $"hardpoint {hardpoint.Index}, bone {hardpoint.Bone} (outside 0..63: the identity)")
            : string.Create(culture, $"hardpoint {hardpoint.Index}, bone {hardpoint.Bone}");
    }

    private static string Home(BosLevelSceneObjectHome? home)
    {
        return home is null
            ? "no resident clump"
            : string.Create(CultureInfo.InvariantCulture,
                $"{home.ClumpPath} (section at byte {home.Section.Offset}, {home.Section.Size} bytes)");
    }

    private static string Hex(ulong id)
    {
        return "0x" + id.ToString("X16", CultureInfo.InvariantCulture);
    }

    private static KeyValuePair<string, string> Row(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
