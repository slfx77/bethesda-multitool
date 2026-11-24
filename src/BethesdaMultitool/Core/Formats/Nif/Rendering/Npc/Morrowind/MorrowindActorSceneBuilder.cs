using System.Globalization;
using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>Why the scene builder left a planned part, or a shape, out of the scene; the actor is drawn.</summary>
internal enum MorrowindSceneSkipKind
{
    /// <summary>The loaded skeleton has no node of the slot's name: the slot is skipped (read, A R1.1, R5.4).</summary>
    SlotNodeMissing,

    /// <summary>
    ///     The part's NIF is not in the archives or does not parse: the slot is skipped (ours, ruling 3).
    /// </summary>
    PartModelMissing,

    /// <summary>A skinned part whose search found no skinned shape: nothing of it is drawn (read, A R2.6).</summary>
    NoShapeSelected,

    /// <summary>A skinned shape names a bone the skeleton lacks: the shape is skipped (ours; A R2.8 logs it).</summary>
    SkinJointMissing,

    /// <summary>
    ///     A planned light: not placed (owner decision O4 at its default; the record walk equips none, so a plan built
    ///     by the composer never holds one).
    /// </summary>
    LightNotPlaced
}

/// <summary>One skipped part or shape.</summary>
/// <param name="Kind">Why it was skipped.</param>
/// <param name="Subject">The node, model or "model:shape" it concerns.</param>
/// <param name="Label">
///     What a person would call the missing piece: the item's id for an item's part (the view shows the item's name),
///     the slot node's name for a skin, head or hair part, the shape's name for a creature's shape.
/// </param>
internal sealed record MorrowindSceneSkip(MorrowindSceneSkipKind Kind, string Subject, string Label);

/// <summary>The scene of a plan, or its refusal, and what was skipped while building it.</summary>
/// <param name="Scene">The scene; null when refused.</param>
/// <param name="Refusal">Why nothing is drawn; <see cref="MorrowindActorRefusal.None" /> when built.</param>
/// <param name="RefusalSubject">The path or id the refusal names.</param>
/// <param name="Skips">The parts and shapes left out, in plan order.</param>
internal sealed record MorrowindSceneBuild(
    GlbScene? Scene,
    MorrowindActorRefusal Refusal,
    string? RefusalSubject,
    IReadOnlyList<MorrowindSceneSkip> Skips)
{
    /// <summary>
    ///     The planned part that placed each mesh part of an NPC's <see cref="Scene" />, in mesh-part order (one entry
    ///     per mesh part); empty for a creature or a refusal. The portrait reads its head and chest slots here.
    /// </summary>
    internal IReadOnlyList<MorrowindPlannedPart> PartOwners { get; init; } = [];
}

