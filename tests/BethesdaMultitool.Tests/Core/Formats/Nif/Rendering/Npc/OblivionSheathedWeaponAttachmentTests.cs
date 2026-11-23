using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     An Oblivion actor stands as the game's standing actor does (Oblivion.exe, read and checked by a second reader):
///     the body plays the plain idle and the weapon hangs SHEATHED from the node its model root's Prn names, the root
///     reset to the identity with its scale kept, the "Scb" object hung beside it with its own local transform, a
///     staff and a bow turned as 00656270 turns them, and a model with no usable Prn parent hung whole from "Weapon"
///     ("Torch" for a bow). Hand-laid TES4 blocks (inline strings, BS 11); the root carries a NON-identity transform
///     (translation 1, 2, 3, a quarter turn about Z, scale 2) so the reset can be seen, and Scb its own translation.
/// </summary>
public sealed class OblivionSheathedWeaponAttachmentTests
{
    private const float BowTurn = 0.116465814f;
    private const float BowYOffset = 26.726f;
    private const int ScabbardShapeBlock = 4;

    /// <summary>The root's authored local transform, hand-written from the fixture bytes (row-vector form).</summary>
    private static readonly Matrix4x4 RootLocal = new(
        0f, 2f, 0f, 0f,
        -2f, 0f, 0f, 0f,
        0f, 0f, 2f, 0f,
        1f, 2f, 3f, 1f);

    private static readonly Matrix4x4 ScabbardLocal = Matrix4x4.CreateTranslation(0f, 0f, 5f);

    private static readonly Matrix4x4 SideWorld =
        Matrix4x4.CreateRotationZ(0.5f) * Matrix4x4.CreateTranslation(-10f, 4f, 60f);

    private static readonly Matrix4x4 BackWorld =
        Matrix4x4.CreateRotationY(0.3f) * Matrix4x4.CreateTranslation(0f, -8f, 90f);

    private static readonly Matrix4x4 WeaponWorld =
        Matrix4x4.CreateRotationX(1.1f) * Matrix4x4.CreateTranslation(20f, 6f, 70f);

    private static readonly Matrix4x4 TorchWorld =
        Matrix4x4.CreateRotationY(-0.7f) * Matrix4x4.CreateTranslation(-20f, 6f, 70f);

    private static readonly Matrix4x4 ActorRootWorld = Matrix4x4.CreateTranslation(3f, 3f, 3f);

    /// <summary>The blade transform the reviewer recomputed independently (review/recompute.py).</summary>
    private static readonly Matrix4x4 ReviewedBlade = new(
        0.47943f, -0.87758f, 0f, 0f,
        0.87758f, 0.47943f, 0f, 0f,
        0f, 0f, 1f, 0f,
        -12.23459f, 3.91873f, 57f, 1f);

    /// <summary>The scabbard transform the reviewer recomputed independently (review/recompute.py).</summary>
    private static readonly Matrix4x4 ReviewedScabbard = new(
        0.23971f, -0.43879f, 0f, 0f,
        0.43879f, 0.23971f, 0f, 0f,
        0f, 0f, 0.5f, 0f,
        -11.1173f, 3.95937f, 58.5f, 1f);

    /// <summary>
    ///     For each Oblivion weapon family, TOGETHER: the body's idle (null: the skeleton folder's idle.kf), the node
    ///     the weapon hangs from (its Prn node, never "Weapon") and the bone it follows during the idle.
    /// </summary>
    [Theory]
    [InlineData(WeaponType.OneHandMelee, "onehandidle.kf", "SideWeapon", true)]
    [InlineData(WeaponType.OneHandMelee, "onehandidle.kf", "SideWeapon", false)]
    [InlineData(WeaponType.TwoHandMelee, "twohandidle.kf", "BackWeapon", false)]
    [InlineData(WeaponType.TwoHandHandle, "staffidle.kf", "BackWeapon", false)]
    [InlineData(WeaponType.TwoHandRifle, "bowidle.kf", "BackWeapon", false)]
    internal void EachFamilyStandsSheathedOnItsPrnNodeWithThePlainIdle(WeaponType type, string drawnIdle,
        string prn, bool scabbard)
    {
        var appearance = new NpcAppearance { Game = BethesdaGame.Oblivion, WeaponVisual = Weapon(type, drawnIdle) };
        var (data, info) = CreateWeapon(prn, scabbard: scabbard);

        var body = NpcCompositionPlanner.ResolveBodyPoseKfPath(appearance, new NpcCompositionOptions());
        var plan = OblivionSheathedWeaponAttachment.CreatePlan(appearance.WeaponVisual, Bones(), data, info);

        Assert.Equal<(string?, string?, string?)>((null, prn, prn),
            (body, plan.AttachmentNodeName, plan.FollowBoneName));
    }

