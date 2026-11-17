using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) on the build masters of Fallout 3 and New Vegas. (1) Each master's NPC
///     inventories (CNTO) and faction lists (SNAM) are read in that master's stored order: most console lists are the
///     reverse of the PC master's, many are identical, and no layer reorders them, so the reversed and identical
///     counts below are the masters' own. (2) PROJ DATA of 68 bytes reads its three tail FormIDs (Sound - Countdown,
///     Sound - Disable, Default Weapon Source) on every master, console and PC, and no rotation. The pinned figures
///     come from an independent Python read of the masters (2026-11-16; the design's typed_order_counts.txt and
///     proj_tail_pins.txt), not from the code under test: if a run gives other values, re-derive them with that
///     script before touching an expected value.
///     <para>
///         Each master is parsed once per run: the first test that needs it copies what these tests read out of the
///         cache-owned result (<see cref="Snapshots" />), so the shared cache never has to parse it again for this
///         class.
///     </para>
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ConsoleListOrderRetailTests
{
    private const string NewVegasX360 = "New Vegas Xbox 360 (2010-8-22)";
    private const string NewVegasPs3 = "New Vegas PS3 (2010-9-5)";
    private const string NewVegasDisc2010 = "New Vegas Steam Disc (2010-9-16)";
    private const string Fallout3X360 = "Fallout 3 Xbox 360 (2008-8-22)";
    private const string Fallout3Steam2026 = "Fallout 3 Steam (2026-2-15)";

    private const string Identical = "identical";
    private const string Reversed = "reversed";
    private const string Both = "both";
    private const string Permuted = "permuted";
    private const string Differs = "differs";

    private const uint NewVegasShortWeaponSource = 0x000E2BEC;

    /// <summary>The five New Vegas PC 68-byte projectiles whose Default Weapon Source is nonzero.</summary>
    private static readonly uint[] NewVegasShortProjectiles =
    [
        0x000E2C20,
        0x000E2C21,
        0x000E2C22,
        0x000E2C23,
        0x000E2C24
    ];

    /// <summary>Each master's snapshot, by full path, copied out of the loaded result once.</summary>
    private static readonly ConcurrentDictionary<string, Lazy<Task<Snapshot>>> Snapshots =
        new(StringComparer.OrdinalIgnoreCase);

    [Theory]
    [InlineData(NewVegasX360, NewVegasDisc2010, 2830, 2170, 423, 1, 236, 2838, 2154, 538, 146)]
    [InlineData(NewVegasPs3, NewVegasDisc2010, 2830, 2171, 422, 1, 236, 2838, 2154, 538, 146)]
    [InlineData(Fallout3X360, Fallout3Steam2026, 1067, 897, 151, 0, 19, 968, 712, 150, 106)]
    public async Task ConsoleLists_KeepTheirStoredOrder(string console, string pc,
        int inventoryLists, int inventoriesReversed, int inventoriesIdentical, int inventoriesPermuted,
        int inventoriesDiffer, int factionLists, int factionsReversed, int factionsIdentical, int factionsDiffer)
    {
        var consoleSnapshot = await LoadSnapshotAsync(console);
        var pcSnapshot = await LoadSnapshotAsync(pc);

        var inventories = Classify(consoleSnapshot.Inventories, pcSnapshot.Inventories);
        var factions = Classify(consoleSnapshot.Factions, pcSnapshot.Factions);

        Assert.Equal(inventoryLists, inventories.Values.Sum());
        Assert.Equal(inventoriesReversed, inventories[Reversed]);
        Assert.Equal(inventoriesIdentical, inventories[Identical]);
        Assert.Equal(0, inventories[Both]);
        Assert.Equal(inventoriesPermuted, inventories[Permuted]);
        Assert.Equal(inventoriesDiffer, inventories[Differs]);

        Assert.Equal(factionLists, factions.Values.Sum());
        Assert.Equal(factionsReversed, factions[Reversed]);
        Assert.Equal(factionsIdentical, factions[Identical]);
        Assert.Equal(0, factions[Both]);
        Assert.Equal(0, factions[Permuted]);
        Assert.Equal(factionsDiffer, factions[Differs]);
    }

    [Fact]
    public async Task Fallout3Projectiles_ReadTheirTailLinks()
    {
        var projectiles = (await LoadSnapshotAsync(Fallout3X360)).Projectiles;

        // MineFragProjectile: WPNMineTick, WPNMineDisarm, WeapMineFrag.
        Assert.Equal(52, projectiles.Count);
        Assert.Equal((0x00040D4Fu, 0x0007E91Fu, 0x0000433Cu, 0), projectiles[0x000043FA]);
        Assert.Equal(4, projectiles.Values.Count(projectile => projectile.Countdown != 0));
        Assert.Equal(3, projectiles.Values.Count(projectile => projectile.Disable != 0));
        Assert.Equal(6, projectiles.Values.Count(projectile => projectile.WeaponSource != 0));

        // The 68-byte DATA holds no rotation and no bounce multiplier: none of the four is read, not even as 0.0.
        Assert.All(projectiles.Values, projectile => Assert.Equal(0, projectile.StoredTail));
    }

    [Fact]
    public async Task Fallout3PcProjectiles_HoldNoRotationOrBounce()
    {
        var pc = (await LoadSnapshotAsync(Fallout3Steam2026)).Projectiles;

        // Predicted from proj_lengths.out.txt (2026-11-16): 52 PROJ, every DATA 68 bytes.
        Assert.Equal(52, pc.Count);
        Assert.All(pc.Values, projectile => Assert.Equal(0, projectile.StoredTail));
    }

    [Fact]
    public async Task NewVegasProjectiles_HoldTheFourFieldsByTheirStoredBlock()
    {
        var console = (await LoadSnapshotAsync(NewVegasX360)).Projectiles;
        var pc = (await LoadSnapshotAsync(NewVegasDisc2010)).Projectiles;

        // Predicted from proj_lengths.out.txt (2026-11-16): the Xbox 360 master's 94 DATA are all 84 bytes; the
        // 2010 PC master holds 75 of 84 bytes and 19 of 68. The decision is the stored block, never the game: a New
        // Vegas record with the 68-byte block lacks the four fields as a Fallout 3 one does.
        Assert.Equal(94, console.Count);
        Assert.All(console.Values, projectile => Assert.Equal(4, projectile.StoredTail));
        Assert.Equal(19, pc.Values.Count(projectile => projectile.StoredTail == 0));
        Assert.Equal(pc.Count - 19, pc.Values.Count(projectile => projectile.StoredTail == 4));

        // BBProjectile: 68 bytes on the PC master, 84 on the Xbox 360 one. MineFragProjectile: 84 on both.
        Assert.Equal(0, pc[0x0003BF09].StoredTail);
        Assert.Equal(4, console[0x0003BF09].StoredTail);
        Assert.Equal(4, pc[0x000043FA].StoredTail);
    }

    [Fact]
    public async Task Fallout3Projectiles_MatchThePcMaster()
    {
        var console = (await LoadSnapshotAsync(Fallout3X360)).Projectiles;
        var pc = (await LoadSnapshotAsync(Fallout3Steam2026)).Projectiles;

        Assert.Equal(52, console.Count);
        Assert.Equal(52, pc.Count);
        Assert.All(console, pair =>
        {
            Assert.True(pc.TryGetValue(pair.Key, out var twin), $"0x{pair.Key:X8} is missing from the PC master");
            Assert.Equal(Links(twin), Links(pair.Value));
        });
        Assert.Equal(4, pc.Values.Count(projectile => projectile.Countdown != 0));
        Assert.Equal(3, pc.Values.Count(projectile => projectile.Disable != 0));
        Assert.Equal(6, pc.Values.Count(projectile => projectile.WeaponSource != 0));
    }

    [Fact]
    public async Task NewVegasShortProjectiles_ReadTheirWeaponSource()
    {
        var pc = (await LoadSnapshotAsync(NewVegasDisc2010)).Projectiles;
        var console = (await LoadSnapshotAsync(NewVegasX360)).Projectiles;

        Assert.All(NewVegasShortProjectiles,
            formId => Assert.Equal(NewVegasShortWeaponSource, pc[formId].WeaponSource));
        Assert.Equal(94, console.Count);
        Assert.All(console, pair =>
        {
            Assert.True(pc.TryGetValue(pair.Key, out var twin), $"0x{pair.Key:X8} is missing from the PC master");
            Assert.Equal(Links(pair.Value), Links(twin));
        });
    }

    private static (uint Countdown, uint Disable, uint WeaponSource) Links(
        (uint Countdown, uint Disable, uint WeaponSource, int StoredTail) projectile)
    {
        return (projectile.Countdown, projectile.Disable, projectile.WeaponSource);
    }

    /// <summary>How many of Rotation X/Y/Z and Bouncy Mult the record holds: 0 (a 68-byte DATA) or 4 (84).</summary>
    private static int StoredTailFields(ProjectileRecord projectile)
    {
        return (projectile.RotationX.HasValue ? 1 : 0) + (projectile.RotationY.HasValue ? 1 : 0) +
               (projectile.RotationZ.HasValue ? 1 : 0) + (projectile.BounceMultiplier.HasValue ? 1 : 0);
    }

    /// <summary>
    ///     Counts, for every NPC present once in both masters whose list holds 2 or more entries on either side, how
    ///     the console list compares with the PC list.
    /// </summary>
    private static Dictionary<string, int> Classify<T>(Dictionary<uint, T[]> console, Dictionary<uint, T[]> pc)
    {
        var classes = new Dictionary<string, int>
        {
            [Identical] = 0,
            [Reversed] = 0,
            [Both] = 0,
            [Permuted] = 0,
            [Differs] = 0
        };

        foreach (var (formId, consoleList) in console)
        {
            if (!pc.TryGetValue(formId, out var pcList) || Math.Max(consoleList.Length, pcList.Length) < 2)
            {
                continue;
            }

            classes[ClassOf(consoleList, pcList)]++;
        }

        return classes;
    }

    private static string ClassOf<T>(T[] console, T[] pc)
    {
        if (console.Length != pc.Length)
        {
            return Differs;
        }

        var identical = console.SequenceEqual(pc);
        var reversed = console.SequenceEqual(Enumerable.Reverse(pc));
        if (identical && reversed)
        {
            return Both;
        }

        if (identical)
        {
            return Identical;
        }

        if (reversed)
        {
            return Reversed;
        }

        return console.Order().SequenceEqual(pc.Order()) ? Permuted : Differs;
    }

    private static async Task<Snapshot> LoadSnapshotAsync(string master)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = master switch
        {
            NewVegasX360 => RealAssetPaths.NewVegasBuilds.X360Final2010(),
            NewVegasPs3 => RealAssetPaths.NewVegasBuilds.Ps3Final2010(),
            NewVegasDisc2010 => RealAssetPaths.NewVegasBuilds.SteamDisc2010(),
            Fallout3X360 => RealAssetPaths.Consoles.Fallout3X360Master(),
            Fallout3Steam2026 => RealAssetPaths.Fallout3Builds.Steam2026(),
            _ => throw new ArgumentOutOfRangeException(nameof(master))
        };
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The " + master + " master"));

        return await Snapshots.GetOrAdd(
            Path.GetFullPath(path),
            key => new Lazy<Task<Snapshot>>(
                () => ReadSnapshotAsync(key, TestContext.Current.CancellationToken),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    private static async Task<Snapshot> ReadSnapshotAsync(string master, CancellationToken cancellationToken)
    {
        // Cache-owned result: never dispose it. The copy outlives its eviction.
        var result = await RealAssetEsmCache.LoadAsync(master, cancellationToken);
        var npcs = Unique(result.Records.Npcs, npc => npc.FormId);
        var projectiles = Unique(result.Records.Projectiles, projectile => projectile.FormId);

        return new Snapshot(
            npcs.ToDictionary(
                npc => npc.FormId,
                npc => npc.Inventory.Select(item => (Item: item.ItemFormId, item.Count)).ToArray()),
            npcs.ToDictionary(
                npc => npc.FormId,
                npc => npc.Factions.Select(faction => (Faction: faction.FactionFormId, faction.Rank)).ToArray()),
            projectiles.ToDictionary(
                projectile => projectile.FormId,
                projectile => (
                    Countdown: projectile.CountdownSound,
                    Disable: projectile.DeactivateSound,
                    WeaponSource: projectile.DefaultWeaponSource,
                    StoredTail: StoredTailFields(projectile))));
    }

    /// <summary>
    ///     The records whose FormID occurs once in the master (a repeated FormID is left out, as measured).
    /// </summary>
    private static List<T> Unique<T>(List<T> records, Func<T, uint> formId)
    {
        return records.GroupBy(formId).Where(group => group.Count() == 1).Select(group => group.First()).ToList();
    }

    /// <summary>What these tests read from one master, copied out of the cache-owned result.</summary>
    private sealed record Snapshot(
        Dictionary<uint, (uint Item, int Count)[]> Inventories,
        Dictionary<uint, (uint Faction, sbyte Rank)[]> Factions,
        Dictionary<uint, (uint Countdown, uint Disable, uint WeaponSource, int StoredTail)> Projectiles);
}
