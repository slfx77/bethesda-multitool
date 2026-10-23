using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the game-scoped fixed little-endian overlay on the Skyrim Xbox 360
///     master's decoded records (the records view). Skyrim reads its own measured fields, never the New Vegas offsets.
///     The pinned figures come from an independent Python read of the master and its PC twin
///     (TestOutput/console-esm-be-alt-textures-20261022/receipts): WEAP DNAM's Flags (+12) read little-endian equal
///     the PC values on 2,484 of 2,484 weapons, where the New Vegas overlay's big-endian reading differed on the
///     1,377 non-zero ones; ADDN DNAM's Flags (+2) and BPTD BPND's impact data sets (+68, +72) are little-endian.
///     <para>
///         The master is parsed once per run: the first test decodes every value the class checks and keeps only
///         those (<see cref="Snapshots" />), so the shared cache, which holds one Xbox 360 master at a time, never
///         has to parse it again for this class.
///     </para>
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimFixedLeXbox360RetailTests
{
    /// <summary>WEAP DNAM Flags over the 2,484 retail weapons, as the PC master stores them.</summary>
    private static readonly Dictionary<long, int> RetailWeaponFlags = new()
    {
        [0] = 1107, [8] = 10, [24] = 1, [64] = 1320, [65] = 1, [72] = 4, [80] = 1, [136] = 27, [168] = 3,
        [192] = 1, [200] = 9
    };

    /// <summary>ADDN DNAM Flags over the 89 retail addon nodes, as the PC master stores them.</summary>
    private static readonly Dictionary<long, int> RetailAddonNodeFlags = new() { [1] = 84, [3] = 5 };

    /// <summary>The decoded values, by the master's full path, read out of the loaded result once.</summary>
    private static readonly ConcurrentDictionary<string, Lazy<Task<OverlaySnapshot>>> Snapshots =
        new(StringComparer.OrdinalIgnoreCase);

    [Fact]
    public async Task WeaponFlagsDecodeAsThePcMasterStoresThem()
    {
        var snapshot = await LoadSnapshotAsync();

        Assert.Equal(2484, snapshot.WeaponFlags.Count);
        Assert.All(snapshot.WeaponFlags.Values, flags => Assert.Single(flags));

        var histogram = snapshot.WeaponFlags.Values
            .GroupBy(flags => flags[0])
            .ToDictionary(group => group.Key, group => group.Count());

        Assert.Equal(RetailWeaponFlags, histogram);

        // The Steel Sword: 0x40 on PC; the New Vegas overlay read it as 0x4000.
        Assert.Equal(0x40L, Assert.Single(snapshot.WeaponFlags[0x00013989]));
    }

    [Fact]
    public async Task AddonNodeFlagsDecodeLittleEndian()
    {
        var snapshot = await LoadSnapshotAsync();
        var nodes = snapshot.AddonNodes.Select(node => Assert.Single(node)).ToList();

        var flags = nodes
            .GroupBy(node => node.Flags)
            .ToDictionary(group => group.Key, group => group.Count());

        Assert.Equal(89, nodes.Count);
        Assert.Equal(RetailAddonNodeFlags, flags);
        Assert.All(nodes, node => Assert.Equal(0L, node.Cap));
    }

    [Fact]
    public async Task BodyPartImpactDataSetsDecodeLittleEndian()
    {
        var snapshot = await LoadSnapshotAsync();
        var parts = snapshot.BodyParts;

        // 76 body part nodes: 64 carry no impact data set, 12 carry 0x0001F82A in both slots.
        Assert.Equal(76, parts.Count);
        Assert.Equal(12, parts.Count(part => part.Severable == 0x0001F82A));
        Assert.Equal(12, parts.Count(part => part.Explodable == 0x0001F82A));
        Assert.Equal(64, parts.Count(part => part.Severable is null));
        Assert.Equal(64, parts.Count(part => part.Explodable is null));
    }

    private static async Task<OverlaySnapshot> LoadSnapshotAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Consoles.SkyrimX360Master();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("The Skyrim Xbox 360 master"));

        var snapshot = await Snapshots.GetOrAdd(
            Path.GetFullPath(master),
            path => new Lazy<Task<OverlaySnapshot>>(
                () => ReadSnapshotAsync(path, TestContext.Current.CancellationToken),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        Assert.Equal(BethesdaGame.Skyrim, snapshot.Game);
        return snapshot;
    }

    private static async Task<OverlaySnapshot> ReadSnapshotAsync(string master, CancellationToken cancellationToken)
    {
        // Cache-owned result: never dispose it. The trees decode lazily through its open file, so every value the
        // class checks is read here, while it is loaded.
        var result = await RealAssetEsmCache.LoadAsync(master, cancellationToken);
        var records = result.Records.GenericRecords;

        var weaponFlags = RecordsOfType(records, "WEAP").ToDictionary(
            weapon => weapon.FormId,
            weapon => Subrecords(weapon, "DNAM").Select(dnam => IntegerAt(dnam, "Flags")).ToArray());
        var addonNodes = RecordsOfType(records, "ADDN")
            .Select(node => Subrecords(node, "DNAM").Select(ReadAddonNode).ToArray())
            .ToList();
        var bodyParts = RecordsOfType(records, "BPTD")
            .SelectMany(record => Subrecords(record, "BPND"))
            .Select(part => new BodyPartData(
                FormIdAt(part, "Severable - Impact DataSet"), FormIdAt(part, "Explodable - Impact DataSet")))
            .ToList();

        return new OverlaySnapshot(result.Records.Game, weaponFlags, addonNodes, bodyParts);
    }

    private static AddonNodeData ReadAddonNode(DecodedNode dnam)
    {
        return new AddonNodeData(IntegerAt(dnam, "Flags"), IntegerAt(dnam, "Master Particle System Cap"));
    }

    private static List<GenericEsmRecord> RecordsOfType(List<GenericEsmRecord> records, string type)
    {
        return records.Where(record => record.RecordType == type).ToList();
    }

    /// <summary>Every decoded (not raw) node of <paramref name="signature" /> in the record's tree, in order.</summary>
    private static List<DecodedNode> Subrecords(GenericEsmRecord record, string signature)
    {
        var tree = record.DecodedTree;
        Assert.NotNull(tree);
        var found = new List<DecodedNode>();
        Collect(tree, signature, found);
        return found;
    }

    private static void Collect(IEnumerable<DecodedNode> nodes, string signature, List<DecodedNode> found)
    {
        foreach (var node in nodes)
        {
            if (node.Signature == signature && !node.IsRaw)
            {
                found.Add(node);
                continue;
            }

            Collect(node.Children, signature, found);
        }
    }

    private static long IntegerAt(DecodedNode subrecord, string label)
    {
        return Assert.IsType<long>(Assert.Single(subrecord.Children, child => child.Label == label).RawValue);
    }

    private static uint? FormIdAt(DecodedNode subrecord, string label)
    {
        return Assert.Single(subrecord.Children, child => child.Label == label).FormId;
    }

    /// <summary>One ADDN DNAM as decoded: its Flags (+2) and Master Particle System Cap (+0).</summary>
    private sealed record AddonNodeData(long Flags, long Cap);

    /// <summary>One BPTD BPND as decoded: its two impact data set FormIDs (+68, +72), null when zero.</summary>
    private sealed record BodyPartData(uint? Severable, uint? Explodable);

    /// <summary>
    ///     Everything the class checks, decoded once: the loaded game, each WEAP's DNAM Flags (one per DNAM node, by
    ///     FormID), each ADDN's DNAM nodes, and every BPTD's BPND nodes.
    /// </summary>
    private sealed record OverlaySnapshot(
        BethesdaGame Game,
        Dictionary<uint, long[]> WeaponFlags,
        List<AddonNodeData[]> AddonNodes,
        List<BodyPartData> BodyParts);
}