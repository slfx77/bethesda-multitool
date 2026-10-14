using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the weapon hardpoint tables on both discs (BoS level plan, slice S9c, the
///     Xbox branch): every Xbox table at <c>16 x +0xA5</c> against its PS2 twin's at <c>16 x +0x22</c>, the 32-entry
///     extent, the locator control, and every drawn Xbox first weapon against its PS2 twin. Every figure was measured by
///     TestOutput/bos-xbox-hardpoints-re-20261013 and independently by bos-xbox-hardpoints-re-verify-20261013
///     (census_tables_v.py, probe_after_table.py, after_table_twins_v.py, extent_loose_v.py, census_placed_v.py; all
///     CERTAIN in its section 5), never read back from the code under test.
/// </summary>
/// <remarks>
///     Twins: an Xbox mesh section (<see cref="BosXboxMesh.TryParse" />) and the PS2 section of the same clump path and
///     tag (<see cref="BosMeshRetailCorpus.TwinKey" />) whose layout reads (<see cref="BosPs2Mesh.TryReadLayout" />). The
///     Xbox "next structure" is the shadow header at <c>16 x +0xA7</c> when that byte is not 0, else the index buffer at
///     <c>+0x1C</c>; the PS2 table must fit before the first submesh. A plausible entry has a bone in 0..63 and axes that
///     are orthonormal within 0.01 (strict) or mutually orthogonal with equal lengths within 1% (loose: the 14
///     uniformly scaled retail frames, e.g. 0.9091 on 4790A031 and 1.6 on 82A24184).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosMeshHardpointRetailTests
{
    private const int MaximumMeshBytes = 4 * 1024 * 1024;

    private const int TableLength = BosMeshHardpoint.TableEntries * BosMeshHardpoint.EntryLength;

    private const double AxisTolerance = 0.001;

    private const double TranslationTolerance = 0.05;

    /// <summary>
    ///     ⚑ 2,358 Xbox mesh sections, 599 with a table (<c>+0xA5</c> not 0; robtur.clp's is the one without a PS2 twin);
    ///     2,356 twins, "no table" agreeing on 2,356 (PS2 <c>+0x22</c> inside the header exactly when <c>+0xA5</c> is 0);
    ///     598 twin tables, byte-identical over 32 entries on 598, their 4,762 non-empty entries (4,748 orthonormal) all
    ///     verbatim at <c>16 x +0xA5 + 0x34 k</c>. Extent: 32 entries fit before the next structure on 599 of 599 Xbox
    ///     tables and 33 on only 244; 32 fit before the first submesh on 598 of 598 PS2 tables; no plausible entry at index
    ///     32 or above on either console; the bytes after the 32nd entry are non-zero on 599 of 599 Xbox tables and
    ///     identical to the PS2 twin's over the shorter of the two spans (the PS2 head ends at its first submesh) on 598
    ///     of 598. ⛔ Locator control (every non-empty PS2 entry k
    ///     verbatim at 16 x byte + 0x34 k): <c>+0xA5</c> 598, the best rival <c>+0x1D</c> 43, <c>+0xA4</c> (the variant
    ///     table) 0, <c>+0xA6</c> 0.
    /// </summary>
    [Fact]
    public void EveryXboxTableIsItsPs2TwinsAtA5()
    {
        var ps2 = Ps2Heads(BosMeshRetailCorpus.RequirePs2Data());
        var resx = BosMeshRetailCorpus.RequireXboxResx();
        var census = new TableCensus();
        foreach (var section in BosMeshRetailCorpus.Sections(resx, out _, out _))
        {
            if (section.Section.Size > MaximumMeshBytes)
            {
                continue;
            }

            var bytes = BosMeshRetailCorpus.Read(section);
            if (BosXboxMesh.TryParse(bytes, section.Relative, out var mesh, out _))
            {
                census.Add(mesh, bytes, ps2.GetValueOrDefault(BosMeshRetailCorpus.TwinKey(section)));
            }
        }

        Assert.Equal((2358, 599, 599, 244, 599), (census.XboxMeshes, census.XboxTables, census.XboxFit32,
            census.XboxFit33, census.XboxBlocksNonZero));
        Assert.Equal((2356, 2356, 598, 598, 598, 598), (census.Twins, census.NoTableAgrees, census.TwinTables,
            census.TablesEqual, census.Ps2Fit32, census.BlocksEqual));
        Assert.Equal((4762L, 4762L, 4748L), (census.Entries, census.Verbatim, census.Orthonormal));
        Assert.Equal(0L, census.PlausibleAtOrPast32);
        Assert.Equal((598, 43, 0, 0), (census.Located[0xA5], census.Located[0x1D], census.Located[0xA4],
            census.Located[0xA6]));
    }

    /// <summary>
    ///     ⚑ Every drawn Xbox first weapon against its PS2 twin, at the format level (the scene's gates: the first weapon
    ///     naming a record, its mesh resident in the level clump or global.clp, <c>+0x13</c> not 0xFF, the wearer's entry
    ///     read and not empty, the bone inside the rest animation's palette): 1,021 drawn on the Xbox, every one with a
    ///     drawn PS2 twin at the same placement index with the same weapon mesh, entry and bone, and M_bone x H equal
    ///     within 0.001 on the axes and 0.05 units on the translation (measured 3.07e-4 and 0.0278 at VTWR_1 placement 25:
    ///     the PS2 palette's quantization; the double frames are identical).
    /// </summary>
    [Fact]
    public void EveryDrawnXboxWeaponMatchesItsPs2Twin()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var ps2Root = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(ps2Root is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        var xboxRoot = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(xboxRoot is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));

        var ps2Locator = new BosLevelLocator(ps2Root);
        var ps2Levels = new Dictionary<string, BosLevelDirectory>(StringComparer.Ordinal);
        foreach (var level in ps2Locator.Levels)
        {
            ps2Levels.TryAdd(level.Code.ToUpperInvariant(), level);
        }

        var xboxLocator = new BosLevelLocator(xboxRoot);
        var (drawn, twins, same, within) = (0, 0, 0, 0);
        foreach (var level in xboxLocator.Levels)
        {
            if (!ps2Levels.TryGetValue(level.Code.ToUpperInvariant(), out var ps2Level))
            {
                continue;
            }

            using var xbox = LevelFiles.Open(xboxRoot, xboxLocator, level, BosPlatform.Xbox);
            using var ps2 = LevelFiles.Open(ps2Root, ps2Locator, ps2Level, BosPlatform.Ps2);
            if (xbox is null || ps2 is null)
            {
                continue;
            }

            foreach (var placement in xbox.Placements.Entries)
            {
                if (xbox.Weapon(placement) is not { } weapon)
                {
                    continue;
                }

                drawn++;
                var twinPlacement = ps2.Placements.Entries.FirstOrDefault(entry => entry.Index == placement.Index);
                if (twinPlacement is null || ps2.Weapon(twinPlacement) is not { } twin)
                {
                    continue;
                }

                twins++;
                same += (weapon.Mesh, weapon.Index, weapon.Bone) == (twin.Mesh, twin.Index, twin.Bone) ? 1 : 0;
                within += Near(weapon.Frame, twin.Frame) ? 1 : 0;
            }
        }

        Assert.Equal((1021, 1021, 1021, 1021), (drawn, twins, same, within));
    }

    /// <summary>Each PS2 mesh section's bytes up to its first submesh, by twin key.</summary>
    private static Dictionary<(string, uint), byte[]> Ps2Heads(string ps2Data)
    {
        var heads = new Dictionary<(string, uint), byte[]>();
        foreach (var section in BosMeshRetailCorpus.Sections(ps2Data, out _, out _))
        {
            var head = BosMeshRetailCorpus.Read(section, BosMeshRetailCorpus.HeadLength);
            if (BosPs2Mesh.TryReadLayout(head, section.Section.Size, out var offsets, out _))
            {
                heads[BosMeshRetailCorpus.TwinKey(section)] = BosMeshRetailCorpus.Read(section, offsets[0]);
            }
        }

        return heads;
    }

    private static bool Near(BosBoneMatrix a, BosBoneMatrix b)
    {
        double[] axes =
        [
            a.R00 - b.R00, a.R01 - b.R01, a.R02 - b.R02, a.R10 - b.R10, a.R11 - b.R11, a.R12 - b.R12, a.R20 - b.R20,
            a.R21 - b.R21, a.R22 - b.R22
        ];
        double[] translation = [a.T0 - b.T0, a.T1 - b.T1, a.T2 - b.T2];
        return axes.All(static d => Math.Abs(d) <= AxisTolerance) &&
               translation.All(static d => Math.Abs(d) <= TranslationTolerance);
    }

    /// <summary>The census of the first fact (see its summary).</summary>
    private sealed class TableCensus
    {
        public int XboxMeshes { get; private set; }

        public int XboxTables { get; private set; }

        public int XboxFit32 { get; private set; }

        public int XboxFit33 { get; private set; }

        public int XboxBlocksNonZero { get; private set; }

        public int Twins { get; private set; }

        public int NoTableAgrees { get; private set; }

        public int TwinTables { get; private set; }

        public int TablesEqual { get; private set; }

        public int Ps2Fit32 { get; private set; }

        public int BlocksEqual { get; private set; }

        public long Entries { get; private set; }

        public long Verbatim { get; private set; }

        public long Orthonormal { get; private set; }

        public long PlausibleAtOrPast32 { get; private set; }

        public Dictionary<int, int> Located { get; } = new() { [0xA5] = 0, [0x1D] = 0, [0xA4] = 0, [0xA6] = 0 };

        public void Add(BosXboxMesh mesh, byte[] xbox, byte[]? ps2Head)
        {
            XboxMeshes++;
            var table = BosMeshHardpoint.QwordLength * mesh.HardpointTableQword;
            var next = mesh.ShadowSlot != 0
                ? BosMeshHardpoint.QwordLength * mesh.ShadowSlot
                : BinaryPrimitives.ReadInt32LittleEndian(xbox.AsSpan(BosXboxMesh.IndexBufferPointerOffset));
            var hasTable = mesh.HardpointTableQword != 0;
            if (hasTable)
            {
                XboxTables++;
                XboxFit32 += table + TableLength <= next ? 1 : 0;
                XboxFit33 += table + TableLength + BosMeshHardpoint.EntryLength <= next ? 1 : 0;
                var blockEnd = Math.Clamp(next, 0, xbox.Length);
                var blockStart = Math.Min(table + TableLength, blockEnd);
                XboxBlocksNonZero += xbox.AsSpan(blockStart, blockEnd - blockStart).ContainsAnyExcept((byte)0) ? 1 : 0;
                CountPastTable(xbox, table, next);
            }

            if (ps2Head is null)
            {
                return;
            }

            Twins++;
            var ps2Table = BosMeshHardpoint.QwordLength * ps2Head[BosMeshHardpoint.TableQwordOffset];
            var ps2HasTable = ps2Table >= BosPs2Mesh.SubmeshTableOffset + 4 * (ps2Head[BosPs2Mesh.SubmeshCountOffset] + 1);
            NoTableAgrees += ps2HasTable == hasTable ? 1 : 0;
            if (!ps2HasTable)
            {
                return;
            }

            TwinTables++;
            var ps2Fits = ps2Table + TableLength <= ps2Head.Length;
            Ps2Fit32 += ps2Fits ? 1 : 0;
            CountPastTable(ps2Head, ps2Table, ps2Head.Length);
            TablesEqual += ps2Fits && hasTable && table + TableLength <= xbox.Length &&
                           xbox.AsSpan(table, TableLength).SequenceEqual(ps2Head.AsSpan(ps2Table, TableLength))
                ? 1
                : 0;
            if (hasTable)
            {
                // The verifier's measure: the two blocks agree over the SHORTER of the Xbox span (to the next structure)
                // and the PS2 span (to the first submesh, where the head ends); requiring the whole Xbox span inside the
                // PS2 head would drop the 22 twins whose PS2 block is the shorter one.
                var span = Math.Min(next - table - TableLength, ps2Head.Length - ps2Table - TableLength);
                BlocksEqual += span >= 0 && table + TableLength + span <= xbox.Length &&
                               xbox.AsSpan(table + TableLength, span)
                                   .SequenceEqual(ps2Head.AsSpan(ps2Table + TableLength, span))
                    ? 1
                    : 0;
            }

            for (var k = 0; k < BosMeshHardpoint.TableEntries; k++)
            {
                var at = ps2Table + BosMeshHardpoint.EntryLength * k;
                if (at + BosMeshHardpoint.EntryLength > ps2Head.Length)
                {
                    break;
                }

                var entry = ps2Head.AsSpan(at, BosMeshHardpoint.EntryLength);
                if (!entry.ContainsAnyExcept((byte)0))
                {
                    continue;
                }

                Entries++;
                Orthonormal += Plausible(entry).Strict ? 1 : 0;
                var there = table + BosMeshHardpoint.EntryLength * k;
                Verbatim += hasTable && there + BosMeshHardpoint.EntryLength <= xbox.Length &&
                            xbox.AsSpan(there, BosMeshHardpoint.EntryLength).SequenceEqual(entry)
                    ? 1
                    : 0;
            }

            foreach (var locator in Located.Keys.ToList())
            {
                Located[locator] += IsLocated(ps2Head, ps2Table, xbox, BosMeshHardpoint.QwordLength * xbox[locator]) ? 1 : 0;
            }
        }

        /// <summary>Counts plausible entries at index 32 and above, up to <paramref name="end" />.</summary>
        private void CountPastTable(byte[] bytes, int table, int end)
        {
            for (var at = table + TableLength; at + BosMeshHardpoint.EntryLength <= Math.Min(end, bytes.Length);
                 at += BosMeshHardpoint.EntryLength)
            {
                var (strict, loose) = Plausible(bytes.AsSpan(at, BosMeshHardpoint.EntryLength));
                PlausibleAtOrPast32 += strict || loose ? 1 : 0;
            }
        }

        /// <summary>True when every non-empty PS2 entry k lies verbatim at <paramref name="at" /> + 0x34 k.</summary>
        private static bool IsLocated(byte[] ps2Head, int ps2Table, byte[] xbox, int at)
        {
            var any = false;
            for (var k = 0; k < BosMeshHardpoint.TableEntries; k++)
            {
                var from = ps2Table + BosMeshHardpoint.EntryLength * k;
                if (from + BosMeshHardpoint.EntryLength > ps2Head.Length)
                {
                    break;
                }

                var entry = ps2Head.AsSpan(from, BosMeshHardpoint.EntryLength);
                if (!entry.ContainsAnyExcept((byte)0))
                {
                    continue;
                }

                any = true;
                var there = at + BosMeshHardpoint.EntryLength * k;
                if (there + BosMeshHardpoint.EntryLength > xbox.Length ||
                    !xbox.AsSpan(there, BosMeshHardpoint.EntryLength).SequenceEqual(entry))
                {
                    return false;
                }
            }

            return any;
        }

        /// <summary>A plausible entry (see the type remarks): strict (orthonormal) or loose (uniformly scaled).</summary>
        private static (bool Strict, bool Loose) Plausible(ReadOnlySpan<byte> entry)
        {
            var bone = BinaryPrimitives.ReadInt32LittleEndian(entry);
            if (bone is < 0 or >= BosMeshHardpoint.PaletteBones)
            {
                return (false, false);
            }

            var axes = new double[3, 3];
            for (var i = 0; i < 3; i++)
            {
                for (var c = 0; c < 3; c++)
                {
                    axes[i, c] = BinaryPrimitives.ReadSingleLittleEndian(entry[(4 + 12 * i + 4 * c)..]);
                }
            }

            double Dot(int i, int j) => axes[i, 0] * axes[j, 0] + axes[i, 1] * axes[j, 1] + axes[i, 2] * axes[j, 2];
            var worst = 0.0;
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    worst = Math.Max(worst, Math.Abs(Dot(i, j) - (i == j ? 1.0 : 0.0)));
                }
            }

            var strict = worst <= 0.01;
            var norm = Math.Sqrt(Dot(0, 0));
            var loose = norm > 0.01 &&
                        Math.Abs(Math.Sqrt(Dot(1, 1)) - norm) <= 0.01 * norm &&
                        Math.Abs(Math.Sqrt(Dot(2, 2)) - norm) <= 0.01 * norm &&
                        Math.Abs(Dot(0, 1)) <= 0.01 * norm * norm &&
                        Math.Abs(Dot(0, 2)) <= 0.01 * norm * norm &&
                        Math.Abs(Dot(1, 2)) <= 0.01 * norm * norm;
            return (strict, loose);
        }
    }

    /// <summary>One drawn first weapon's identity and its M_bone x H.</summary>
    private sealed record DrawnWeapon(uint Mesh, int Index, int Bone, BosBoneMatrix Frame);

    /// <summary>One level's files on one console, and the scene's weapon gates at the format level.</summary>
    private sealed class LevelFiles : IDisposable
    {
        private readonly Dictionary<uint, IReadOnlyList<BosBoneMatrix>?> _palettes = new();
        private readonly Dictionary<uint, BosDataRecord> _records = new();
        private readonly Stream _clumpStream;
        private readonly Stream? _globalStream;
        private readonly BosClumpFile _clump;
        private readonly BosClumpFile? _global;
        private readonly byte[] _dataBytes;
        private readonly BosPlatform _platform;

        private LevelFiles(BosPlatform platform, byte[] dataBytes, BosDataFile dataFile, Stream clumpStream,
            BosClumpFile clump, Stream? globalStream, BosClumpFile? global, BosPlacementList placements)
        {
            _platform = platform;
            _dataBytes = dataBytes;
            _clumpStream = clumpStream;
            _clump = clump;
            _globalStream = globalStream;
            _global = global;
            Placements = placements;
            foreach (var record in dataFile.Records)
            {
                _records.TryAdd(record.Hash, record);
            }
        }

        public BosPlacementList Placements { get; }

        public static LevelFiles? Open(string root, BosLevelLocator locator, BosLevelDirectory level, BosPlatform platform)
        {
            var dataBytes = File.ReadAllBytes(Full(root, level.DataFilePath));
            if (!BosLevelLocator.TryReadLevelRecord(dataBytes, level.Code, out var levelRecord, out _) ||
                locator.Resolve(level.DirectoryPath + "/" + level.Code + ".clp") is not { } clumpPath)
            {
                return null;
            }

            var dataFile = BosDataFile.Parse(dataBytes, level.Code);
            var clumpStream = File.OpenRead(Full(root, clumpPath));
            if (!BosClumpFile.TryOpen(clumpStream, clumpPath, out var clump, out _) ||
                !clump.TryFind(levelRecord.Slots[BosLevelRecord.PlacementSlot].Tag, out var placementSection))
            {
                clumpStream.Dispose();
                return null;
            }

            var placements = BosPlacementList.Parse(BosClumpFile.ReadSection(clumpStream, placementSection), dataFile,
                level.Code);
            Stream? globalStream = null;
            BosClumpFile? global = null;
            if (locator.Resolve(level.DataRoot + "/global.clp") is { } globalPath)
            {
                globalStream = File.OpenRead(Full(root, globalPath));
                if (BosClumpFile.TryOpen(globalStream, "global.clp", out var opened, out _))
                {
                    global = opened;
                }
            }

            return new LevelFiles(platform, dataBytes, dataFile, clumpStream, clump, globalStream, global, placements);
        }

        /// <summary>The placement's drawn first weapon, or null when a gate stops it (see the fact's summary).</summary>
        public DrawnWeapon? Weapon(BosPlacement placement)
        {
            if (placement.Kind != BosPlacementKind.Record || placement.Record is not { Type: 0 } actor)
            {
                return null;
            }

            var payload = BosDataFile.Read(_dataBytes, actor).ToArray();
            if (BosActorRestAnimation.FirstWeapon(placement.Properties, payload, Lookup) is not { } choice)
            {
                return null;
            }

            var weaponRecord = BosDataFile.Read(_dataBytes, choice.Record);
            var weaponMesh = BinaryPrimitives.ReadUInt32LittleEndian(weaponRecord[0x30..]);
            var wearerTag = BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(0x30));
            if (weaponMesh == 0 || Section(weaponMesh) is not { } weaponBytes || Section(wearerTag) is not { } wearer)
            {
                return null;
            }

            var index = weaponBytes[BosMeshHardpoint.IndexOffset];
            if (index == BosMeshHardpoint.NoIndex ||
                !BosMeshHardpoint.TryRead(_platform, wearer, index, out var hardpoint, out _) || hardpoint.IsEmpty)
            {
                return null;
            }

            var bone = BosBoneMatrix.Identity;
            if (!hardpoint.UsesIdentity)
            {
                if (Palette(placement, payload, choice) is not { } palette || hardpoint.Bone >= palette.Count)
                {
                    return null;
                }

                bone = palette[hardpoint.Bone];
            }

            return new DrawnWeapon(weaponMesh, index, hardpoint.Bone, bone.Compose(hardpoint.Frame));
        }

        public void Dispose()
        {
            _clumpStream.Dispose();
            _globalStream?.Dispose();
        }

        private BosDataRecord? Lookup(uint hash)
        {
            return _records.TryGetValue(hash, out var record) ? record : null;
        }

        /// <summary>A section from the level clump, else global.clp, or null.</summary>
        private byte[]? Section(uint tag)
        {
            if (_clump.TryFind(tag, out var section))
            {
                return BosClumpFile.ReadSection(_clumpStream, section);
            }

            return _global is not null && _global.TryFind(tag, out section)
                ? BosClumpFile.ReadSection(_globalStream!, section)
                : null;
        }

        /// <summary>The rest animation's palette as the scene draws it (PS2 quantized, Xbox double), or null.</summary>
        private IReadOnlyList<BosBoneMatrix>? Palette(BosPlacement placement, byte[] payload, BosActorWeaponChoice choice)
        {
            if (!BosActorAnimationSets.TryRead(payload, out var sets, out _))
            {
                return null;
            }

            var stance = BosActorRestAnimation.Stance(BosDataFile.Read(_dataBytes, choice.Record)) ?? 0;
            var set = sets.SetFor(stance);
            if (set < 0 || BosActorRestAnimation.StartSlot(BosActorRestAnimation.IdleState(placement.Properties)) is not
                    { } slot)
            {
                return null;
            }

            var tag = sets.Sets[set].Slots[slot];
            if (!_palettes.TryGetValue(tag, out var palette))
            {
                palette = null;
                if (tag != 0 && Section(tag) is { } bytes &&
                    BosAnimation.TryParse(bytes, "anm", BosAnimationTail.None, out var animation, out _) &&
                    BosSkeletonPose.TryBuild(animation, BosAnimationSampler.Sample(animation, 0), out var pose, out _))
                {
                    palette = _platform == BosPlatform.Ps2 ? pose.Quantized() : pose.Bones;
                }

                _palettes.Add(tag, palette);
            }

            return palette;
        }

        private static string Full(string root, string path)
        {
            return Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
