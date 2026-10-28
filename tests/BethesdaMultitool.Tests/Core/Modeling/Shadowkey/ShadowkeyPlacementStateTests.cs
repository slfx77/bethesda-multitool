using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     One row's effective state (<see cref="ShadowkeyPlacementState" />, docs/formats/shadowkey-6r51-script-state-20261028.md
///     section 4) over a two-slot pack (slot 0 the golden static record, one skin; slot 1 the golden animated one, two
///     skins and sequences (0, 1) and (1, 2)) and a zone list that loads both, each rule against its near miss.
/// </summary>
public sealed class ShadowkeyPlacementStateTests
{
    private static readonly ShadowkeyModelPack Pack = BuildPack();

    private static readonly ShadowkeyModelTable ZoneModels =
        ShadowkeyTextTables.ParseModels("0 0 64 64 slot0.bin\r\n1 0 64 64 slot1.bin\r\n2 0 0 0 NULL.bin\r\n", "z_models.txt");

    private static readonly ShadowkeyStringTable Strings =
        new("eng", ["Name 0", "Name 1", "Goblin", "Ogre", "Name 4"]);

    /// <summary>
    ///     A <c>.ent</c> scale of 128 with SetScale(512) draws 512: the call replaces the scale (near miss: multiply gives
    ///     128 x 512 / 256 = 256; ignoring the call gives 128; review D-12).
    /// </summary>
    [Fact]
    public void SetScale_ReplacesTheRowsScale()
    {
        var state = Resolve(1, 128, "SetScale(512);");

        Assert.Equal((short)512, state.RawScale);
        Assert.NotEqual((short)(128 * 512 / 256), state.RawScale);
        Assert.NotEqual((short)128, state.RawScale);
        Assert.Equal((ushort)512, state.MatrixScale);
    }

    /// <summary>
    ///     SetSkin(1) on the two-skin record draws skin 1 (0-based; near miss: 1-based gives 0); SetSkin(2) is past its
    ///     skins and draws 0 with a note; no SetSkin draws 0.
    /// </summary>
    [Fact]
    public void SetSkin_IsZeroBased_AndChecked()
    {
        var one = Resolve(1, 256, "SetSkin(1);");
        var past = Resolve(1, 256, "SetSkin(2);");
        var none = Resolve(1, 256, "SetName(2);");

        Assert.Equal(1, one.Skin);
        Assert.NotEqual(0, one.Skin);
        Assert.Equal(0, past.Skin);
        Assert.Contains(past.Notes, static note => note.StartsWith("SetSkin(2) is past", StringComparison.Ordinal));
        Assert.Equal(0, none.Skin);
    }

    /// <summary>
    ///     SetModel(2) names a slot the zone does not load: the entity's slot stays, with a note (near miss: drawing slot 2);
    ///     SetModel(0) names a loaded slot and is drawn.
    /// </summary>
    [Fact]
    public void SetModel_NeedsAResidentSlot()
    {
        var blank = Resolve(1, 256, "SetModel(2);");
        var moved = Resolve(1, 256, "SetModel(0);");

        Assert.Equal(1, blank.Slot);
        Assert.Contains(blank.Notes, static note => note.StartsWith("SetModel(2)", StringComparison.Ordinal));
        Assert.Equal(0, moved.Slot);
    }

    /// <summary>
    ///     SetName(2) names strings[2], 0-based (near miss: strings[3]); no SetName keeps id 14, here past the five-entry
    ///     table, so no name and a note.
    /// </summary>
    [Fact]
    public void SetName_IsAZeroBasedId_AndTheDefaultIs14()
    {
        var named = Resolve(1, 256, "SetName(2);");
        var unnamed = Resolve(1, 256, "SetSkin(0);");

        Assert.Equal("Goblin", named.Name);
        Assert.NotEqual("Ogre", named.Name);
        Assert.True(named.IsNamed);
        Assert.Equal(ShadowkeyPlacementState.DefaultNameId, unnamed.NameId);
        Assert.Null(unnamed.Name);
        Assert.False(unnamed.IsNamed);
    }