/// <summary>
///     Builds the scene of a <see cref="MorrowindActorPlan" /> the way Morrowind.exe attaches the parts to the skeleton
///     (MW-ACTORS-READS A and B, confirmed by A-verify and B-verify; the Steam executable of 2026-6-15, none of it read
///     for the Xbox executable, whose row inherits these rules as inferred). Morrowind's own rules only: nothing here
///     goes through a Fallout or Oblivion actor planner; the NIF reader, the skeleton walk and the scene types are the
///     shared code every game uses.
///     <list type="bullet">
///         <item>
///             The skeleton is the plan's first skeleton file the archives hold (B R7-3; the x file first is ours,
///             B rule 3), at its stored node pose (measured: the Idle group's first frame for base_anim.nif and
///             base_animKnA.nif, ACTORS-MW-BODYPARTS M15; for base_anim_female.nif not measured, delta item 8).
///         </item>
///         <item>
///             None of the NPC skeleton's own geometry is drawn (inferred, B rule 4: every geometry is detached except
///             "Tri Shadow*", culled, and a "Tri Bounding Box", which no shipped skeleton holds).
///         </item>
///         <item>
///             The race scale enters at the skeleton root: its rotation times diag(W, W, H) (read, B R10-1 to R10-3);
///             skinned parts are skinned once from the scaled bones (read, B R10-5 and rule 11, the BMT equivalent of
///             the program's counter-scale); rigid parts inherit it. Creatures get none (read, B R10-4).
///         </item>
///         <item>
///             A part hangs under the PARENT of its slot node with the slot node's stored local translation and
///             rotation, not its scale; Weapon Bone and Shield Bone hang under the bone itself with identity (read,
///             A R1.2). A rigid part whose NIF root is a node has the root's translation, rotation and scale dropped
///             and the slot's written in their place (read: the per-use loader 0x4ef8d0 resets the root, 0x473ea0
///             writes N; on the left the root's scale is kept, an open read). A root that is a shape is wrapped by the
///             model loader in a new identity node (0x4ed6c0), which takes the slot's transform; the shape keeps its
///             own transform below it (read, MW-ACTORS-LEFT re-read; A R1.3's "keeps its own transform and hangs under
///             the parent" was wrong). In rows: S x K x N x P, a shape root S x N x P.
///         </item>
///         <item>
///             A rigid part on a left node (side 1) is mirrored: world = parent x N x diag(-1, 1, 1), translation not
///             mirrored (read, A R1.4 to R1.6); Shield Bone is side 0 (read, A R1.7). Its triangles' winding is
///             reversed (ours: the program gives the mirror node a stencil property whose meaning is not read, A R1.8,
///             A open 6).
///         </item>
///         <item>
///             A NIF with skinned geometry gives its slot only the skinned shapes found under its "Bip01" object by the
///             planned shape name and the suffix walk (read, A R2.1 to R2.8, <see cref="MorrowindPartNifTree" />);
///             without a "Bip01" object, the whole model unfiltered on its OWN bones under the slot node's parent,
///             its root counter-scaled (read, A R2.6, B R10-5); a NIF without skinned geometry, all of it (read,
///             A R2.2).
///         </item>
///         <item>
///             A missing slot node or part NIF skips that slot, counted with a label (read, A R1.1, R5.4; ours for
///             the missing NIF, ruling 3); only a missing skeleton, or a creature's missing model file, refuses. An
///             actor whose skeleton loaded but of which nothing could be drawn is refused with that reason of its
///             own (ours: the viewer cannot publish an empty scene).
///         </item>
///     </list>
/// </summary>
internal static class MorrowindActorSceneBuilder
{
    private const string WeaponBone = "Weapon Bone";
    private const string ShieldBone = "Shield Bone";
    private const int LeftSide = 1;
    private const float MinimumAxisLength = 1e-12f;

    /// <summary>The left side's mirror, diag(-1, 1, 1) (read, A R1.6).</summary>
    private static readonly Matrix4x4 MirrorX = Matrix4x4.CreateScale(-1f, 1f, 1f);

    /// <summary>Builds the plan's scene from the archives; a refused plan, or a missing skeleton, refuses.</summary>
    internal static MorrowindSceneBuild Build(MorrowindActorPlan plan, MeshArchiveSet meshArchives)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(meshArchives);
        if (plan.Refusal != MorrowindActorRefusal.None)
        {
            return new MorrowindSceneBuild(null, plan.Refusal, plan.RefusalSubject, []);
        }

        var skeletonFiles = plan.SkeletonFiles;
        if (skeletonFiles.Count == 0 && plan.SkeletonPath is { } single)
        {
            skeletonFiles = [single];
        }

        var skeleton = LoadFirst(skeletonFiles, meshArchives);
        if (skeleton is null)
        {
            return new MorrowindSceneBuild(null,
                plan.IsCreature ? MorrowindActorRefusal.PartModelNotFound : MorrowindActorRefusal.SkeletonNotFound,
                plan.SkeletonPath, []);
        }

        var extracted = NifExportExtractor.Extract(skeleton.Value.Data, skeleton.Value.Info);
        var skips = new List<MorrowindSceneSkip>();
        var owners = new List<MorrowindPlannedPart>();
        var scene = plan.IsCreature
            ? BuildCreature(extracted, plan.SkeletonPath ?? "", skips)
            : BuildNpc(plan, extracted, meshArchives, skips, owners);
        if (scene.MeshParts.Count == 0)
        {
            // Nothing to show although the skeleton (or the creature's model) loaded: its own reason, never a file
            // named as missing that was found (MW-ACTORS-VIEW fix B1). The skips say which parts were left out.
            return plan.IsCreature
                ? new MorrowindSceneBuild(null, MorrowindActorRefusal.CreatureNothingDrawable, null, skips)
                : new MorrowindSceneBuild(null, MorrowindActorRefusal.NoPartDrawable,
                    plan.Parts.Count.ToString(CultureInfo.InvariantCulture), skips);
        }

