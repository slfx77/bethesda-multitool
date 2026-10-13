using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S4 synthetic PS2 level (<see cref="BosLevelSceneFixture" />) with placed actors for slice S9b: its world, pack,
///     water texture and first four placements unchanged (placement 2 still names the S4 fixture's 24-byte class-0
///     record), and three class-0 records, three placements and a skinned mesh added from the spec's layouts
///     (docs/formats/bos-level-worlds.md sections 14 and 15.2), never read back from the code under test.
/// </summary>
/// <remarks>
///     <para>
///         Records (class 0, 816 bytes, the smallest retail actor record; +0x08 flags, +0x24 scale, +0x28 jitter, +0x30
///         mesh, +0x34 texture): <see cref="RaiderName" /> (flags 0x206, the skeleton flag 0x200 among them, scale 0.0,
///         jitter 0.05, the skinned mesh and its texture), <see cref="GhostName" /> (flags 0x206, mesh 0) and
///         <see cref="BigRaiderName" /> (flags 0x206, scale 2.0, jitter 0, the same mesh and texture).
///     </para>
///     <para>
///         The skinned mesh (<see cref="BosPs2MeshFixture" />, program 66): one submesh, one batch of four pool vertices
///         stored (0, 0, 0), (32, 0, 0), (0, -48, 640), (32, -48, 640), so (0, 0, 0), (2, 0, 0), (0, -3, 40) and (2, -3, 40)
///         in model units (stored / 16); a plain strip keeps the triangles (0, 1, 2) and (1, 2, 3). Its weights (spec 15.2,
///         bone bytes = VU addresses, slot = byte / 4): (0, 255, 0xFF, 2) gives vertices 0 and 1 to bone slot 0;
///         (4, 128, 8, 127) gives vertex 2 to bone slots 1 and 2, a two-bone vertex summing 255; the open run
///         (8, 255, 0xFF, 255) gives vertex 3 and the two pipeline vertices to slot 2. The slot UVs are (16 s, 32 s). The
///         texture is the S4 water texture's 16 x 16 shape under the tag <see cref="RaiderTextureTag" />.
///     </para>
/// </remarks>
internal static class BosLevelSceneActorFixture
{
    /// <summary>A skinned actor at scale 1 (+0x24 = 0.0) with a scale jitter.</summary>
    public const string RaiderName = "test_raider";

    /// <summary>An actor whose record names no mesh (+0x30 = 0).</summary>
    public const string GhostName = "test_ghost";

    /// <summary>The same skinned actor at scale 2.</summary>
    public const string BigRaiderName = "test_raider_big";

    /// <summary>The S4 fixture's own class-0 placement (its record is 24 bytes, too short for the actor fields).</summary>
    public const int ShortActor = 2;

    /// <summary>The skinned actor's placement index (after the S4 fixture's four).</summary>
    public const int Raider = 4;

    /// <summary>The meshless actor's placement index.</summary>
    public const int Ghost = 5;

    /// <summary>The scaled actor's placement index.</summary>
    public const int BigRaider = 6;

    /// <summary>The skinned actor's stored angle: 0x1800, drawn at 0x5800 (123.75 degrees).</summary>
    public const short RaiderAngle = 0x1800;

    /// <summary>The scaled actor's stored angle: -0x4000, drawn at 0 (no rotation).</summary>
    public const short BigRaiderAngle = -0x4000;

    /// <summary>The flags of every actor record here: 0x206, as many retail actors carry, the skeleton flag 0x200 set.</summary>
    public const ulong ActorFlags = 0x206;

    /// <summary>The smallest retail actor record (816 bytes, S9b scripts/census_pairs.py).</summary>
    public const int RecordLength = 816;

    /// <summary>The skinned actor's scale jitter (+0x28): drawn at the base scale.</summary>
    public const float RaiderJitter = 0.05f;

    /// <summary>The skinned mesh's tag.</summary>
    public static uint RaiderMeshTag { get; } = BosAssetHash.Compute("test_raider.vif");

