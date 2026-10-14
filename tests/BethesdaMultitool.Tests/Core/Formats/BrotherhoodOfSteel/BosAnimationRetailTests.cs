using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the .anm reader on both discs (BoS level plan, slice S9c). The census
///     figures were measured by the verifier (TestOutput/bos-anm-re-verify-20261013 census_v.py and census_v2.py) and
///     re-measured with this test's own definitions by S9c scratch/scripts/census_anm_s9c.py (the verifier's parser); the
///     palette words are the investigator's emulation of the shipped code (TestOutput/bos-anm-re-20261013
///     out/emulate_*.txt), model vectors under its toward-zero rounding model, Assumed: no data settles the hardware's.
/// </summary>
/// <remarks>
///     The census: every section of every <c>.clp</c> (<see cref="BosMeshRetailCorpus" />) that the net takes
///     (<see cref="BosAnimation.IsCandidate" />) parses strictly or, failing that, as a streaming section; a content is the
///     section (strict) or its animation's own bytes (streaming), compared by SHA-256.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosAnimationRetailTests
{
    /// <summary>The printed emulator words (TestOutput/bos-anm-re-20261013/out/emulate_*.txt).</summary>
    private static readonly (string Clump, uint Tag, double Frame, int Bone, int[] Words)[] Vectors =
    [
        ("C1/BAR/BAR.CLP", 0x4CEAFE70, 0, 0, [4033, 711, 0, 25, -711, 4033, 0, 59, 0, 0, 4096, -43]),
        ("C1/BAR/BAR.CLP", 0x4CEAFE70, 0, 1, [3887, 1289, 0, 25, -1289, 3887, 0, 59, 0, 0, 4096, -44]),
        ("C1/BAR/BAR.CLP", 0x4CEAFE70, 0, 39, [2325, -779, 3280, -2589, 597, 4017, 531, 58, -3318, 176, 2393, -1789]),
        ("C1/BAR/BAR.CLP", 0x4CEAFE70, 13, 0, [4033, 711, 0, -18, -711, 4033, 0, 55, 0, 0, 4096, -46]),
        ("C1/BAR/BAR.CLP", 0x4CEAFE70, 13, 1, [3893, 1273, 0, -18, -1273, 3893, 0, 56, 0, 0, 4096, -47]),
        ("C1/BAR/BAR.CLP", 0x4CEAFE70, 13, 39, [2331, -735, 3286, -2635, 576, 4025, 491, 99, -3317, 182, 2395, -1800]),
        ("C1/BAR/BAR.CLP", 0x4CEAFE70, 27.5, 0, [4033, 711, 0, -55, -711, 4033, 0, 77, 0, 0, 4096, -51]),
        ("C1/BAR/BAR.CLP", 0x4CEAFE70, 27.5, 1, [3896, 1261, 0, -55, -1261, 3896, 0, 77, 0, 0, 4096, -52]),
        ("C1/BAR/BAR.CLP", 0x4CEAFE70, 27.5, 39, [2323, -787, 3280, -2673, 594, 4016, 543, 73, -3320, 167, 2391, -1805]),
        ("C1/BAR/BAR.CLP", 0x48B936D8, 0, 0, [3974, -422, -894, 683, 559, 4014, 592, -539, 815, -697, 3952, 94]),
        ("C1/BAR/BAR.CLP", 0x48B936D8, 0, 1, [4093, 129, -51, 10, -125, 4086, 250, -265, 59, -248, 4088, -11]),
        ("C1/BAR/BAR.CLP", 0x48B936D8, 0, 56, [-3013, 2488, -1227, -1011, 1840, 3148, 1864, -799, 2076, 819, -3434, 6997]),
        ("C1/BAR/BAR.CLP", 0x48B936D8, 59.5, 0, [3974, -422, -894, 683, 559, 4014, 592, -539, 815, -697, 3952, 94]),
        ("C1/BAR/BAR.CLP", 0x48B936D8, 59.5, 1, [4093, 129, -51, 10, -125, 4086, 250, -265, 59, -248, 4088, -11]),
        ("C1/BAR/BAR.CLP", 0x48B936D8, 59.5, 56, [-3013, 2488, -1227, -1011, 1840, 3148, 1864, -796, 2076, 819, -3434, 6995]),
        ("C1/CRB_5/CRB_5.CLP", 0xD30A340C, 0, 0, [4096, 0, 0, 0, 0, 4096, 0, 0, 0, 0, 4096, 0]),
        ("C1/CRB_5/CRB_5.CLP", 0xD30A340C, 30, 0, [4096, 0, 0, 0, 0, 4096, 0, 3150, 0, 0, 4096, 0])
    ];

    /// <summary>
    ///     ⚑ PS2: 227 clumps, 21,092 sections, 8,331 candidates: 8,310 strict, 21 streaming (the <c>_T</c> cutscenes), 0
    ///     refused; 1,884 distinct strict contents over 2,044 tags, no tag with two contents; 100 distinct contents and 116
    ///     of the 2,023 strict tags hold no key; the distinct contents carry 858,651 keys (rotation s16 721,077, rotation s8
    ///     69,420, position s8 40,908, position s16 27,246) over 80,456 bones, n 1..64, duration 1..1,059, deepest bone 0..16,
    ///     981 with sound tables.
    /// </summary>
    [Fact]
    public void Ps2_EveryCandidateParses()
    {
        var census = Census.Of(BosMeshRetailCorpus.RequirePs2Data());

        Assert.Equal((227, 0, 21092), (census.Opened, census.RefusedClumps, census.Sections));
        Assert.Equal((8331, 8310, 21, 0), (census.Candidates, census.Strict, census.Streaming, census.Refused));
        Assert.Equal((1884, 2044, 0), (census.Contents.Count, census.Tags.Count, census.TagsWithTwoContents));
        Assert.Equal((100, 116, 2023), (census.StaticContents, census.StaticTags, census.StrictTags.Count));
        Assert.Equal((721077L, 69420L, 40908L, 27246L), census.KeyKinds());
        Assert.Equal(80456L, census.Bones);
        Assert.Equal((1, 64, 1, 1059, 0, 16), census.Ranges());
        Assert.Equal(981, census.WithSoundTables);
    }

    /// <summary>
    ///     ⚑ Xbox: 230 clumps open and 1 is refused (<c>resx/movies.clp</c>, 0 bytes), 21,905 sections, 8,553 candidates:
    ///     8,532 strict, 21 streaming, 0 refused; 1,893 distinct strict contents over 2,043 tags; 9 tags carry two contents,
    ///     all through the Xbox-only <c>resx/c1/CRB_1a/CRB_1a_a.clp</c>; 100 distinct contents and 116 of the 2,022 strict
    ///     tags hold no key. ⚠ The streaming tails do not end on 2,048 boundaries here (BRDG_1's zero run lands at 1,098
    ///     mod 2,048), and the streaming mode expects nothing of them.
    /// </summary>
    [Fact]
    public void Xbox_EveryCandidateParses()
    {
        var census = Census.Of(BosMeshRetailCorpus.RequireXboxResx());

        Assert.Equal((230, 1, 21905), (census.Opened, census.RefusedClumps, census.Sections));
        Assert.Equal((8553, 8532, 21, 0), (census.Candidates, census.Strict, census.Streaming, census.Refused));
        Assert.Equal((1893, 2043, 9), (census.Contents.Count, census.Tags.Count, census.TagsWithTwoContents));
        Assert.Equal((100, 116, 2022), (census.StaticContents, census.StaticTags, census.StrictTags.Count));
        Assert.All(census.TwoContentClumps, static clumps => Assert.Contains(clumps, static clump =>
            clump.EndsWith("CRB_1a_a.clp", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    ///     ⚑ Model vectors: the investigator's emulation of 0x0012A7E8, 0x00127ED8 and 0x00129BE8 (with both VU0 programs),
    ///     printed for BAR's 4CEAFE70 (frames 0, 13, 27.5; bones 0, 1, 39) and 48B936D8 (frames 0, 59.5; bones 0, 1, 56) and
    ///     CRB_5's D30A340C (frames 0 and 30, bone 0): the double path quantized as the EE stores it lies within 1 LSB of every
    ///     printed word (the verifier: 99.81% of 2,896,416 words equal, none further; S9c's Python mirror of this path equals
    ///     all 204 printed words of these 17 vectors; S9c scratch/out/vectors_s9c.txt).
    /// </summary>
    [Fact]
    public void Ps2_ThePaletteMatchesTheEmulatedWordsWithinOneLsb()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        foreach (var (clump, tag, frame, bone, words) in Vectors)
        {
            var animation = BosAnimation.Parse(Section(data, clump, tag), clump);
            Assert.True(BosSkeletonPose.TryBuild(animation, BosAnimationSampler.Sample(animation, frame), out var pose,
                out var error), error);
            var actual = BosSkeletonPose.Quantize(pose.Bones[bone]);
            for (var i = 0; i < words.Length; i++)
            {
                Assert.True(Math.Abs(actual[i] - words[i]) <= 1,
                    $"{clump} 0x{tag:X8} frame {frame} bone {bone} word {i}: {actual[i]} against {words[i]}");
            }
        }
    }

    private static byte[] Section(string data, string clump, uint tag)
    {
        var path = Path.Combine(data, clump.Replace('/', Path.DirectorySeparatorChar));
        using var stream = File.OpenRead(path);
        Assert.True(BosClumpFile.TryOpen(stream, clump, out var file, out var error), error);
        Assert.True(file.TryFind(tag, out var section), clump);
        return BosClumpFile.ReadSection(stream, section);
    }

    /// <summary>The section census of one tree (see the class remarks).</summary>
    private sealed class Census
    {
        private readonly long[] _keyKinds = new long[4];
        private readonly Dictionary<uint, HashSet<string>> _tagContents = [];
        private readonly Dictionary<uint, HashSet<string>> _tagClumps = [];
        private int _minBones = int.MaxValue;
        private int _maxBones;
        private int _minDuration = int.MaxValue;
        private int _maxDuration;
        private int _minDepth = int.MaxValue;
        private int _maxDepth;

        public int Opened { get; private set; }

        public int RefusedClumps { get; private set; }

        public int Sections { get; private set; }

        public int Candidates { get; private set; }

        public int Strict { get; private set; }

        public int Streaming { get; private set; }

        public int Refused { get; private set; }

        public HashSet<string> Contents { get; } = [];

        public HashSet<uint> StrictTags { get; } = [];

        public HashSet<uint> Tags => _tagContents.Keys.ToHashSet();

        public int TagsWithTwoContents => _tagContents.Values.Count(static contents => contents.Count > 1);

        /// <summary>For each tag with two contents, the clumps that hold it.</summary>
        public IEnumerable<HashSet<string>> TwoContentClumps =>
            _tagContents.Where(static pair => pair.Value.Count > 1).Select(pair => _tagClumps[pair.Key]);

        public int StaticContents { get; private set; }

        public int StaticTags { get; private set; }

        public long Bones { get; private set; }

        public int WithSoundTables { get; private set; }

        public static Census Of(string root)
        {
            var census = new Census();
            var staticTags = new HashSet<uint>();
            var sections = BosMeshRetailCorpus.Sections(root, out var opened, out var refused);
            census.Opened = opened;
            census.RefusedClumps = refused;
            foreach (var section in sections)
            {
                census.Sections++;
                var size = section.Section.Size;
                if (!BosAnimation.IsCandidate(BosMeshRetailCorpus.Read(section, 0x14), size))
                {
                    continue;
                }

                census.Candidates++;
                var bytes = BosMeshRetailCorpus.Read(section);
                var tag = section.Section.Tag;
                string content;
                if (BosAnimation.TryParse(bytes, "anm", BosAnimationTail.None, out var animation, out _))
                {
                    census.Strict++;
                    content = Convert.ToHexString(SHA256.HashData(bytes));
                    census.StrictTags.Add(tag);
                    if (animation.IsStatic)
                    {
                        staticTags.Add(tag);
                    }

                    if (census.Contents.Add(content))
                    {
                        census.Count(animation);
                    }
                }
                else if (BosAnimation.TryParse(bytes, "anm", BosAnimationTail.Streaming, out animation, out _))
                {
                    census.Streaming++;
                    content = Convert.ToHexString(SHA256.HashData(bytes.AsSpan(0, animation.End)));
                }
                else
                {
                    census.Refused++;
                    continue;
                }

                if (!census._tagContents.TryGetValue(tag, out var contents))
                {
                    contents = [];
                    census._tagContents.Add(tag, contents);
                    census._tagClumps.Add(tag, []);
                }

                contents.Add(content);
                census._tagClumps[tag].Add(section.Relative);
            }

            census.StaticTags = staticTags.Count;
            return census;
        }

        /// <summary>Keys over the distinct strict contents: (rotation s16, rotation s8, position s8, position s16).</summary>
        public (long, long, long, long) KeyKinds()
        {
            return (_keyKinds[0], _keyKinds[1], _keyKinds[2], _keyKinds[3]);
        }

        /// <summary>(n min, n max, duration min, duration max, deepest min, deepest max) over the distinct strict contents.</summary>
        public (int, int, int, int, int, int) Ranges()
        {
            return (_minBones, _maxBones, _minDuration, _maxDuration, _minDepth, _maxDepth);
        }

        private void Count(BosAnimation animation)
        {
            Bones += animation.BoneCount;
            StaticContents += animation.IsStatic ? 1 : 0;
            WithSoundTables += animation.HasSoundTables ? 1 : 0;
            foreach (var key in animation.Keys)
            {
                var kind = (key.Rotation, key.Compact) switch
                {
                    (true, false) => 0,
                    (true, true) => 1,
                    (false, true) => 2,
                    _ => 3
                };
                _keyKinds[kind]++;
            }

            _minBones = Math.Min(_minBones, animation.BoneCount);
            _maxBones = Math.Max(_maxBones, animation.BoneCount);
            _minDuration = Math.Min(_minDuration, animation.Duration);
            _maxDuration = Math.Max(_maxDuration, animation.Duration);
            _minDepth = Math.Min(_minDepth, animation.MaximumDepth);
            _maxDepth = Math.Max(_maxDepth, animation.MaximumDepth);
        }
    }
}
