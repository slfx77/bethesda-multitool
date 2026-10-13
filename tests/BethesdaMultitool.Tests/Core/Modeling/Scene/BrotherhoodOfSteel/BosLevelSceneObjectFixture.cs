using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S4 synthetic PS2 level (<see cref="BosLevelSceneFixture" />) with placed objects for slice S9: its world,
///     pack, water texture and first four placements unchanged, and records, placements and clump sections added from the
///     spec's layouts (docs/formats/bos-level-worlds.md sections 14 and 15), never read back from the code under test.
/// </summary>
/// <remarks>
///     <para>
///         Records (class, +0x24 scale, +0x30 mesh, +0x34 texture): <see cref="CrateName" /> (1, 0.0, crate mesh, crate
///         texture), <see cref="BigCrateName" /> (1, 2.0, the same pair), <see cref="HiddenName" /> (1, 0.0, the two-part
///         mesh, no texture), <see cref="InvisibleName" /> (1, mesh 0), <see cref="TarpName" /> (1, the crate pair; a V-OBJ
///         anomaly name), <see cref="ItemName" /> (3, +0xC0 = 0, the crate pair), <see cref="DebrisName" /> (12, the crate
///         pair: stays a marker) and <see cref="LooseItemName" /> (3, +0xC0 = 2, the crate pair: not drawn).
///     </para>
///     <para>
///         Meshes (<see cref="BosPs2MeshFixture" />): the crate mesh is one submesh, one triangle of the stored positions
///         (0, 0, 0), (32, 0, 0), (0, 48, 16), so (0, 0, 0), (2, 0, 0), (0, 3, 1) in model units (stored / 16); its slot
///         UVs are (16 s, 32 s) for slot s. The two-part mesh holds that triangle (submesh 0) and the same one 160 stored
///         units along x (submesh 1, model x 10 to 12), with <c>+0x08</c> = 0b10 hiding submesh 1. The crate texture is the
///         S4 water texture's 16 x 16 shape (every texel logical entry 0).
///     </para>
/// </remarks>
internal static class BosLevelSceneObjectFixture
{
    /// <summary>A world object at scale 1 (+0x24 = 0.0).</summary>
    public const string CrateName = "test_crate";

    /// <summary>A world object of the same mesh and texture at scale 2.</summary>
    public const string BigCrateName = "test_crate_big";

    /// <summary>A world object whose mesh hides its submesh 1 by default.</summary>
    public const string HiddenName = "test_hidden";

    /// <summary>A world object with no mesh (+0x30 = 0).</summary>
    public const string InvisibleName = "test_invisible";

    /// <summary>A world object named as one of the V-OBJ anomalies.</summary>
    public const string TarpName = "Tarp_4016";

    /// <summary>A class-3 item whose +0xC0 is 0.</summary>
    public const string ItemName = "test_item";

    /// <summary>A class-3 item whose +0xC0 is 2.</summary>
    public const string LooseItemName = "test_item_loose";

    /// <summary>A class-12 debris set.</summary>
    public const string DebrisName = "test_debris";

    /// <summary>The first object placement's index (after the S4 fixture's four).</summary>
    public const int Crate = 4;

    /// <summary>The scaled crate's placement index.</summary>
    public const int BigCrate = 5;

    /// <summary>The two-part mesh's placement index.</summary>
    public const int Hidden = 6;

    /// <summary>The meshless record's placement index.</summary>
    public const int Invisible = 7;

    /// <summary>The anomaly record's placement index.</summary>
    public const int Tarp = 8;

    /// <summary>The class-12 record's placement index.</summary>
    public const int Debris = 9;

    /// <summary>The class-3 item's placement index.</summary>
    public const int Item = 10;

    /// <summary>The class-3 item with +0xC0 = 2.</summary>
    public const int LooseItem = 11;

    /// <summary>The crate's stored angle: 0x1000 (a sixteenth of a turn), drawn at 0x5000 (112.5 degrees).</summary>
    public const short CrateAngle = 0x1000;

    /// <summary>The scaled crate's stored angle: -0x4000, drawn at 0 (no rotation).</summary>
    public const short BigCrateAngle = -0x4000;

    /// <summary>The crate mesh's tag.</summary>
    public static uint CrateMeshTag { get; } = BosAssetHash.Compute("test_crate.vif");

    /// <summary>The crate texture's tag.</summary>
    public static uint CrateTextureTag { get; } = BosAssetHash.Compute("test_crate.tex");

    /// <summary>The two-part mesh's tag.</summary>
    public static uint HiddenMeshTag { get; } = BosAssetHash.Compute("test_hidden.vif");

    /// <summary>The placements: the S4 fixture's four, then the objects (see the constants).</summary>
    public static IReadOnlyList<Fixture.Placement> Placements { get; } =
    [
        .. Fixture.Placements,
        new(CrateName, CrateAngle, 100f, 200f, 10f, []),
        new(BigCrateName, BigCrateAngle, -50f, 30f, 5f, []),
        new(HiddenName, 0, 0f, 0f, 0f, []),
        new(InvisibleName, 0, 1f, 1f, 1f, []),
        new(TarpName, 0, 5f, 5f, 5f, []),
        new(DebrisName, 0, 7f, 7f, 7f, []),
        new(ItemName, 0x4000, 9f, 9f, 9f, []),
        new(LooseItemName, 0, 11f, 11f, 11f, [])
    ];