    /// <summary>The skinned mesh's texture tag.</summary>
    public static uint RaiderTextureTag { get; } = BosAssetHash.Compute("test_raider.tex");

    /// <summary>The stored positions of the skinned mesh's four pool vertices.</summary>
    public static IReadOnlyList<int[]> SkinnedPositions { get; } =
        [[0, 0, 0], [32, 0, 0], [0, -48, 640], [32, -48, 640]];

    /// <summary>The skinned mesh's weight entries (see the type remarks).</summary>
    public static IReadOnlyList<int[]> SkinnedWeights { get; } =
        [[0, 255, 0xFF, 2], [4, 128, 8, 127], [8, 255, 0xFF, 255]];

    /// <summary>The placements: the S4 fixture's four, then the actors (see the constants).</summary>
    public static IReadOnlyList<Fixture.Placement> Placements { get; } =
    [
        .. Fixture.Placements,
        new(RaiderName, RaiderAngle, 300f, 400f, 20f, ["weapon=none"]),
        new(GhostName, 0, 1f, 2f, 3f, []),
        new(BigRaiderName, BigRaiderAngle, -60f, 10f, 0f, [])
    ];

    /// <summary>The level as path to bytes (see the type remarks).</summary>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files()
    {
        var (pack, cells) = Pack(Fixture.Chunk());
        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [Fixture.DataFilePath] = DataFile(),
            [Fixture.LevelClumpPath] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.WorldTag, Fixture.World(cells)),
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, Fixture.PlacementList(Placements)),
                new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
                new BosClumpFixture.Entry(BosLevelFixture.VoiceTag, [13, 14]),
                new BosClumpFixture.Entry(BosLevelFixture.WaterTag, Fixture.WaterTexture()),
                new BosClumpFixture.Entry(RaiderMeshTag, SkinnedMesh()),
                new BosClumpFixture.Entry(RaiderTextureTag, Fixture.WaterTexture())
            ], "c1/" + Fixture.Code + "/" + Fixture.Code + ".clp"),
            [Fixture.TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.tex"), pack),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.vat"), new byte[16])
            ], "test_1a.vat\0ets/levels/TEST_1a/TEST_1a.vat")
        };
    }

    /// <summary>The level file: the level record, the S4 class-0 record, then the actor records (see the type remarks).</summary>
    /// <returns>The <c>.DDF</c> bytes.</returns>
    public static byte[] DataFile()
    {
        return BosLevelFixture.DataFile(
            BosLevelFixture.Record(BosLevelFixture.LevelRecord(Fixture.LevelKey, [])),
            BosLevelFixture.Record(BosLevelFixture.Plain(0, Fixture.ActorKey, 24)),
            ActorRecord(RaiderName, 0f, RaiderJitter, RaiderMeshTag, RaiderTextureTag),
            ActorRecord(GhostName, 0f, 0f, 0, 0),
            ActorRecord(BigRaiderName, 2f, 0f, RaiderMeshTag, RaiderTextureTag));
    }

    /// <summary>
    ///     A class-0 record keyed by the name hash of <paramref name="name" />, <see cref="RecordLength" /> bytes, with
    ///     <see cref="ActorFlags" /> at <c>+0x08</c>, the scale at <c>+0x24</c>, the jitter at <c>+0x28</c> and the mesh and
    ///     texture tags at <c>+0x30</c> and <c>+0x34</c>.
    /// </summary>
    public static (uint Key, byte[] Payload) ActorRecord(string name, float scale, float jitter, uint mesh, uint texture)
    {
        var payload = BosLevelFixture.Plain(0, BosNameHash.Compute(name), RecordLength);
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(0x08), ActorFlags);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(0x24), scale);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(0x28), jitter);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x30), mesh);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x34), texture);
        return BosLevelFixture.Record(payload);
    }

    /// <summary>The skinned mesh: one submesh, one program-66 batch of the four positions and three weight entries.</summary>
    public static byte[] SkinnedMesh()
    {
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, SkinnedPositions, SkinnedWeights);
        return BosPs2MeshFixture.Section([builder.Build()]);
    }
}