    /// <summary>The blade sits on SideWeapon root reset: rotation identity, translation zero, scale 2.</summary>
    [Fact]
    public void OneHandRootIsResetOnItsPrnNodeKeepingItsScale()
    {
        var (data, info) = CreateWeapon("SideWeapon", scabbard: true);

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.OneHandMelee), Bones(), data, info);

        Assert.True(plan.IsOblivionSheathed);
        MatrixAssert.Equal(Matrix4x4.CreateScale(2f) * SideWorld,
            RootLocal * Required(plan.MainAttachmentTransform));
        MatrixAssert.Equal(ReviewedBlade, Required(plan.MainAttachmentTransform));
    }

    /// <summary>The Scb shapes are a separate piece on the same node, keeping Scb's own local transform.</summary>
    [Fact]
    public void ScabbardIsDrawnSeparatelyOnTheSameNode()
    {
        var (data, info) = CreateWeapon("SideWeapon", scabbard: true);

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.OneHandMelee), Bones(), data, info);

        Assert.Equal(ScabbardShapeBlock, Assert.Single(plan.ScabbardShapeIndices ?? []));
        Assert.Equal(ScabbardShapeBlock, Assert.Single(plan.MainWeaponExcludedShapes ?? []));
        Assert.Equal("SideWeapon", plan.AttachmentNodeName);
        MatrixAssert.Equal(ScabbardLocal * SideWorld,
            ScabbardLocal * RootLocal * Required(plan.ScabbardAttachmentTransform));
        MatrixAssert.Equal(ReviewedScabbard, Required(plan.ScabbardAttachmentTransform));
    }

    /// <summary>A sheathed staff turns half a turn about X on its node (00A449C0 = pi).</summary>
    [Fact]
    public void StaffTurnsHalfATurnAboutX()
    {
        var (data, info) = CreateWeapon("BackWeapon");

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.TwoHandHandle), Bones(), data,
            info);

        var halfTurn = new Matrix4x4(
            1f, 0f, 0f, 0f,
            0f, -1f, 0f, 0f,
            0f, 0f, -1f, 0f,
            0f, 0f, 0f, 1f);
        MatrixAssert.Equal(Matrix4x4.CreateScale(2f) * halfTurn * BackWorld,
            RootLocal * Required(plan.MainAttachmentTransform));
    }

    /// <summary>A sheathed bow turns 0.116465814 rad about X and moves (0, 26.726, 0) on its node.</summary>
    [Fact]
    public void BowTurnsAndMovesOnItsNode()
    {
        var (data, info) = CreateWeapon("BackWeapon");

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.TwoHandRifle), Bones(), data, info);

        MatrixAssert.Equal(
            Matrix4x4.CreateScale(2f) * BowLocal() * BackWorld,
            RootLocal * Required(plan.MainAttachmentTransform));
    }

    /// <summary>
    ///     The read's numbers: 0070FD30's rows (1 0 0 / 0 c s / 0 -s c) stored transposed, pi for the staff,
    ///     0.116465814 and (0, 26.726, 0) for the bow, the identity for every other family; the scale is kept.
    /// </summary>
    [Fact]
    public void SheathedRootLocalPinsTheReadNumbers()
    {
        var staff = OblivionSheathedWeaponAttachment.ResolveSheathedRootLocal(WeaponType.TwoHandHandle, 1f);
        var bow = OblivionSheathedWeaponAttachment.ResolveSheathedRootLocal(WeaponType.TwoHandRifle, 1f);
        var sword = OblivionSheathedWeaponAttachment.ResolveSheathedRootLocal(WeaponType.OneHandMelee, 3f);

        Assert.Equal(-1f, staff.M22, 1e-6f);
        Assert.Equal(-1f, staff.M33, 1e-6f);
        Assert.Equal(Vector3.Zero, staff.Translation);
        Assert.Equal(MathF.Cos(BowTurn), bow.M22, 1e-6f);
        Assert.Equal(-MathF.Sin(BowTurn), bow.M23, 1e-6f);
        Assert.Equal(MathF.Sin(BowTurn), bow.M32, 1e-6f);
        Assert.Equal(MathF.Cos(BowTurn), bow.M33, 1e-6f);
        Assert.Equal(new Vector3(0f, BowYOffset, 0f), bow.Translation);
        Assert.Equal(Matrix4x4.CreateScale(3f), sword);
    }

    /// <summary>
    ///     No Prn (INFERRED for a near actor; see the production class): the whole model, scabbard included,
    ///     on the type's sheath node with the root reset.
    /// </summary>
    [Fact]
    public void NoPrnHangsTheWholeModelOnTheSheathNode()
    {
        var (data, info) = CreateWeapon("SideWeapon", extraName: "UPB", scabbard: true);

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.OneHandMelee), Bones(), data, info);

        AssertWholeModelOn(plan, "SideWeapon", Matrix4x4.CreateScale(2f) * SideWorld);
    }

    /// <summary>A Prn that is not a NiStringExtraData leaves the model without a parent: the sheath node.</summary>
    [Fact]
    public void NonStringPrnHangsTheWholeModelOnTheSheathNode()
    {
        var (data, info) = CreateWeapon("SideWeapon", scabbard: true);
        info.Blocks[1].TypeName = "NiIntegerExtraData";

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.OneHandMelee), Bones(), data, info);

        AssertWholeModelOn(plan, "SideWeapon", Matrix4x4.CreateScale(2f) * SideWorld);
    }

    /// <summary>A Prn parent the skeleton lacks, or names only in another case: the whole model, sheath node.</summary>
    /// <param name="prn">The Prn value.</param>
    [Theory]
    [InlineData("SideWeaponX")]
    [InlineData("sideweapon")]
    public void MissingPrnParentHangsTheWholeModelOnTheSheathNode(string prn)
    {
        var (data, info) = CreateWeapon(prn, scabbard: true);

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.OneHandMelee), Bones(), data, info);

        AssertWholeModelOn(plan, "SideWeapon", Matrix4x4.CreateScale(2f) * SideWorld);
    }

    /// <summary>A bow with no usable Prn parent: BackWeapon, turned and moved there as a sheathed bow is.</summary>
    [Fact]
    public void BowWithoutPrnHangsOnBackWeaponTurned()
    {
        var (data, info) = CreateWeapon("BackWeapon", extraName: "UPB");

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.TwoHandRifle), Bones(), data, info);

        AssertWholeModelOn(plan, "BackWeapon", Matrix4x4.CreateScale(2f) * BowLocal() * BackWorld);
    }

    /// <summary>No usable Prn and no sheath node: "Weapon" ("Torch" for a bow), reset only, no turn.</summary>
    /// <param name="type">The weapon type.</param>
    /// <param name="sheath">The sheath node removed from the skeleton.</param>
    /// <param name="slot">The slot node expected.</param>
    [Theory]
    [InlineData(WeaponType.OneHandMelee, "SideWeapon", "Weapon")]
    [InlineData(WeaponType.TwoHandRifle, "BackWeapon", "Torch")]
    internal void NoSheathNodeHangsTheWholeModelOnTheSlotNode(WeaponType type, string sheath, string slot)
    {
        var (data, info) = CreateWeapon(sheath, extraName: "UPB");
        var bones = Bones();
        bones.Remove(sheath);

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(type), bones, data, info);

        AssertWholeModelOn(plan, slot, Matrix4x4.CreateScale(2f) * bones[slot]);
    }

    /// <summary>With no sheath node and no slot node either, the whole model hangs from the actor root.</summary>
    [Fact]
    public void NoSlotNodeHangsTheWholeModelOnTheActorRoot()
    {
        var (data, info) = CreateWeapon("SideWeapon", extraName: "UPB");
        var bones = Bones();
        bones.Remove("SideWeapon");
        bones.Remove("Weapon");

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.OneHandMelee), bones, data, info);

        Assert.Equal(NifGeometryExtractor.RootTransformKey, plan.AttachmentNodeName);
        Assert.Null(plan.FollowBoneName);
        MatrixAssert.Equal(Matrix4x4.CreateScale(2f) * ActorRootWorld,
            RootLocal * Required(plan.MainAttachmentTransform));
    }

    /// <summary>
    ///     A bow whose Prn names SideWeapon is not child 0 of its type's sheath node (BackWeapon): reset only, no turn
    ///     and no offset (INFERRED, see OblivionSheathedWeaponAttachment).
    /// </summary>
    [Fact]
    public void BowOnAnotherNodeIsResetWithoutTheTurn()
    {
        var (data, info) = CreateWeapon("SideWeapon");

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.TwoHandRifle), Bones(), data, info);

        Assert.Equal("SideWeapon", plan.AttachmentNodeName);
        MatrixAssert.Equal(Matrix4x4.CreateScale(2f) * SideWorld, RootLocal * Required(plan.MainAttachmentTransform));
    }

    /// <summary>
    ///     Through the planner's own weapon step (NpcCompositionPlanner.BuildWeaponPlan) for an Oblivion actor, from a
    ///     loose synthetic NIF the archive set reads: TOGETHER the body idle (null: the plain idle), the node, the
    ///     follow bone and the scabbard shape excluded from the blade's. The skeleton is a hand-made composition (the
    ///     planner's skeleton step needs a skeleton NIF and idle KF); the shapes carry no geometry, so
    ///     ExtractPlacedModels and the two drawing branches stay with the opt-in retail tests.
    /// </summary>
    [Fact]
    public void PlannerWeaponStepPlansTheSheathedWeapon()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var weapon = Weapon(WeaponType.OneHandMelee, "onehandidle.kf");
        var file = Path.Combine(directory.Path, weapon.MeshPath!.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, CreateWeaponFile());
        using var archives = MeshArchiveSet.Open(new AssetSourcePlan(
            [new AssetMount(directory.Path, AssetMountKind.LooseDirectory, "fixture")]));
        var appearance = new NpcAppearance { Game = BethesdaGame.Oblivion, WeaponVisual = weapon };
        var skeleton = new NpcSkeletonComposition
        {
            SkeletonNifPath = @"meshes\characters\_male\skeleton.nif",
            BodySkinningBones = Bones(),
            WeaponAttachmentBones = Bones()
        };
        var options = new NpcCompositionOptions();

        var body = NpcCompositionPlanner.ResolveBodyPoseKfPath(appearance, options);
        var plan = NpcCompositionPlanner.BuildWeaponPlan(appearance, archives, skeleton, options);

        Assert.NotNull(plan);
        Assert.Equal<(string?, string?, string?, int)>((null, "SideWeapon", "SideWeapon", ScabbardShapeBlock),
            (body, plan.AttachmentNodeName, plan.FollowBoneName, Assert.Single(plan.MainWeaponExcludedShapes ?? [])));
        MatrixAssert.Equal(ReviewedBlade, Required(plan.MainAttachmentTransform));
    }

    /// <summary>The game never attaches a skinned weapon model (004799E4).</summary>
    [Fact]
    public void SkinnedWeaponIsNotAttached()
    {
        var (data, info) = CreateWeapon("SideWeapon", skinnedBlade: true);

        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.OneHandMelee), Bones(), data, info);

        Assert.Null(plan.MainAttachmentTransform);
        Assert.Contains("skinned", plan.AttachmentOmitReason ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>The sheathed route is Oblivion's only: Fallout 3, New Vegas, Skyrim, Morrowind keep theirs.</summary>
    [Fact]
    public void OnlyOblivionTakesTheSheathedRoute()
    {
        Assert.True(OblivionSheathedWeaponAttachment.AppliesTo(BethesdaGame.Oblivion));
        Assert.False(OblivionSheathedWeaponAttachment.AppliesTo(BethesdaGame.Fallout3));
        Assert.False(OblivionSheathedWeaponAttachment.AppliesTo(BethesdaGame.FalloutNewVegas));
        Assert.False(OblivionSheathedWeaponAttachment.AppliesTo(BethesdaGame.Skyrim));
        Assert.False(OblivionSheathedWeaponAttachment.AppliesTo(BethesdaGame.Morrowind));
    }

    private static Matrix4x4 Required(Matrix4x4? transform)
    {
        Assert.True(transform.HasValue, "The plan places no transform.");
        return transform.Value;
    }

    /// <summary>The whole model (no scabbard split) on <paramref name="node" />, its root at the given world.</summary>
    private static void AssertWholeModelOn(NpcWeaponCompositionPlan plan, string node, Matrix4x4 expectedRootWorld)
    {
        Assert.Equal(node, plan.AttachmentNodeName);
        Assert.Equal(node, plan.FollowBoneName);
        Assert.Null(plan.ScabbardShapeIndices);
        Assert.Null(plan.MainWeaponExcludedShapes);
        MatrixAssert.Equal(expectedRootWorld, RootLocal * Required(plan.MainAttachmentTransform));
    }

    private static Matrix4x4 BowLocal()
    {
        var cosine = MathF.Cos(BowTurn);
        var sine = MathF.Sin(BowTurn);
        return new Matrix4x4(
            1f, 0f, 0f, 0f,
            0f, cosine, -sine, 0f,
            0f, sine, cosine, 0f,
            0f, BowYOffset, 0f, 1f);
    }

    internal static WeaponVisual Weapon(WeaponType type, string? drawnIdle = null) => new()
    {
        IsVisible = true,
        WeaponType = type,
        AttachmentMode = WeaponAttachmentMode.HolsterPose,
        MeshPath = @"meshes\weapons\synthetic\weapon.nif",
        AttachmentPoseKfPath = drawnIdle
    };

    internal static Dictionary<string, Matrix4x4> Bones() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["SideWeapon"] = SideWorld,
        ["BackWeapon"] = BackWorld,
        ["Weapon"] = WeaponWorld,
        ["Torch"] = TorchWorld,
        [NifGeometryExtractor.RootTransformKey] = ActorRootWorld
    };

    /// <summary>
    ///     The five objects of <see cref="CreateWeapon" /> with a scabbard, as a whole 20.2.0.7 file (BS 11, string
    ///     table names) NifParser reads: 0 the root, 1 the Prn string "SideWeapon", 2 the blade shape, 3 the Scb node,
    ///     4 Scb:0.
    /// </summary>
    private static byte[] CreateWeaponFile()
    {
        var builder = new NifTestFileBuilder(bigEndian: false, bsVersion: 11u);
        var rootName = builder.AddString("Weapon Root");
        var prnName = builder.AddString("Prn");
        var prnValue = builder.AddString("SideWeapon");
        var bladeName = builder.AddString("Blade:0");
        var scabbardName = builder.AddString("Scb");
        var scabbardShapeName = builder.AddString("Scb:0");
        builder.AddBlock("NiNode", w =>
        {
            AvObject(w, rootName, 1, 1f, 2f, 3f, 0f, -1f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 2f);
            w.U32(2u).Ref(2).Ref(3).U32(0u);
        });
        builder.AddBlock("NiStringExtraData", w => w.StringIndex(prnName).StringIndex(prnValue));
        builder.AddBlock("NiTriShape", w => Shape(w, bladeName));
        builder.AddBlock("NiNode", w =>
        {
            AvObject(w, scabbardName, -1, 0f, 0f, 5f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 1f);
            w.U32(1u).Ref(ScabbardShapeBlock).U32(0u);
        });
        builder.AddBlock("NiTriShape", w => Shape(w, scabbardShapeName));
        return builder.WithRoot(0).Build();

        // Name, extra data list (one entry or none), controller, flags, translation, rotation, scale, properties,
        // collision: the NiAVObject fields BS 11 stores.
        static void AvObject(NifTestBlockWriter w, int name, int extra, params float[] transform)
        {
            w.StringIndex(name);
            if (extra >= 0)
            {
                w.U32(1u).Ref(extra);
            }
            else
            {
                w.U32(0u);
            }

            w.Ref(-1).U16(0).F32s(transform).U32(0u).Ref(-1);
        }

        static void Shape(NifTestBlockWriter w, int name)
        {
            AvObject(w, name, -1, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 1f);
            w.Ref(-1).Ref(-1).U8(0);
        }
    }

    /// <summary>
    ///     Blocks: 0 the root NiNode (extra data 1; children 2 and, with a scabbard, 3), 1 the Prn string, 2 the blade
    ///     shape, 3 the "Scb" NiNode (child 4, translation 0, 0, 5), 4 the "Scb:0" shape.
    /// </summary>
    internal static (byte[] Data, NifInfo Info) CreateWeapon(string prn, string extraName = "Prn",
        bool scabbard = false, bool skinnedBlade = false)
    {
        var info = new NifInfo
        {
            BinaryVersion = 0x14000004u,
            HasInlineStrings = true,
            BsVersion = 11u,
            BlockCount = scabbard ? 5 : 3
        };
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);

        var start = (int)stream.Position;
        Name("Weapon Root");
        writer.Write(1u);
        writer.Write(1);
        writer.Write(-1);
        writer.Write((ushort)0);
        Floats(1f, 2f, 3f);
        Floats(0f, -1f, 0f, 1f, 0f, 0f, 0f, 0f, 1f);
        writer.Write(2f);
        writer.Write(0u);
        writer.Write(-1);
        writer.Write(scabbard ? 2u : 1u);
        writer.Write(2);
        if (scabbard)
        {
            writer.Write(3);
        }

        writer.Write(0u);
        Add(0, "NiNode", start, "Weapon Root");

        start = (int)stream.Position;
        Name(extraName);
        Name(prn);
        Add(1, "NiStringExtraData", start, null);

        start = (int)stream.Position;
        Shape("Blade:0", skinnedBlade ? 1 : -1);
        Add(2, "NiTriShape", start, "Blade:0");

        if (scabbard)
        {
            start = (int)stream.Position;
            Name("Scb");
            writer.Write(0u);
            writer.Write(-1);
            writer.Write((ushort)0);
            Floats(0f, 0f, 5f);
            Floats(1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f);
            writer.Write(1f);
            writer.Write(0u);
            writer.Write(-1);
            writer.Write(1u);
            writer.Write(ScabbardShapeBlock);
            writer.Write(0u);
            Add(3, "NiNode", start, "Scb");

            start = (int)stream.Position;
            Shape("Scb:0", -1);
            Add(ScabbardShapeBlock, "NiTriShape", start, "Scb:0");
        }

        return (stream.ToArray(), info);

        void Name(string value)
        {
            var bytes = Encoding.ASCII.GetBytes(value);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }

        void Floats(params float[] values)
        {
            foreach (var value in values)
            {
                writer.Write(value);
            }
        }

        void Shape(string name, int skin)
        {
            Name(name);
            writer.Write(0u);
            writer.Write(-1);
            writer.Write((ushort)0);
            Floats(0f, 0f, 0f);
            Floats(1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f);
            writer.Write(1f);
            writer.Write(0u);
            writer.Write(-1);
            writer.Write(-1);
            writer.Write(skin);
            writer.Write((byte)0);
        }

        // As NifParser's measure pass does for an inline-string NIF, each object's name goes into BlockNames.
        void Add(int index, string type, int offset, string? name)
        {
            info.Blocks.Add(new BlockInfo
            {
                Index = index,
                TypeName = type,
                DataOffset = offset,
                Size = (int)stream.Position - offset
            });
            if (name != null)
            {
                info.BlockNames[index] = name;
            }
        }
    }
}