    /// <summary>The level as path to bytes (see the type remarks).</summary>
    /// <param name="hiddenMask">The two-part mesh's <c>+0x08</c>.</param>
    /// <param name="crateMesh">The crate mesh section in place of <see cref="CrateMesh()" />, or null.</param>
    /// <param name="crateTexture">The crate texture section in place of the S4 water texture's shape, or null.</param>
    /// <param name="crateFlags">The crate record's u64 <c>+0x08</c> (the first crate placement's only).</param>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files(ulong hiddenMask = 0b10, byte[]? crateMesh = null,
        byte[]? crateTexture = null, ulong crateFlags = 0)
    {
        var (pack, cells) = Pack(Fixture.Chunk());
        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [Fixture.DataFilePath] = DataFile(crateFlags),
            [Fixture.LevelClumpPath] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.WorldTag, Fixture.World(cells)),
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, Fixture.PlacementList(Placements)),
                new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
                new BosClumpFixture.Entry(BosLevelFixture.VoiceTag, [13, 14]),
                new BosClumpFixture.Entry(BosLevelFixture.WaterTag, Fixture.WaterTexture()),
                new BosClumpFixture.Entry(CrateMeshTag, crateMesh ?? CrateMesh()),
                new BosClumpFixture.Entry(CrateTextureTag, crateTexture ?? Fixture.WaterTexture()),
                new BosClumpFixture.Entry(HiddenMeshTag, TwoPartMesh(hiddenMask))
            ], "c1/" + Fixture.Code + "/" + Fixture.Code + ".clp"),
            [Fixture.TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.tex"), pack),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.vat"), new byte[16])
            ], "test_1a.vat\0ets/levels/TEST_1a/TEST_1a.vat")
        };
    }

    /// <summary>The level file: the level record, the S4 class-0 record, then the object records (see the type remarks).</summary>
    /// <param name="crateFlags">The crate record's u64 <c>+0x08</c>.</param>
    /// <returns>The <c>.DDF</c> bytes.</returns>
    public static byte[] DataFile(ulong crateFlags = 0)
    {
        var crate = ObjectRecord(1, CrateName, 0f, CrateMeshTag, CrateTextureTag);
        BinaryPrimitives.WriteUInt64LittleEndian(crate.Payload.AsSpan(0x08), crateFlags);
        return BosLevelFixture.DataFile(
            BosLevelFixture.Record(BosLevelFixture.LevelRecord(Fixture.LevelKey, [])),
            BosLevelFixture.Record(BosLevelFixture.Plain(0, Fixture.ActorKey, 24)),
            crate,
            ObjectRecord(1, BigCrateName, 2f, CrateMeshTag, CrateTextureTag),
            ObjectRecord(1, HiddenName, 0f, HiddenMeshTag, 0),
            ObjectRecord(1, InvisibleName, 0f, 0, 0),
            ObjectRecord(1, TarpName, 0f, CrateMeshTag, CrateTextureTag),
            ObjectRecord(12, DebrisName, 0f, CrateMeshTag, CrateTextureTag),
            ObjectRecord(3, ItemName, 0f, CrateMeshTag, CrateTextureTag),
            ObjectRecord(3, LooseItemName, 0f, CrateMeshTag, CrateTextureTag, 2));
    }

    /// <summary>
    ///     A record of the given class keyed by the name hash of <paramref name="name" />, 232 bytes (the retail class-3
    ///     size), with the scale at <c>+0x24</c>, the mesh and texture tags at <c>+0x30</c> and <c>+0x34</c> and the
    ///     class-3 word at <c>+0xC0</c>.
    /// </summary>
    public static (uint Key, byte[] Payload) ObjectRecord(uint type, string name, float scale, uint mesh, uint texture,
        uint itemType = 0)
    {
        var payload = BosLevelFixture.Plain(type, BosNameHash.Compute(name), 232);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(0x24), scale);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x30), mesh);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x34), texture);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0xC0), itemType);
        return BosLevelFixture.Record(payload);
    }

    /// <summary>The crate mesh: one submesh, one triangle at the model origin.</summary>
    public static byte[] CrateMesh()
    {
        return BosPs2MeshFixture.Section([Span(BosPs2MeshFixture.Triangle(0))]);
    }

    /// <summary>The crate mesh with its ALPHA_1 (<c>+0x18</c>) and its batch's base PRIM given.</summary>
    /// <param name="alpha1">The u64 ALPHA_1.</param>
    /// <param name="prim">0x15C (blended) or 0x11C (blending off).</param>
    /// <param name="flags">The u16 flags at <c>+0x10</c>.</param>
    /// <returns>The section.</returns>
    public static byte[] CrateMesh(ulong alpha1, int prim, ushort flags = 0)
    {
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, BosPs2MeshFixture.Triangle(0), BosPs2MeshFixture.OpenRun(0), prim: prim);
        return BosPs2MeshFixture.Section([builder.Build()], flags, alpha1: alpha1);
    }

    /// <summary>The two-part mesh: the crate triangle, then the same 160 stored units along x, with +0x08 given.</summary>
    public static byte[] TwoPartMesh(ulong hiddenMask)
    {
        return BosPs2MeshFixture.Section([Span(BosPs2MeshFixture.Triangle(0)), Span(BosPs2MeshFixture.Triangle(160))],
            hidden: hiddenMask);
    }

    private static byte[] Span(IReadOnlyList<int[]> positions)
    {
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, positions, BosPs2MeshFixture.OpenRun(0));
        return builder.Build();
    }
}
