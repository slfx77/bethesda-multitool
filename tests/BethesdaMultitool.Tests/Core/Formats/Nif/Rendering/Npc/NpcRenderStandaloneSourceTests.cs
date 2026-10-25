using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Standalone plugin names and masters select appearance decoding without losing physical record ownership.</summary>
public sealed class NpcRenderStandaloneSourceTests
{
    private const uint NpcId = 0x800;
    private const uint RaceId = 0x801;
    private const uint FaceId = 0x802;

    /// <summary>The original Skyrim master name disambiguates its 1.7 HEDR and admits the selected sex's authored skeleton.</summary>
    /// <param name="female">Whether the NPC selects the female race skeleton.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkyrimMasterNameRefinesOriginal17Header(bool female)
    {
        var bytes = BuildPlugin(1.7f, female, null, out var npcOffset);
        var sourcePath = UnreadSourcePath("Skyrim.esm");

        var resolver = NpcAppearanceResolver.Build(bytes, false, sourcePath);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(NpcId, "Skyrim.esm"));

        Assert.Equal(BethesdaGame.Skyrim, resolver.Game);
        AssertAuthoredSkyrimAppearance(appearance, female);
        AssertStoredActorOwner(appearance, bytes, npcOffset, sourcePath);
    }

    /// <summary>A renamed child inherits Skyrim identification from its MAST while retaining its own source identity.</summary>
    /// <param name="female">Whether the NPC selects the female race skeleton.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenamedChildUsesAuthoredSkyrimMaster(bool female)
    {
        var bytes = BuildPlugin(1.7f, female, "Skyrim.esm", out var npcOffset);
        var sourcePath = UnreadSourcePath("RenamedActors.esp");

        var resolver = NpcAppearanceResolver.Build(bytes, false, sourcePath);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(NpcId, "RenamedActors.esp"));

        Assert.Equal(BethesdaGame.Skyrim, resolver.Game);
        AssertAuthoredSkyrimAppearance(appearance, female);
        AssertStoredActorOwner(appearance, bytes, npcOffset, sourcePath);
    }

    /// <summary>Fallout filenames and master lists keep their game family and existing humanoid skeleton behavior.</summary>
    /// <param name="headerVersion">The authored HEDR version.</param>
    /// <param name="fileName">The standalone plugin basename.</param>
    /// <param name="master">An optional authored MAST dependency.</param>
    /// <param name="expectedGame">The independently specified expected game family.</param>
    [Theory]
    [InlineData(0.94f, "Fallout3.esm", null, BethesdaGame.Fallout3)]
    [InlineData(0.94f, "RenamedActors.esp", "Fallout3.esm", BethesdaGame.Fallout3)]
    [InlineData(1.34f, "FalloutNV.esm", null, BethesdaGame.FalloutNewVegas)]
    [InlineData(1.34f, "RenamedActors.esp", "FalloutNV.esm", BethesdaGame.FalloutNewVegas)]
    public void FalloutSourcesRetainTheirGameAndSkeleton(
        float headerVersion, string fileName, string? master, BethesdaGame expectedGame)
    {
        var bytes = BuildPlugin(headerVersion, false, master, out var npcOffset);
        var sourcePath = UnreadSourcePath(fileName);

        var resolver = NpcAppearanceResolver.Build(bytes, false, sourcePath);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(NpcId, fileName));

        Assert.Equal(expectedGame, resolver.Game);
        Assert.Equal(expectedGame, appearance.Game);
        Assert.Equal(@"meshes\characters\_Male\skeleton.nif", appearance.SkeletonNifPath);
        AssertStoredActorOwner(appearance, bytes, npcOffset, sourcePath);
    }

    /// <summary>The legacy byte-only entry point retains its header-only fallback when no source identity is supplied.</summary>
    [Fact]
    public void ByteOnlyOverloadRetainsHeaderVersionFallback()
    {
        var bytes = BuildPlugin(1.7f, false, null, out _);

        var resolver = NpcAppearanceResolver.Build(bytes, false);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(NpcId, "Skyrim.esm"));

        Assert.Equal(BethesdaGame.FalloutNewVegas, resolver.Game);
        Assert.Equal(BethesdaGame.FalloutNewVegas, appearance.Game);
        Assert.Equal(@"meshes\characters\_Male\skeleton.nif", appearance.SkeletonNifPath);
    }

    /// <summary>Checks literal Skyrim field meanings after the source has selected its scanner and factory.</summary>
    private static void AssertAuthoredSkyrimAppearance(NpcAppearance appearance, bool female)
    {
        Assert.Equal(BethesdaGame.Skyrim, appearance.Game);
        Assert.Equal(female, appearance.IsFemale);
        Assert.Equal(female ? @"meshes\skeletons\female.nif" : @"meshes\skeletons\male.nif",
            appearance.SkeletonNifPath);
        Assert.Equal(@"meshes\actors\character\authored-face.nif", appearance.BaseHeadNifPath);
        Assert.Equal(@"meshes\morphs\expression.tri", appearance.BaseHeadTriPath);
    }

    /// <summary>Checks the authored NPC's byte offset, supplied bytes' hash, and physical plugin identity.</summary>
    private static void AssertStoredActorOwner(NpcAppearance appearance, byte[] bytes, int npcOffset, string sourcePath)
    {
        var actor = Assert.Single(appearance.AssetUses.Nodes, node => node.Component == "actor");
        var owner = Assert.IsType<AssetRecordOwner>(actor.Owner);
        Assert.Equal("StoredBytes", owner.Status);
        Assert.Equal("NPC_", owner.Signature);
        Assert.Equal(NpcId, owner.FileLocalFormId);
        Assert.Equal((long)npcOffset, owner.RecordOffset);
        Assert.Equal(Path.GetFileName(sourcePath), owner.Plugin);
        Assert.Equal(Path.GetFullPath(sourcePath), owner.FilePath);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), owner.SourceSha256);
    }

    /// <summary>Builds independent 24-byte-header records; the NPC offset is their authored concatenation boundary.</summary>
    private static byte[] BuildPlugin(float headerVersion, bool female, string? master, out int npcOffset)
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, headerVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(hedr.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(hedr.AsSpan(8), 0x900);
        var headerFields = new List<(string sig, byte[] data)> { ("HEDR", hedr) };
        if (master is not null)
        {
            headerFields.Add(("MAST", EsmTestRecordBuilder.NullTermString(master)));
            headerFields.Add(("DATA", new byte[8]));
        }
        var header = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("TES4", 0, headerFields.ToArray());
        var race = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("RACE", RaceId,
            ("EDID", EsmTestRecordBuilder.NullTermString("StandaloneRace")),
            ("MNAM", []), ("ANAM", EsmTestRecordBuilder.NullTermString(@"skeletons\male.nif")),
            ("FNAM", []), ("ANAM", EsmTestRecordBuilder.NullTermString(@"skeletons\female.nif")));
        var face = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("HDPT", FaceId,
            ("EDID", EsmTestRecordBuilder.NullTermString("StandaloneFace")),
            ("MODL", EsmTestRecordBuilder.NullTermString(@"actors\character\authored-face.nif")),
            ("PNAM", UInt32(1)), ("NAM0", UInt32(1)),
            ("NAM1", EsmTestRecordBuilder.NullTermString(@"morphs\expression.tri")));
        var npc = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("NPC_", NpcId,
            ("EDID", EsmTestRecordBuilder.NullTermString("StandaloneActor")),
            ("RNAM", UInt32(RaceId)), ("ACBS", UInt32(female ? 1u : 0u)), ("PNAM", UInt32(FaceId)));
        npcOffset = header.Length + race.Length + face.Length;
        return [.. header, .. race, .. face, .. npc];
    }

    /// <summary>Names an uncreated source so detection and provenance must use the supplied bytes.</summary>
    private static string UnreadSourcePath(string fileName) =>
        Path.Combine(Path.GetTempPath(), "bmt-standalone-source-" + Guid.NewGuid().ToString("N"), fileName);

    /// <summary>Encodes a literal little-endian FormID, flag, or head-part role for the synthetic plugin.</summary>
    private static byte[] UInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }
}
