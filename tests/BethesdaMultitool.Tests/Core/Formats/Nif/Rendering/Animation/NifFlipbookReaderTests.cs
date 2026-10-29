using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     The NiFlipController read (design OB-FIRE2 3.5) over the synthetic 20.0.0.4 flame card with a flip on its base
///     map. Each refusal keeps the stored base texture; the playable card is the control.
/// </summary>
public sealed class NifFlipbookReaderTests
{
    // Oblivion's 10.1.0.106 key: NiInterpController stores its Manager Controlled bool there (10.1.0.104 to 10.1.0.108).
    private const uint Version10106 = 0x0A01006A;

    [Fact]
    public void ReadAll_ReadsTheCardsFlipWithItsSourcesInOrder()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, flip: new Tes4FlameCardFlip());

        var flipbooks = NifFlipbookReader.ReadAll(card.Data, card.Info, out var refusals);

        Assert.Empty(refusals);
        var flipbook = Assert.Single(flipbooks).Value;
        Assert.Equal(Tes4FlameCardTestData.ShapeBlock, Assert.Single(flipbooks).Key);
        Assert.Equal(card.FramePaths, flipbook.FramePaths);
        Assert.Equal(3, flipbook.Playback.SourceCount);
        Assert.Equal(NifKeyInterpolation.Constant, flipbook.Playback.KeyType);
        Assert.Equal(4, flipbook.Playback.Keys.Length);
        Assert.True(flipbook.Playback.IsPlayable);
        // Frames 0, 1, 2 at 0, 0.1, 0.2 (STEP p >= 1 takes the next key exactly at a key time), loop at the stop.
        Assert.Equal([0, 1, 2, 0], new[] { 0.0, 0.1, 0.2, 0.3 }.Select(t => flipbook.Playback.FrameIndex(t, null)));
    }

    [Fact]
    public void Extraction_KeepsTheStoredBaseTextureBesideTheFlip()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, flip: new Tes4FlameCardFlip());
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            card.Data, card.Info, skipSkinning: true, treatRootsAsIdentity: true, collectBillboards: true,
            dropBoneAttachedShapes: true));

        var submesh = Assert.Single(model.Submeshes);
        // The base map is source 0 (as on all 20 retail flame flips); the extractor keeps it and plays nothing.
        Assert.EndsWith("TestFlame00.dds", submesh.DiffuseTexturePath, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(4u, (ushort)0x8, "texture slot 4")] // the glow map: only the base map is played
    [InlineData(0u, (ushort)0x28, "not played")] // manager-controlled
    [InlineData(0u, (ushort)0x0, "not played")] // inactive
    public void ReadAll_RefusesAFlipItDoesNotPlay(uint slot, ushort flags, string reason)
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, flip: new Tes4FlameCardFlip(slot, flags));

        var flipbooks = NifFlipbookReader.ReadAll(card.Data, card.Info, out var refusals);

        Assert.Empty(flipbooks);
        Assert.Contains(reason, Assert.Single(refusals), StringComparison.Ordinal);
    }

    [Fact]
    public void ReadAll_RefusesQuadraticKeys()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, flip: new Tes4FlameCardFlip(KeyType: 2));

        Assert.Empty(NifFlipbookReader.ReadAll(card.Data, card.Info, out var refusals));
        Assert.Contains("key type Quadratic", Assert.Single(refusals), StringComparison.Ordinal);
    }

    // The delta form below 10.1.0.104 stores no interpolator (LoadBinary unread): refused before its fields are read.
    [Fact]
    public void TryRead_RefusesAStreamBelow10_1_0_104()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, flip: new Tes4FlameCardFlip());
        Assert.True(NifFlipbookReader.TryRead(card.Data, card.Info, [card.TexturingPropertyBlock], out _, out _));

        card.Info.BinaryVersion = 0x0A010067;

        Assert.False(NifFlipbookReader.TryRead(card.Data, card.Info, [card.TexturingPropertyBlock], out var flipbook,
            out var refusal));
        Assert.Null(flipbook);
        Assert.Contains("below 10.1.0.104", refusal, StringComparison.Ordinal);
    }

    // DR-09: only TES4-era streams are read; a Fallout 3 / New Vegas stream keeps its stored texture unread.
    [Fact]
    public void ReadAll_ReadsNothingOutsideTes4EraStreams()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, flip: new Tes4FlameCardFlip());
        card.Info.BinaryVersion = NifVersions.Gamebryo202007;

        Assert.Empty(NifFlipbookReader.ReadAll(card.Data, card.Info, out var refusals));
        Assert.Empty(refusals);
    }

    [Fact]
    public void FlipView_RequiresTheExactLayout()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, flip: new Tes4FlameCardFlip(Sources: 5));
        var block = card.Info.Blocks[card.FlipControllerBlock];

        Assert.True(NifPropertyControllerReader.TryReadFlipView(card.Data, card.Info, block, out var view));
        Assert.Equal(0u, view.TextureSlot);
        Assert.Equal(card.FlipControllerBlock + 1, view.InterpolatorRef);
        Assert.Equal(5, view.SourceRefs.Length);

        // Near miss: one byte more than 30 + 8 + 4 x 5 is not an NiFlipController of this layout.
        var padded = new BlockInfo
        {
            Index = block.Index, TypeName = block.TypeName, DataOffset = block.DataOffset, Size = block.Size + 1
        };
        Assert.False(NifPropertyControllerReader.TryReadFlipView(card.Data, card.Info, padded, out _));
    }

    // PB-01: at 10.1.0.104 through 10.1.0.108 the Manager Controlled bool sits between the NiTimeController header and
    // the Interpolator (nif.xml), so the view reads 31 + 8 + 4 x n bytes with the Interpolator at +27.
    [Fact]
    public void FlipView_At10_1_0_106_ReadsPastTheManagerControlledBool()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One,
            flip: new Tes4FlameCardFlip(Sources: 5, ManagerControlled: 0));
        card.Info.BinaryVersion = Version10106;
        var block = card.Info.Blocks[card.FlipControllerBlock];

        Assert.Equal(31 + 8 + 4 * 5, block.Size);
        Assert.True(NifPropertyControllerReader.TryReadFlipView(card.Data, card.Info, block, out var view));
        Assert.Equal(card.FlipControllerBlock + 1, view.InterpolatorRef);
        Assert.Equal(0u, view.TextureSlot);
        Assert.Equal(Enumerable.Range(card.FlipControllerBlock + 3, 5), view.SourceRefs);
        Assert.False(view.ManagerControlled);

        // Near miss: the 20.0.0.4 offsets over these bytes read the Interpolator at +26, where the bool's zero byte and
        // the ref's low three bytes give ref << 8, and the 30 + 8 + 4 x 5 size check refuses the block.
        Assert.Equal((card.FlipControllerBlock + 1) << 8,
            BinaryPrimitives.ReadInt32LittleEndian(card.Data.AsSpan(block.DataOffset + 26)));
        card.Info.BinaryVersion = 0x14000004;
        Assert.False(NifPropertyControllerReader.TryReadFlipView(card.Data, card.Info, block, out _));
    }

    // The 20.0.0.4 layout (no bool) read at 10.1.0.106 is refused, its layout named; the same card at 20.0.0.4 is the
    // control.
    [Fact]
    public void FlipView_At10_1_0_106_RefusesTheLayoutWithoutTheBool()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, flip: new Tes4FlameCardFlip(Sources: 5));
        var block = card.Info.Blocks[card.FlipControllerBlock];
        Assert.True(NifPropertyControllerReader.TryReadFlipView(card.Data, card.Info, block, out var control));
        Assert.Null(control.ManagerControlled);

        card.Info.BinaryVersion = Version10106;

        Assert.False(NifPropertyControllerReader.TryReadFlipView(card.Data, card.Info, block, out _));
        Assert.False(NifFlipbookReader.TryRead(card.Data, card.Info, [card.TexturingPropertyBlock], out _,
            out var refusal));
        Assert.Contains("layout of its version", refusal, StringComparison.Ordinal);
    }

    // A 10.1.0.106 flip whose bool is clear plays as the 20.0.0.4 card does: frames 0, 1, 2, 0.
    [Fact]
    public void TryRead_At10_1_0_106_PlaysAFlipWhoseBoolIsClear()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, flip: new Tes4FlameCardFlip(ManagerControlled: 0));
        card.Info.BinaryVersion = Version10106;

        Assert.True(NifFlipbookReader.TryRead(card.Data, card.Info, [card.TexturingPropertyBlock], out var flipbook,
            out var refusal));
        Assert.Null(refusal);
        Assert.Equal(card.FramePaths, flipbook.FramePaths);
        Assert.Equal([0, 1, 2, 0], new[] { 0.0, 0.1, 0.2, 0.3 }.Select(t => flipbook.Playback.FrameIndex(t, null)));
    }

    // A set bool refuses as manager-controlled even with flags bit 5 clear (Inferred: the bool means what bit 5 means;
    // the three retail 10.1.0.106 flips store both). Near miss: the same card with the bool clear plays (above).
    [Fact]
    public void TryRead_At10_1_0_106_RefusesASetManagerControlledBool()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One,
            flip: new Tes4FlameCardFlip(Flags: 0x8, ManagerControlled: 1));
        card.Info.BinaryVersion = Version10106;

        Assert.False(NifFlipbookReader.TryRead(card.Data, card.Info, [card.TexturingPropertyBlock], out var flipbook,
            out var refusal));
        Assert.Null(flipbook);
        Assert.Contains("manager-controlled", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void CardWithoutAFlip_HasNoFlipbookAndNoRefusal()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One);

        Assert.Empty(NifFlipbookReader.ReadAll(card.Data, card.Info, out var refusals));
        Assert.Empty(refusals);
    }
}
