using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Localization;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Xbox 360 masters' string tables. Only the header and the
///     <c>Skyrim - Interface.bsa</c> tables are read, never the 357 MB master's records. The values come from an
///     independent Python read (2026-10-14): the X360 Skyrim.esm opens <c>34 53 45 54</c> with big-endian flags
///     <c>0x00000091</c>; WEAP <c>0x00012EB7</c>'s FULL is <c>00 00 06 E3</c>; the archive's
///     <c>strings\skyrim_english.strings</c> (833,753 bytes, 30,301 entries, tiling little-endian) maps
///     <c>0x6E3</c> to "Iron Sword" and <c>0xAD31</c> (WEAP <c>0x00013989</c>'s FULL, per the G7 survey) to
///     "Steel Sword", and holds no <c>0xE3060000</c>, the little-endian misreading.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class LocalizedStringTablesX360RetailTests
{
    [Fact]
    public void TheSkyrimXbox360MasterResolvesItsBigEndianStringIds()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.SampleFile(
            @"Builds\The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)\extracted\Data\Skyrim.esm");
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("The Skyrim Xbox 360 master"));

        var tables = LocalizedStringTables.TryLoad(master);

        Assert.NotNull(tables);
        Assert.True(tables.PluginIsBigEndian);
        byte[] ironSword = [0x00, 0x00, 0x06, 0xE3];
        byte[] steelSword = [0x00, 0x00, 0xAD, 0x31];
        Assert.Equal("Iron Sword", tables.Resolve(tables.ReadStringId(ironSword), LStringKind.Strings));
        Assert.Equal("Steel Sword", tables.Resolve(tables.ReadStringId(steelSword), LStringKind.Strings));
        Assert.Null(tables.Resolve(BinaryPrimitives.ReadUInt32LittleEndian(ironSword), LStringKind.Strings));
    }

    /// <summary>
    ///     The control: the Fallout 3 and New Vegas Xbox 360 masters are big-endian too, with flags
    ///     <c>0x00000011</c> (no localized bit), so their names stay inline.
    /// </summary>
    [Theory]
    [InlineData(@"Builds\Fallout 3 (2008-8-22, X360 - Final)\Data\Fallout3.esm")]
    [InlineData(@"Builds\Fallout - New Vegas (2010-8-22, X360 - Final)\Data\FalloutNV.esm")]
    public void TheFallout3AndNewVegasXbox360MastersAreNotLocalized(string relative)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.SampleFile(relative);
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(relative));

        Assert.Null(LocalizedStringTables.TryLoad(master));
    }
}
