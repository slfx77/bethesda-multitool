using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the placed actors' animation sets, rest animations, held weapons and
///     hardpoint tables on both discs (BoS level plan, slice S9c), at the format level: the placement lists, the level
///     <c>.DDF</c> records, the level clump and <c>GLOBAL.CLP</c>. Every figure was measured by the verifier
///     (TestOutput/bos-anm-re-verify-20261013 actors_v.py, hp_v.py) and re-measured with these definitions by S9c
///     scratch/scripts/census_format_s9c.py, never read back from the code under test.
/// </summary>
/// <remarks>
///     Population: every placement whose name keys a class-0 record (<see cref="BosPlacementList" />); per distinct (level,
///     record) the set walk and every non-zero slot tag, looked up in the level clump and parsed strictly; per placement the
///     three weapon hashes (the i-th <c>weapon=</c> property, else the record's), each record's mesh looked up in the level
///     clump, else <c>GLOBAL.CLP</c>, and its <c>+0x13</c>; the rest pose (stance, set, idle, slot, tag); per distinct
///     (level, mesh tag) of a placed actor the hardpoint table's 32 entries (<see cref="BosMeshHardpoint.TableEntries" />;
///     PS2 at <c>+0x22</c> x 16, Xbox at <c>+0xA5</c> x 16; TestOutput/bos-xbox-hardpoints-re-20261013 and its
///     verification, whose placed_tables / census_placed_v figures these are). ⛔ S9c first pinned the first 16 entries
///     only (974 / 964 / 557 / 3,106 on the PS2), missing the 531 non-empty entries at indices 16..31.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosActorAnimationRetailTests
{
    /// <summary>
    ///     ⚑ PS2, 54 levels: 2,568 placed actors over 376 distinct records, every walk ending at its record's end; 10,923
    ///     slot tags, all in the level clump and all parsing strictly; 4,039 weapon hashes, every one naming a record,
    ///     2,987 without a mesh and 1,052 resident (212 in the level clump, 840 in GLOBAL.CLP), their +0x13 0 x886, 1 x161,
    ///     3 x4, 6 x1; sets 0 x2,566 and 1 x2 (GARDEN NPC_chingtsun), whose rest tag equals set 0's on 2,568 of 2,568 (the
    ///     retail outcome equals "always set 0"); idle 0 / 1 / 2 / 3 on 2,190 / 39 / 316 / 23, so 2,545 rest on slot 0 and 23
    ///     on slot 55, over 91 distinct rest animations; 300 actor meshes, 45 without a table, over 32 entries 1,505
    ///     non-empty entries (1,495 orthonormal within 0.01, 676 with a symmetric 3 x 3) and 6,655 empty ones.
    /// </summary>
    [Fact]
    public void Ps2_ActorsRestAndHoldAsTheCensus()
    {
        var build = RequirePs2Build();
        var census = Census.Of(build, BosPlatform.Ps2);

        Assert.Equal((54, 2568, 376, 376), (census.Levels, census.Placed, census.Records, census.Walks));
        Assert.Equal((10923, 10923, 10923), (census.SlotTags, census.SlotTagsInLevel, census.SlotTagsParsing));
        Assert.Equal((4039, 0, 2987, 1052, 212, 840), (census.WeaponHashes, census.WeaponsWithoutRecord,
            census.WeaponsWithoutMesh, census.WeaponsResident, census.WeaponsInLevel, census.WeaponsInGlobal));
        Assert.Equal("0: 886, 1: 161, 3: 4, 6: 1", Join(census.HardpointIndices));
        Assert.Equal("0: 2566, 1: 2", Join(census.SetIndices));
        Assert.Equal(2568, census.RestTagEqualsSetZero);
        Assert.Equal("0: 2190, 1: 39, 2: 316, 3: 23", Join(census.Idle));
        Assert.Equal("0: 2545, 55: 23", Join(census.Slots));
        Assert.Equal(91, census.RestTags.Count);
        Assert.Equal((300, 45, 1505, 1495, 676, 6655), (census.ActorMeshes, census.MeshesWithoutTable,
            census.NonEmptyEntries, census.Orthonormal, census.Symmetric, census.EmptyEntries));
    }

    /// <summary>
    ///     ⚑ Xbox, 53 levels (LAB_2b ships no placement list): 2,501 placed actors over 363 records, every walk ending at
    ///     its record's end; 10,684 slot tags, 10,682 in the level clump and parsing (the two misses: NPC_armpit slot 55,
    ///     77EC6684, in BAR and t_gaz; no idle=3 placement uses it); 3,998 weapon hashes, 2,948 without a mesh, 1,050
    ///     resident (211 level, 839 GLOBAL.CLP), +0x13 0 x885, 1 x160, 3 x4, 6 x1; sets 0 x2,499 and 1 x2; idle 0 / 1 / 2 / 3
    ///     on 2,123 / 39 / 316 / 23, so 2,478 on slot 0 and 23 on slot 55, over 85 rest animations; 288 actor meshes, 37
    ///     without a table (+0xA5 is 0), over 32 entries 1,482 non-empty entries (1,474 orthonormal, 661 symmetric) and
    ///     6,550 empty ones; the 251 tables are byte-identical to their PS2 twins' (same level, same mesh tag) on 251 of
    ///     251 (bos-xbox-hardpoints-re-20261013, CERTAIN in its verification).
    /// </summary>
    [Fact]
    public void Xbox_ActorsRestAsTheCensus()
    {
        var root = RequireXboxTree();
        var ps2 = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(ps2 is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        var census = Census.Of(root, BosPlatform.Xbox);

        Assert.Equal((53, 2501, 363, 363), (census.Levels, census.Placed, census.Records, census.Walks));
        Assert.Equal((10684, 10682, 10682), (census.SlotTags, census.SlotTagsInLevel, census.SlotTagsParsing));
        Assert.Equal((3998, 0, 2948, 1050, 211, 839), (census.WeaponHashes, census.WeaponsWithoutRecord,
            census.WeaponsWithoutMesh, census.WeaponsResident, census.WeaponsInLevel, census.WeaponsInGlobal));
        Assert.Equal("0: 885, 1: 160, 3: 4, 6: 1", Join(census.HardpointIndices));
        Assert.Equal("0: 2499, 1: 2", Join(census.SetIndices));
        Assert.Equal(2501, census.RestTagEqualsSetZero);
        Assert.Equal("0: 2123, 1: 39, 2: 316, 3: 23", Join(census.Idle));
        Assert.Equal("0: 2478, 55: 23", Join(census.Slots));
        Assert.Equal(85, census.RestTags.Count);
        Assert.Equal((288, 37, 1482, 1474, 661, 6550), (census.ActorMeshes, census.MeshesWithoutTable,
            census.NonEmptyEntries, census.Orthonormal, census.Symmetric, census.EmptyEntries));
        Assert.Equal((251, 251), (census.Tables.Count, Census.EqualPs2Twins(ps2, census.Tables)));
    }

    private static string Join(SortedDictionary<int, int> counts)
    {
        return string.Join(", ", counts.Select(static pair => string.Create(CultureInfo.InvariantCulture,
            $"{pair.Key}: {pair.Value}")));
    }

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        return build;
    }

    private static string RequireXboxTree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));
        return extracted;
    }

    /// <summary>The census of one tree (see the class remarks).</summary>
    private sealed class Census
    {

        private readonly HashSet<(string, int)> _records = [];
        private readonly HashSet<(string, uint)> _meshes = [];

        public int Levels { get; private set; }

        public int Placed { get; private set; }

        public int Records => _records.Count;

        public int Walks { get; private set; }

        public int SlotTags { get; private set; }

        public int SlotTagsInLevel { get; private set; }

        public int SlotTagsParsing { get; private set; }

        public int WeaponHashes { get; private set; }

        public int WeaponsWithoutRecord { get; private set; }

        public int WeaponsWithoutMesh { get; private set; }

        public int WeaponsResident { get; private set; }

        public int WeaponsInLevel { get; private set; }

        public int WeaponsInGlobal { get; private set; }

        public SortedDictionary<int, int> HardpointIndices { get; } = [];

        public SortedDictionary<int, int> SetIndices { get; } = [];

        public SortedDictionary<int, int> Idle { get; } = [];

        public SortedDictionary<int, int> Slots { get; } = [];

        public HashSet<uint> RestTags { get; } = [];

        public int RestTagEqualsSetZero { get; private set; }

        public int ActorMeshes => _meshes.Count;

        public int MeshesWithoutTable { get; private set; }

        public int NonEmptyEntries { get; private set; }

        public int EmptyEntries { get; private set; }

        public int Orthonormal { get; private set; }

        public int Symmetric { get; private set; }

        /// <summary>Each placed table's 32 entries, raw, by (upper-case level code, mesh tag).</summary>
        public Dictionary<(string Code, uint Tag), byte[]> Tables { get; } = [];

        public static Census Of(string root, BosPlatform platform)
        {
            var census = new Census();
            var locator = new BosLevelLocator(root);
            foreach (var level in locator.Levels)
            {
                census.Level(root, locator, level, platform);
            }

            return census;
        }

        /// <summary>
        ///     How many of <paramref name="tables" /> (Xbox) equal their PS2 twin's 32 entries: the same level code and mesh
        ///     tag in the PS2 level clump, its table at <c>+0x22</c> x 16.
        /// </summary>
        public static int EqualPs2Twins(string ps2Root, Dictionary<(string Code, uint Tag), byte[]> tables)
        {
            var locator = new BosLevelLocator(ps2Root);
            var levels = new Dictionary<string, BosLevelDirectory>(StringComparer.Ordinal);
            foreach (var level in locator.Levels)
            {
                levels.TryAdd(level.Code.ToUpperInvariant(), level);
            }

            var equal = 0;
            foreach (var group in tables.GroupBy(static pair => pair.Key.Code))
            {
                if (!levels.TryGetValue(group.Key, out var level) ||
                    locator.Resolve(level.DirectoryPath + "/" + level.Code + ".clp") is not { } clumpPath)
                {
                    continue;
                }

                using var stream = File.OpenRead(Full(ps2Root, clumpPath));
                if (!BosClumpFile.TryOpen(stream, clumpPath, out var clump, out _))
                {
                    continue;
                }

                foreach (var (key, xbox) in group)
                {
                    if (!clump.TryFind(key.Tag, out var section))
                    {
                        continue;
                    }

                    var mesh = BosClumpFile.ReadSection(stream, section);
                    var table = BosMeshHardpoint.QwordLength * mesh[BosMeshHardpoint.TableQwordOffset];
                    var length = BosMeshHardpoint.TableEntries * BosMeshHardpoint.EntryLength;
                    equal += table + length <= mesh.Length && mesh.AsSpan(table, length).SequenceEqual(xbox) ? 1 : 0;
                }
            }

            return equal;
        }

        private void Level(string root, BosLevelLocator locator, BosLevelDirectory level, BosPlatform platform)
        {
            var dataBytes = File.ReadAllBytes(Full(root, level.DataFilePath));
            if (!BosLevelLocator.TryReadLevelRecord(dataBytes, level.Code, out var levelRecord, out _) ||
                locator.Resolve(level.DirectoryPath + "/" + level.Code + ".clp") is not { } clumpPath)
            {
                return;
            }

            var dataFile = BosDataFile.Parse(dataBytes, level.Code);
            using var clumpStream = File.OpenRead(Full(root, clumpPath));
            if (!BosClumpFile.TryOpen(clumpStream, clumpPath, out var clump, out _) ||
                !clump.TryFind(levelRecord.Slots[BosLevelRecord.PlacementSlot].Tag, out var placementSection))
            {
                return;
            }

            Levels++;
            var list = BosPlacementList.Parse(BosClumpFile.ReadSection(clumpStream, placementSection), dataFile, level.Code);
            var records = new Dictionary<uint, BosDataRecord>();
            foreach (var record in dataFile.Records)
            {
                records.TryAdd(record.Hash, record);
            }

            using var global = locator.Resolve(level.DataRoot + "/global.clp") is { } globalPath
                ? File.OpenRead(Full(root, globalPath))
                : null;
            BosClumpFile? globalClump = null;
            if (global is not null && BosClumpFile.TryOpen(global, "global.clp", out var opened, out _))
            {
                globalClump = opened;
            }

            BosDataRecord? Lookup(uint hash) => records.TryGetValue(hash, out var found) ? found : null;
            foreach (var placement in list.Entries)
            {
                if (placement.Kind != BosPlacementKind.Record || placement.Record is not { Type: 0 } actor)
                {
                    continue;
                }

                Placed++;
                var payload = BosDataFile.Read(dataBytes, actor).ToArray();
                Assert.True(BosActorAnimationSets.TryRead(payload, out var sets, out var error), error);
                if (_records.Add((level.Code, actor.Index)))
                {
                    Walks++;
                    CountSlots(sets, clump, clumpStream);
                }

                CountWeapons(placement, payload, Lookup, dataBytes, (clump, clumpStream), (globalClump, global));
                CountRest(placement, payload, sets, Lookup, dataBytes);
                var meshTag = BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(0x30));
                if (meshTag != 0 && clump.TryFind(meshTag, out var meshSection) && _meshes.Add((level.Code, meshTag)))
                {
                    CountHardpoints(platform, (level.Code.ToUpperInvariant(), meshTag),
                        BosClumpFile.ReadSection(clumpStream, meshSection));
                }
            }
        }

        private void CountSlots(BosActorAnimationSets sets, BosClumpFile clump, Stream stream)
        {
            foreach (var tag in sets.Sets.SelectMany(static set => set.Slots).Where(static tag => tag != 0))
            {
                SlotTags++;
                if (!clump.TryFind(tag, out var section))
                {
                    continue;
                }

                SlotTagsInLevel++;
                SlotTagsParsing += BosAnimation.TryParse(BosClumpFile.ReadSection(stream, section), "anm",
                    BosAnimationTail.None, out _, out _)
                    ? 1
                    : 0;
            }
        }

        private void CountWeapons(BosPlacement placement, byte[] payload, Func<uint, BosDataRecord?> lookup,
            byte[] dataBytes, (BosClumpFile Clump, Stream Stream) level, (BosClumpFile? Clump, Stream? Stream) global)
        {
            for (var slot = 0; slot < BosActorRestAnimation.WeaponSlots; slot++)
            {
                var value = BosActorRestAnimation.Property(placement.Properties, BosActorRestAnimation.WeaponProperty, slot);
                var hash = value is not null
                    ? BosActorRestAnimation.WeaponHash(value)
                    : BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(BosActorRestAnimation.WeaponTableOffset + 4 * slot));
                if (hash == 0)
                {
                    continue;
                }

                WeaponHashes++;
                if (lookup(hash) is not { } weapon)
                {
                    WeaponsWithoutRecord++;
                    continue;
                }

                var mesh = BinaryPrimitives.ReadUInt32LittleEndian(BosDataFile.Read(dataBytes, weapon)[0x30..]);
                if (mesh == 0)
                {
                    WeaponsWithoutMesh++;
                    continue;
                }

                byte[] bytes;
                if (level.Clump.TryFind(mesh, out var section))
                {
                    WeaponsInLevel++;
                    bytes = BosClumpFile.ReadSection(level.Stream, section);
                }
                else if (global.Clump is not null && global.Clump.TryFind(mesh, out section))
                {
                    WeaponsInGlobal++;
                    bytes = BosClumpFile.ReadSection(global.Stream!, section);
                }
                else
                {
                    continue;
                }

                WeaponsResident++;
                Add(HardpointIndices, bytes[BosMeshHardpoint.IndexOffset]);
            }
        }

        private void CountRest(BosPlacement placement, byte[] payload, BosActorAnimationSets sets,
            Func<uint, BosDataRecord?> lookup, byte[] dataBytes)
        {
            var weapon = BosActorRestAnimation.FirstWeapon(placement.Properties, payload, lookup);
            var stance = weapon is null ? 0 : BosActorRestAnimation.Stance(BosDataFile.Read(dataBytes, weapon.Record)) ?? 0;
            var set = sets.SetFor(stance);
            Add(SetIndices, set);
            var idle = BosActorRestAnimation.IdleState(placement.Properties);
            Add(Idle, idle);
            var slot = BosActorRestAnimation.StartSlot(idle)!.Value;
            Add(Slots, slot);
            var tag = sets.Sets[set].Slots[slot];
            RestTags.Add(tag);
            RestTagEqualsSetZero += tag == sets.Sets[0].Slots[slot] ? 1 : 0;
        }

        private void CountHardpoints(BosPlatform platform, (string Code, uint Tag) key, byte[] mesh)
        {
            for (var index = 0; index < BosMeshHardpoint.TableEntries; index++)
            {
                if (!BosMeshHardpoint.TryRead(platform, mesh, index, out var hardpoint, out var error))
                {
                    MeshesWithoutTable += index == 0 && error.Contains("no hardpoint table", StringComparison.Ordinal)
                        ? 1
                        : 0;
                    return;
                }

                if (index == 0)
                {
                    var qword = platform == BosPlatform.Xbox
                        ? mesh[BosMeshHardpoint.XboxTableQwordOffset]
                        : mesh[BosMeshHardpoint.TableQwordOffset];
                    Tables[key] = mesh.AsSpan(BosMeshHardpoint.QwordLength * qword,
                        BosMeshHardpoint.TableEntries * BosMeshHardpoint.EntryLength).ToArray();
                }

                if (hardpoint.IsEmpty)
                {
                    EmptyEntries++;
                    continue;
                }

                NonEmptyEntries++;
                (float X, float Y, float Z)[] axes = [hardpoint.X, hardpoint.Y, hardpoint.Z];
                var worst = 0.0;
                for (var i = 0; i < 3; i++)
                {
                    for (var j = 0; j < 3; j++)
                    {
                        var dot = (double)axes[i].X * axes[j].X + (double)axes[i].Y * axes[j].Y +
                                  (double)axes[i].Z * axes[j].Z;
                        worst = Math.Max(worst, Math.Abs(dot - (i == j ? 1.0 : 0.0)));
                    }
                }

                Orthonormal += worst <= 0.01 ? 1 : 0;
                var frame = hardpoint.Frame;
                double[] rotation = [frame.R00, frame.R01, frame.R02, frame.R10, frame.R11, frame.R12, frame.R20,
                    frame.R21, frame.R22];
                var symmetric = true;
                for (var i = 0; i < 3; i++)
                {
                    for (var j = 0; j < 3; j++)
                    {
                        symmetric &= Math.Abs(rotation[3 * i + j] - rotation[3 * j + i]) < 1e-3;
                    }
                }

                Symmetric += symmetric ? 1 : 0;
            }
        }

        private static void Add(SortedDictionary<int, int> counts, int key)
        {
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }

        private static string Full(string root, string path)
        {
            return Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