        return new MorrowindSceneBuild(scene, MorrowindActorRefusal.None, null, skips) { PartOwners = owners };
    }

    /// <summary>
    ///     The world of one rigid shape of a part (row vectors, as System.Numerics composes them; read: Morrowind.exe,
    ///     the model cache builder and the part attach, MW-ACTORS-LEFT re-read). With S the shape's own transform, K
    ///     the part file's nodes between the shape and its root, N <paramref name="slotLocal" />, P
    ///     <paramref name="parentWorld" /> and D = diag(-1, 1, 1):
    ///     <list type="bullet">
    ///         <item>a node root, right or unsided: S x K x N x P (its translation, rotation and scale dropped);</item>
    ///         <item>a node root, left: S x K x D x N x P (the root's scale kept: an open read);</item>
    ///         <item>a shape root, right or unsided: S x N x P;</item>
    ///         <item>a shape root, left: S x D x N x P.</item>
    ///     </list>
    ///     <paramref name="partRoot" /> is the stored local transform of the part NIF's root when that root is a node,
    ///     or null for a shape root: the model loader wraps such a root in a new identity node (0x4ed6c0), the
    ///     wrapper takes N and the shape keeps S below it. The program's test is on the file's FIRST top-level object:
    ///     a NiNode not named "Bip01" (any case) is the model, every other top-level object dropped; a NiNode named
    ///     "Bip01" is wrapped alone and keeps its own transform; anything else is wrapped with every top-level node
    ///     and geometry (read, 0x4ed6c0). Read and not exercised here: every part NIF of Morrowind.bsa's meshes\a, b, c
    ///     has one top-level object, and each of the 194 whose root is "Bip01" holds skinned geometry, so it never
    ///     comes here (Tribunal's and Bloodmoon's archives not counted); <see cref="MorrowindPartNifTree.RootIsNode" />
    ///     tests the type only. <paramref name="slotLocal" /> is the slot node's stored translation and rotation
    ///     (identity for Weapon Bone and Shield Bone, whose <paramref name="parentWorld" /> is the bone's own world,
    ///     A R1.2). <paramref name="mirror" /> inserts D in the slot frame (A R1.6): in column form world = parent x N
    ///     x D, translation not mirrored.
    /// </summary>
    internal static Matrix4x4 RigidPlacement(Matrix4x4 shapeWorld, Matrix4x4? partRoot, Matrix4x4 slotLocal,
        Matrix4x4 parentWorld, bool mirror)
    {
        var slot = RotationTranslation(slotLocal);
        var belowRoot = shapeWorld;
        if (partRoot is { } root)
        {
            // Read: the per-use loader resets the handed-out root to scale 1, identity and zero (0x4efb18..0x4efb50)
            // before the attach writes N (0x474160..0x474205), so the shape below the root is shape * inverse(root),
            // the root's scale dropped. On the left the mirror node copies the cached model's root scale: 1.0 unless
            // that model was only ever handed out as clones (two BODY records sharing one NIF), partly read: there
            // the root's scale is kept, as before (no NiNode root of Morrowind.bsa's meshes\a, b, c has a scale other
            // than 1, measured 0 of 1,100; Tribunal's and Bloodmoon's archives not counted). The slot's own scale
            // never enters: RotationTranslation(slotLocal) above.
            var removed = mirror ? RotationTranslation(root) : root;
            if (!Matrix4x4.Invert(removed, out var inverseRoot))
            {
                inverseRoot = Matrix4x4.Identity;
            }

            belowRoot = shapeWorld * inverseRoot;
        }

        // A shape root: its wrapper takes N exactly as a node root does, the shape's own transform S below it.
        return (mirror ? belowRoot * MirrorX : belowRoot) * slot * parentWorld;
    }

    /// <summary>
    ///     A matrix's rotation and translation without its scale: each of the three axis rows divided by its length (a
    ///     stored NetImmerse transform is a rotation, a uniform scale and a translation).
    /// </summary>
    internal static Matrix4x4 RotationTranslation(Matrix4x4 matrix)
    {
        var x = Unit(new Vector3(matrix.M11, matrix.M12, matrix.M13));
        var y = Unit(new Vector3(matrix.M21, matrix.M22, matrix.M23));
        var z = Unit(new Vector3(matrix.M31, matrix.M32, matrix.M33));
        return new Matrix4x4(
            x.X, x.Y, x.Z, 0f,
            y.X, y.Y, y.Z, 0f,
            z.X, z.Y, z.Z, 0f,
            matrix.M41, matrix.M42, matrix.M43, 1f);
    }

    private static Vector3 Unit(Vector3 axis)
    {
        var length = axis.Length();
        return length > MinimumAxisLength ? axis / length : axis;
    }

    /// <summary>
    ///     The skeleton nodes with the race scale entered at the root (read, B R10-2, R10-3: the root's rotation
    ///     becomes R x diag(W, W, H) in column form, the scale applied first in the root's own axes): every world
    ///     becomes world x inverse(root) x D x root and the root's local D x root; the other locals are unchanged. No
    ///     scale, or W and H both 1, returns the nodes as they are. The stored root of base_anim.nif is the identity
    ///     (measured, ACTORS-MW-BODYPARTS slot_transforms_mw.json), so the program's rebuilt root rotation (the
    ///     reference's, identity for a still: ours) and this form agree.
    /// </summary>
    internal static List<NifExportExtractor.ExtractedNode> ScaledNodes(
        IReadOnlyList<NifExportExtractor.ExtractedNode> nodes, MorrowindRaceScale? scale)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (scale is not { } race || (race.Width == 1f && race.Height == 1f) ||
            nodes.FirstOrDefault(node => node.ParentBlockIndex is null) is not { } root)
        {
            return [.. nodes];
        }

        var scaleMatrix = Matrix4x4.CreateScale(race.Width, race.Width, race.Height);
        var frame = Matrix4x4.Invert(root.WorldTransform, out var inverseRoot)
            ? inverseRoot * scaleMatrix * root.WorldTransform
            : scaleMatrix;
        var scaled = new List<NifExportExtractor.ExtractedNode>(nodes.Count);
        foreach (var node in nodes)
        {
            var world = node.WorldTransform * frame;
            scaled.Add(node with
            {
                WorldTransform = world,
                LocalTransform = node.ParentBlockIndex is null ? world : node.LocalTransform
            });
        }

        return scaled;
    }

    /// <summary>Reverses each triangle's winding (corners 1 and 2) of a mirrored rigid part (ours, A open 6).</summary>
    internal static void ReverseWinding(RenderableSubmesh submesh)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        var triangles = submesh.Triangles;
        for (var index = 0; index + 2 < triangles.Length; index += 3)
        {
            (triangles[index + 1], triangles[index + 2]) = (triangles[index + 2], triangles[index + 1]);
        }
    }

    /// <summary>
    ///     The NPC's skeleton and its planned parts in plan order; <paramref name="owners" /> receives, for every mesh
    ///     part added, the planned part that placed it.
    /// </summary>
    private static GlbScene BuildNpc(MorrowindActorPlan plan, NifExportExtractor.ExtractedScene skeleton,
        MeshArchiveSet meshArchives, List<MorrowindSceneSkip> skips, List<MorrowindPlannedPart> owners)
    {
        var nodes = ScaledNodes(skeleton.Nodes, plan.RaceScale);
        var scene = new GlbScene();
        var bones = NpcExportSceneBuilder.AddNodes(scene, nodes, GlbNodeKind.Skeleton);
        var nodesByName = new Dictionary<string, NifExportExtractor.ExtractedNode>(StringComparer.OrdinalIgnoreCase);
        var nodesByBlock = new Dictionary<int, NifExportExtractor.ExtractedNode>();
        foreach (var node in nodes)
        {
            nodesByBlock.TryAdd(node.BlockIndex, node);
            if (!string.IsNullOrWhiteSpace(node.LookupName))
            {
                nodesByName.TryAdd(node.LookupName, node);
            }
        }

        // A NIF one actor names for several slots (the race "Skins" NIF serves chest, hands, feet and tail,
        // ACTORS-MW-BODYPARTS M11) is read once per build.
        var loaded = new Dictionary<string, LoadedPart?>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in plan.Parts)
        {
            if (part.Source == MorrowindPartSource.Light)
            {
                skips.Add(new MorrowindSceneSkip(MorrowindSceneSkipKind.LightNotPlaced, part.ItemId ?? "",
                    Label(part)));
                continue;
            }

            if (!nodesByName.TryGetValue(part.NodeName, out var slotNode))
            {
                skips.Add(new MorrowindSceneSkip(MorrowindSceneSkipKind.SlotNodeMissing, part.NodeName, Label(part)));
                continue;
            }

            if (!loaded.TryGetValue(part.ModelPath, out var model))
            {
                model = LoadPart(part.ModelPath, meshArchives);
                loaded.Add(part.ModelPath, model);
            }

            if (model is null)
            {
                skips.Add(new MorrowindSceneSkip(MorrowindSceneSkipKind.PartModelMissing, part.ModelPath,
                    Label(part)));
                continue;
            }

            var (slotLocal, parentWorld) = Attachment(slotNode, nodesByBlock);
            var first = scene.MeshParts.Count;
            if (model.Tree.HasSkinnedGeometry)
            {
                AddSkinnedPart(scene, part, model, parentWorld, plan.RaceScale, bones, skips);
            }
            else
            {
                AddRigidPart(scene, part, model, slotLocal, parentWorld, part.Side == LeftSide);
            }

            for (var added = first; added < scene.MeshParts.Count; added++)
            {
                owners.Add(part);
            }
        }

        return scene;
    }

    /// <summary>
    ///     A creature is its one NIF at its stored pose: its nodes, its skinned shapes bound to its own bones and its
    ///     rigid shapes under their own nodes, as the raw-NIF scene draws it (ours: creature skeleton files are not
    ///     part of the reads); the shapes the program hides by name are left out (read, B rule 5; the "Tri EditorMa"
    ///     rule of an "MRK" model is narrower than the shared extractor's, which drops every "EditorMarker" shape).
    /// </summary>
    private static GlbScene BuildCreature(NifExportExtractor.ExtractedScene model, string modelPath,
        List<MorrowindSceneSkip> skips)
    {
        var scene = new GlbScene();
        var (byName, byBlock) = NifExportSceneBuilder.AddNodes(scene, model.Nodes);
        foreach (var part in model.MeshParts)
        {
            if (MorrowindSlotTable.IsCreatureShapeHiddenByName(part.Name))
            {
                continue;
            }

            var submesh = RenderableSubmeshCloner.DeepClone(part.Submesh);
            submesh.SourceNifPath = modelPath;
            if (part.Skin is not null)
            {
                if (!NifExportSceneBuilder.TryCreateSkinBinding(part.Skin, byName, byBlock, out var binding))
                {
                    skips.Add(new MorrowindSceneSkip(MorrowindSceneSkipKind.SkinJointMissing,
                        modelPath + ":" + part.Name, part.Name));
                    continue;
                }

                scene.MeshParts.Add(new GlbMeshPart { Name = part.Name, Submesh = submesh, Skin = binding });
                continue;
            }

            var parent = part.ParentNodeBlockIndex is { } parentBlock &&
                         byBlock.TryGetValue(parentBlock, out var parentNode)
                ? parentNode
                : GlbScene.RootNodeIndex;
            var nodeIndex = scene.AddNode($"{part.Name}_{part.Submesh.SourceBlockIndex}", parent,
                part.ShapeLocalTransform, part.ShapeWorldTransform, GlbNodeKind.Attachment, part.Name,
                part.Submesh.SourceBlockIndex);
            scene.MeshParts.Add(new GlbMeshPart { Name = part.Name, NodeIndex = nodeIndex, Submesh = submesh });
        }

        return scene;
    }

    /// <summary>
    ///     A R2.1 to R2.8 (read): the skinned shapes the part gives its slot, bound by bone name to the skeleton.
    ///     Without a "Bip01" object (<see cref="AddWholeSkinnedPart" />) the whole model instead (A R2.6).
    /// </summary>
    private static void AddSkinnedPart(GlbScene scene, MorrowindPlannedPart part, LoadedPart model,
        Matrix4x4 parentWorld, MorrowindRaceScale? raceScale, Dictionary<string, int> bones,
        List<MorrowindSceneSkip> skips)
    {
        var start = model.Tree.FindObject(MorrowindPartNifTree.SearchRootName);
        if (start < 0)
        {
            AddWholeSkinnedPart(scene, part, model, parentWorld, raceScale, skips);
            return;
        }

        var skipsBefore = skips.Count;
        var added = 0;
        foreach (var block in model.Tree.SelectSkinnedShapes(start, part.ShapeName))
        {
            // A selected shape the extractor dropped (APP_CULLED, or no drawable data) has no extracted part.
            var shape = model.Scene.MeshParts.FirstOrDefault(candidate => candidate.Submesh.SourceBlockIndex == block);
            if (shape?.Skin is not null && AddSkinnedShape(scene, part, shape, bones, skips))
            {
                added++;
            }
        }

        if (added == 0 && skips.Count == skipsBefore)
        {
            skips.Add(new MorrowindSceneSkip(MorrowindSceneSkipKind.NoShapeSelected,
                part.ModelPath + ":" + part.ShapeName, Label(part)));
        }
    }

    /// <summary>
    ///     Read, A R2.6 (A-verify, 0x4a1875) and B R10-5: a skinned part NIF with no "Bip01" object is returned whole,
    ///     unfiltered, with no translation or rotation overwrite; its skins stay on the part's OWN bones (the rebind by
    ///     name of A R2.8 is on the matched-shape path only); it hangs under the slot node's parent; and, being a
    ///     skinned part, its root takes the counter-scale diag(1/W, 1/W, 1/H). In row vectors the root's world is C x
    ///     root local x parent world, and every other node and rigid shape of the part follows its root. No shipped
    ///     BODY NIF is in this case (all 1,033 skinned shapes of Morrowind.bsa hang under "Bip01", measured); a
    ///     plugin's can be.
    /// </summary>
    private static void AddWholeSkinnedPart(GlbScene scene, MorrowindPlannedPart part, LoadedPart model,
        Matrix4x4 parentWorld, MorrowindRaceScale? raceScale, List<MorrowindSceneSkip> skips)
    {
        var rootWorld = model.Scene.Nodes.FirstOrDefault(node => node.BlockIndex == model.Tree.Root)
            ?.WorldTransform ?? Matrix4x4.Identity;
        if (!Matrix4x4.Invert(rootWorld, out var inverseRoot))
        {
            inverseRoot = Matrix4x4.Identity;
        }

        var frame = inverseRoot * CounterScale(raceScale) * rootWorld * parentWorld;
        var nodes = model.Scene.Nodes.Select(node =>
        {
            var world = node.WorldTransform * frame;
            return node with
            {
                WorldTransform = world,
                LocalTransform = node.ParentBlockIndex is null ? world : node.LocalTransform
            };
        }).ToList();
        var (byName, byBlock) = NifExportSceneBuilder.AddNodes(scene, nodes, GlbNodeKind.Attachment);
        foreach (var shape in model.Scene.MeshParts)
        {
            if (shape.Skin is null)
            {
                NpcExportSceneBuilder.AddExtractedRigidPart(scene, shape, shape.ShapeWorldTransform * frame,
                    part.ModelPath, part.NodeName);
                continue;
            }

            if (!NifExportSceneBuilder.TryCreateSkinBinding(shape.Skin, byName, byBlock, out var binding))
            {
                skips.Add(new MorrowindSceneSkip(MorrowindSceneSkipKind.SkinJointMissing,
                    part.ModelPath + ":" + shape.Name, Label(part)));
                continue;
            }

            var submesh = RenderableSubmeshCloner.DeepClone(shape.Submesh);
            submesh.SourceNifPath = part.ModelPath;
            scene.MeshParts.Add(new GlbMeshPart { Name = shape.Name, Submesh = submesh, Skin = binding });
        }
    }

    /// <summary>
    ///     B R10-5 (read): diag(1/W, 1/W, 1/H) when W or H differs from 1.0 (an exact compare, as the program's); else,
    ///     or with no race scale, the identity.
    /// </summary>
    internal static Matrix4x4 CounterScale(MorrowindRaceScale? raceScale)
    {
        return raceScale is { } race && (race.Width != 1f || race.Height != 1f) && race.Width != 0f &&
               race.Height != 0f
            ? Matrix4x4.CreateScale(1f / race.Width, 1f / race.Width, 1f / race.Height)
            : Matrix4x4.Identity;
    }

    /// <summary>The label of a planned part's skip: the item's id, else the slot node's name.</summary>
    private static string Label(MorrowindPlannedPart part)
    {
        return string.IsNullOrEmpty(part.ItemId) ? part.NodeName : part.ItemId;
    }

    private static bool AddSkinnedShape(GlbScene scene, MorrowindPlannedPart part,
        NifExportExtractor.ExtractedMeshPart shape, Dictionary<string, int> bones, List<MorrowindSceneSkip> skips)
    {
        if (shape.Skin!.BoneNames.Any(bone => !bones.ContainsKey(bone)))
        {
            skips.Add(new MorrowindSceneSkip(MorrowindSceneSkipKind.SkinJointMissing,
                part.ModelPath + ":" + shape.Name, Label(part)));
            return false;
        }

        NpcExportSceneBuilder.AddSkinnedPart(scene, shape, bones, part.ModelPath);
        return true;
    }

    private static void AddRigidPart(GlbScene scene, MorrowindPlannedPart part, LoadedPart model,
        Matrix4x4 slotLocal, Matrix4x4 parentWorld, bool mirror)
    {
        Matrix4x4? root = model.Tree.RootIsNode
            ? model.Scene.Nodes.FirstOrDefault(node => node.BlockIndex == model.Tree.Root)?.LocalTransform
            : null;
        foreach (var shape in model.Scene.MeshParts)
        {
            var world = RigidPlacement(shape.ShapeWorldTransform, root, slotLocal, parentWorld, mirror);
            NpcExportSceneBuilder.AddExtractedRigidPart(scene, shape, world, part.ModelPath, part.NodeName);
            if (mirror)
            {
                ReverseWinding(scene.MeshParts[^1].Submesh);
            }
        }
    }

    /// <summary>
    ///     A R1.2 (read): where a slot's part hangs. Weapon Bone and Shield Bone: the bone itself, with identity; every
    ///     other slot node: its parent, with the node's own stored translation and rotation (its scale left out by
    ///     <see cref="RigidPlacement" />). A node without a parent hangs under the scene root.
    /// </summary>
    private static (Matrix4x4 SlotLocal, Matrix4x4 ParentWorld) Attachment(NifExportExtractor.ExtractedNode slotNode,
        Dictionary<int, NifExportExtractor.ExtractedNode> nodesByBlock)
    {
        if (string.Equals(slotNode.LookupName, WeaponBone, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(slotNode.LookupName, ShieldBone, StringComparison.OrdinalIgnoreCase))
        {
            return (Matrix4x4.Identity, slotNode.WorldTransform);
        }

        var parentWorld = slotNode.ParentBlockIndex is { } parentBlock &&
                          nodesByBlock.TryGetValue(parentBlock, out var parent)
            ? parent.WorldTransform
            : Matrix4x4.Identity;
        return (slotNode.LocalTransform, parentWorld);
    }

    private static (byte[] Data, NifInfo Info)? LoadFirst(IReadOnlyList<string> paths, MeshArchiveSet meshArchives)
    {
        foreach (var path in paths)
        {
            if (meshArchives.TryResolvePath(path, out _, out _) &&
                NpcMeshHelpers.LoadNifRawFromBsa(path, meshArchives) is { } raw)
            {
                return raw;
            }
        }

        return null;
    }

    private static LoadedPart? LoadPart(string modelPath, MeshArchiveSet meshArchives)
    {
        if (modelPath.Length == 0 || LoadFirst([modelPath], meshArchives) is not { } raw)
        {
            return null;
        }

        return new LoadedPart(new MorrowindPartNifTree(raw.Data, raw.Info),
            NifExportExtractor.Extract(raw.Data, raw.Info));
    }

    /// <summary>One part NIF read once per build: its tree and its extracted nodes and shapes.</summary>
    private sealed record LoadedPart(MorrowindPartNifTree Tree, NifExportExtractor.ExtractedScene Scene);
}
