using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the alternate-texture harvest (<c>MODS</c> on the model-bearing base
///     records) on the three big-endian Xbox 360 masters. Before 2026-10-22 the parser read every entry field in the
///     record's byte order and harvested nothing from any of them. The pinned figures come from an independent Python
///     read of the masters (TestOutput/console-esm-be-alt-textures-20261022/receipts): the count is big-endian, the
///     entries little-endian, and the harvest equals the PC twin's record for record (Skyrim in order; New Vegas
///     and Fallout 3 store many lists reversed, 210 of 322 and 67 of 149 harvested records, and keep that order here).
///     <para>
///         Each master is parsed once per run: the first test that needs it copies the harvest out of the loaded
///         result (<see cref="Harvests" />), so the shared cache, which holds one of these masters at a time, never
///         has to parse it again for this class.
///     </para>
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class AlternateTextureXbox360RetailTests
{
    private const string Skyrim = "Skyrim";
    private const string NewVegas = "New Vegas";
    private const string Fallout3 = "Fallout 3";

    /// <summary>Each master's harvest, by full path, copied out of the loaded result once.</summary>
    private static readonly ConcurrentDictionary<string, Lazy<Task<Dictionary<uint, AlternateTextureEntry[]>>>>
        Harvests = new(StringComparer.OrdinalIgnoreCase);

    [Theory]
    [InlineData(Skyrim, 1651, 2010)]
    [InlineData(NewVegas, 322, 1321)]
    [InlineData(Fallout3, 149, 330)]
    public async Task TheXbox360MastersHarvestEveryAlternateTextureList(string game, int records, int entries)
    {
        var harvest = await LoadHarvestAsync(game);

        Assert.Equal(records, harvest.Count);
        Assert.Equal(entries, harvest.Values.Sum(list => list.Length));
    }

    [Fact]
    public async Task SkyrimKeepsThePcOrder()
    {
        var harvest = await LoadHarvestAsync(Skyrim);

        // ACTI 0x0010FC10 (the Blackreach ore vein) and STAT 0x0001542D, each equal to the PC twin.
        AlternateTextureEntry[] oreVein = [new("MineOreBlackreach02:3", 0x000A9293, 1)];
        AlternateTextureEntry[] streamBend =
        [
            new("TundraStreamBend01:0", 0x00024E2F, 4),
            new("DirtDecal", 0x00024E2F, 1)
        ];

        Assert.Equal(oreVein, harvest[0x0010FC10]);
        Assert.Equal(streamBend, harvest[0x0001542D]);
    }

    [Theory]
    [InlineData(NewVegas)]
    [InlineData(Fallout3)]
    public async Task FalloutListsKeepTheStoredXbox360Order(string game)
    {
        var harvest = await LoadHarvestAsync(game);

        // DOOR 0x00019CF5 in both games: the PC masters store the :19 entry first, the Xbox 360 masters the :18
        // entry; the harvest keeps the source's order.
        AlternateTextureEntry[] stored =
        [
            new("OffDoorSmMetal01:18", 0x00000028, 3),
            new("OffDoorSmMetal01:19", 0x00000028, 4)
        ];

        Assert.Equal(stored, harvest[0x00019CF5]);
    }

    [Fact]
    public async Task NewVegasKeepsTheAtomicWranglerBillboard()
    {
        var harvest = await LoadHarvestAsync(NewVegas);

        // STAT 0x00177F96, the entry AlternateTextureHarvestIntegrationTests pins on the PC master.
        var billboard = Assert.Single(harvest[0x00177F96]);

        Assert.Equal(new AlternateTextureEntry("BB04:13", 0x0016A885, 1), billboard);
    }

    private static async Task<Dictionary<uint, AlternateTextureEntry[]>> LoadHarvestAsync(string game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = game switch
        {
            Skyrim => RealAssetPaths.Consoles.SkyrimX360Master(),
            NewVegas => RealAssetPaths.NewVegasBuilds.X360Final2010(),
            Fallout3 => RealAssetPaths.Consoles.Fallout3X360Master(),
            _ => throw new ArgumentOutOfRangeException(nameof(game))
        };
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("The " + game + " Xbox 360 master"));

        return await Harvests.GetOrAdd(
            Path.GetFullPath(master),
            path => new Lazy<Task<Dictionary<uint, AlternateTextureEntry[]>>>(
                () => ReadHarvestAsync(path, TestContext.Current.CancellationToken),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    private static async Task<Dictionary<uint, AlternateTextureEntry[]>> ReadHarvestAsync(
        string master, CancellationToken cancellationToken)
    {
        // Cache-owned result: never dispose it. The copy outlives its eviction.
        var result = await RealAssetEsmCache.LoadAsync(master, cancellationToken);
        return result.Records.AlternateTexturesByFormId.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }
}