    /// <summary>
    ///     PlayAnimation(1) draws sequence 1's start, frame 1; PlayAnimationOffset(1) only arms a delay, so frame 0 (near
    ///     miss: the offset call playing); an entity id of 1 is the start, not created, and no Init applies.
    /// </summary>
    [Fact]
    public void ThePlayedFrame_AndTheStartRow()
    {
        var played = Resolve(1, 256, "PlayAnimation(1);");
        var offset = Resolve(1, 256, "PlayAnimationOffset(1);");
        var start = ShadowkeyPlacementState.Resolve(0, Entity(1, 256), 1, true, ZoneModels, Pack,
            ShadowkeyScriptStatus.Loaded, "x.s", Init("SetSkin(1);"), Strings);

        Assert.Equal(1, played.Frame);
        Assert.Equal(0, offset.Frame);
        Assert.False(start.IsCreated);
        Assert.True(start.IsCameraStart);
        Assert.Null(start.Init);
        Assert.Equal(0, start.Skin);
        Assert.Equal(ShadowkeyScriptStatus.NotLoaded, start.ScriptStatus);
    }

    /// <summary>
    ///     The Placement-shape document of (slot 1, skin 1, frame 1): its one image holds skin 1's displayed texels (the
    ///     one-word shift kept, <see cref="ShadowkeyMesh.DisplayedSkinTexelBlock" />) at image index 0 (near miss: skin 0's
    ///     texels), its positions are frame 1's, its identity names the variant and (slot 1, 0, 0) keeps the plain identity;
    ///     skin 2 is past the record and refused.
    /// </summary>
    [Fact]
    public void TheSlotDocument_ShowsTheSelectedSkinAndFrame()
    {
        var reference = new AssetReference("memory", "models.huge");
        var mesh = Pack.GetMesh(1)!;
        var record = Pack.GetEntryBytes(1).ToArray();

        var document = ShadowkeyZoneComposition.SlotDocument(Pack, reference, 1, 1, 1, CancellationToken.None);
        var plain = ShadowkeyZoneComposition.SlotDocument(Pack, reference, 1, 0, 0, CancellationToken.None);

        var image = Assert.Single(document.Images);
        var (skin1, _) = mesh.DisplayedSkinTexelBlock(1);
        var (skin0, _) = mesh.DisplayedSkinTexelBlock(0);
        Assert.Equal(Digest(record.AsSpan(skin1, 8)), image.Source!.Original!.Sha256);
        Assert.NotEqual(Digest(record.AsSpan(skin0, 8)), image.Source!.Original!.Sha256);
        Assert.Equal(0, document.Materials[0].Texture!.Value.ImageIndex);
        Assert.Contains(document.Meshes[0].Primitives[0].Vertices, static v => v.Position == new Vector3(-3, -7, 11));
        Assert.Equal("models.huge#1/skin/1/frame/1", document.SourceIdentity);
        Assert.Equal("models.huge#1", plain.SourceIdentity);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ShadowkeyZoneComposition.SlotDocument(Pack, reference, 1, 2, 0, CancellationToken.None));
    }

    private static string Digest(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>A row on slot 1 (entity 200) whose Init reads <paramref name="body" />.</summary>
    private static ShadowkeyPlacementState Resolve(int index, ushort scale, string body)
    {
        return ShadowkeyPlacementState.Resolve(index, Entity(200, scale), 1, true, ZoneModels, Pack,
            ShadowkeyScriptStatus.Loaded, "t.s", Init(body), Strings);
    }

    private static ShadowkeyInitState Init(string body)
    {
        return ShadowkeyInitState.FromScript(ShadowkeySimkinScript.Parse(
            Encoding.Latin1.GetBytes("{ Init[ (s) { " + body + " } ] }"), "t.s"));
    }

    private static ShadowkeyEntity Entity(uint id, ushort scale)
    {
        return new ShadowkeyEntity(256, 256, 0, 0, 0, 0, scale, id, "row", "t.s");
    }

    private static ShadowkeyModelPack BuildPack()
    {
        var (index, pack, names) = ShadowkeyTestBuilder.Pack(
            [ShadowkeyTestBuilder.GoldenStatic(), ShadowkeyTestBuilder.GoldenAnimated(), []]);
        return ShadowkeyModelPack.Parse(index, pack, names, "models.huge");
    }
}
