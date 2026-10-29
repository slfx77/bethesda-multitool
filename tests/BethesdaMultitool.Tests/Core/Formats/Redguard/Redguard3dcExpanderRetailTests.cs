using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     RG-3DC on the 147 retail <c>.3DC</c> files (design 4.2 items 1 to 6, with the design review's corrections D2, D9 and
///     D16). Every pinned value comes from outside the reader: the 27 frames the investigator emulated through RG.EXE's
///     expander 0x365D35 and the verifier reproduced bit for bit (<c>re/out/emulated_frames.json</c>, restated by
///     <c>design/out/five_frame_pins.json</c>), and the staged UV words the design's Python reference computed over the
///     verifier's replica of the builder 0x348363 with Python's <c>round(n / d)</c> (<c>design/out/staged_words.json</c>,
///     totals in <c>design/out/staged_solver.txt</c>). A total that differs is reported with the files, never tuned.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Redguard3dcExpanderRetailTests
{
    /// <summary>
    ///     The 27 emulated frames: file, frame, and the SHA-256 of the frame's points (int32 x, y, z a point, little
    ///     endian), decoded normals (int32 x, y, z a plane) and decoded plane data (six int32 a plane, a narrow value
    ///     shifted left 16).
    /// </summary>
    public static TheoryData<string, int, string, string, string> EmulatedFrames => new()
    {
        { "BAT.3DC", 0,
            "7fe72746c8a6959e1744a407a067ef4789ed43c6aa0d9ca50da1531ae35fbfe4",
            "8193678e65944c7da865d4439858781d526250e05dcdd28980dcd09347db48f5",
            "23c16fd7d1d08c06babf63df90848e7ea496bbd867036c4faed874277a3ede9e" },
        { "BAT.3DC", 1,
            "6f2c4658aaafd861f5a14ecef378dd8c3d36a20e42f5f44afb3833b958513fc4",
            "59c176aeefe8700fb168ee926ea3f4dedfd41345049256ea563d97e87eb0c933",
            "13f1b5caa1ad5f2358ed1d5b56f129f5ba0920ad14c64d74df03f8db2caa38ed" },
        { "BAT.3DC", 2,
            "d7b387c68708273080747f6739d80138c379287f3856dd11dfe73866a8fffd2a",
            "f1a5e0c9de4f376967066d31e1d23587202685443c116fe516067ee1e5f608f0",
            "b0ca08c6a26cb43bce8c177492ad3028d903a1855ffc86ab61de8472ab115fde" },
        { "BAT.3DC", 3,
            "ac41d1e56656ce2e08590b22386fb037a4ee99076d9e7964e95c279d8e53f098",
            "7a7f04cc72e81f2d3127acf2987a3debde27854ba68740f4bddfc1a8f255fd50",
            "778a8e2de4b62ebcf250149adfa57ec567145077b1921a3ebc46d3f4f9a03dca" },
        { "AVIKA001.3DC", 0,
            "022f454dd7f0a7b9d145a8c4f637e32f21b83e1f1e0f573e5454efce9c9a3708",
            "491d379a37a6b86e1abe1976527861a3f1bc1125daadf356bb5dedcfdfc0bd72",
            "c73da9e52d3c86dca639616b390f13faede5371768a83a1d7d64a37c24f49747" },
        { "AVIKA001.3DC", 1,
            "3d96878e7fb0ed010a4d5a87b7f865628bf879bb779cadcb7b9e5e5df3acff69",
            "4a939539eed1fc24aa6a1fb5ae1b1689d4deeab10e4ceea4b5d346880ebb49c2",
            "ada7f53963a29e36203549123132e14f7ead4a40ca1525c446e81b64c8ad99ca" },
        { "AVIKA001.3DC", 2,
            "836079e33bb71819a395707712c515c9feb622ed5f72d606b82d786fba49c008",
            "6550f379f8088eaeb58c2be78b26c64b69a6271fcbcda4c36fa1d4066905faf9",
            "ab0126f7633d5eb4e486b5e80af2edf844fb5e34968a04c6ee50db7d1d7a7ddb" },
        { "AVIKA001.3DC", 3,
            "99874fa48452b1bf83dcc11e173eed8f5da2b4537d39340c82fcdc68ffc06053",
            "c804fc2c538eba65b6be0f28a4fb156c7e656cf59a1eb8613304d96fd8037470",
            "3e5840f24e1f64fb313901fb6cdd9aaba3958acd8edcc1cbb04e18e84795a87b" },
        { "AVIKA001.3DC", 62,
            "7b88a77a577917b89ef5263f2fc616088e45983f0eb3a4e13dce5882355cb6a8",
            "fd604d4f1e989f3bace0df30ff3203069f46dbcee9ee38177be3d9835679d897",
            "36885a9666d50eb363f052f741d5676b34801a8728b5d8e849d70e7005efd62d" },
        { "AVIKA001.3DC", 123,
            "f5c93df11169d8b53a2f8ef0a07f32825f34d7f0ff4303c0d16391677765259a",
            "ef7dd92f2f642dce376046e82c60bdac81294c515cd5fc2118288da90e942043",
            "2039160397dac71d0257436cc331165d616290fb5438430900b789cbd4e09427" },
        { "BWAGA001.3DC", 0,
            "8e5b13fd9563e85e8e987773ceccfa86b6085fe1b3d01390916cc9b4307a41ef",
            "8cf17bb06f6ed0ecd6824a455939033ce4d18d004b9c392fdc6380a582d98f00",
            "edaffa920dd0b77612d8be9b4186857ce058ec14d6e7ed5cfda3fca14d8933d8" },
        { "BWAGA001.3DC", 1,
            "8c34bb1570e3090f8813915d3a92ec3a0e63131b8b11c98d7cc11daaa79d79f6",
            "9e284bf7279880ab7f8ac692090e44928e196f507c5f88be876f74a141bb9342",
            "149ede8303a4018e6828dfd7e7101ed49d257f06e35fe1d481387e4353055491" },
        { "BWAGA001.3DC", 2,
            "90cbe089fb9ba7cb6fb002e5af82657b8882e8cc2d9b2e6e16308c5b9bb9ec61",
            "3370912595217dac0f63a6ebd4d151dd25fd37606f1acc953c12d0972eae6766",
            "4539eceee06fb3c231a281890fef8a65ea52e0bd5a8b64966115055831d94ac3" },
        { "BWAGA001.3DC", 3,
            "fc1a5ccd465cc4313424b66ddb52c6f5cba710dcd944a3f16ea37ccc15fff563",
            "498e53e9977a5470435390e210f101a803a9a582ff484ecdfad7ebdc5193adac",
            "2d528b9caf0c781d48bf950c7aedc7984c6c149e15c11c5653dabf795004c96f" },
        { "BWAGA001.3DC", 6,
            "8e5b13fd9563e85e8e987773ceccfa86b6085fe1b3d01390916cc9b4307a41ef",
            "2386d86cb7a44bf5f276fe42b528e40f8b1afe69fa0c3e5d8b5387837342fe55",
            "edaffa920dd0b77612d8be9b4186857ce058ec14d6e7ed5cfda3fca14d8933d8" },
        { "GOLMA001.3DC", 0,
            "39d79db218104e24c5f08b97c2c2b123f1b9d4a7041baae8f5376628bcc6d338",
            "90f36e6c34ff719ab640c8606d37022ab77d52823fdc143ba06471c1d7b0f19e",
            "371dcba0112d318d09eebb5e4ce69e3d39eaae7f52ba0f6fda193aac4b5bb2cb" },
        { "GOLMA001.3DC", 1,
            "39d79db218104e24c5f08b97c2c2b123f1b9d4a7041baae8f5376628bcc6d338",
            "312efbdfb6146fe72106f93a91268f3fa4e91ac6c52d66b1b38ee2f2fd5ed92d",
            "371dcba0112d318d09eebb5e4ce69e3d39eaae7f52ba0f6fda193aac4b5bb2cb" },
        { "GOLMA001.3DC", 2,
            "08670d1d0bc1c0ff97a526a32d6f19f941e5311fefb70b4a7705c38d1c66d177",
            "611c3450ef5a9840938fe5f5c236c5fb999a211eb201da8f905b68221536c24e",
            "6f1a8d90e5ec7f962eb3706bd15d9902fc59366f9d093aa22f1831d7de81a507" },
        { "GOLMA001.3DC", 3,
            "60475956108cbb92b967903eeee65e7ff7940a2d1b9a544755bbc82289d8bce4",
            "468ee08a72a4704d1e3516692c6c16ee0a9a733895422a2d5e4444d99a3634fa",
            "3d1a90be821888c2fb021100d72de80a1ff7ac403cb017a7b416c25101cf2fd6" },
        { "GOLMA001.3DC", 91,
            "a4bdecf461c1b6ac38661f7788dca96db2c928f01a1e1345123ec1809748f63c",
            "fe8b17021f348d0946a1acc35a82974816d00b794c7d4ec34f6dce762be8ca01",
            "43745cb27d243ef9fb7c13a3f789108a8116eeb2fb7d643e69ad5e388b7d3638" },
        { "GOLMA001.3DC", 182,
            "e0dc56e8df5a03ba82be086a7ca80313880e330f73ae24f811b9172aa0fc68d7",
            "7083d9e56b549c486415cc9303024c288929e7e842f929a0963799791920c321",
            "679404c2a6547337fbc91dbc46ac17013bde7f9ba881f3d0045d7ec4b60de951" },
        { "BASIA001.3DC", 0,
            "9884b1fd13d67ef30e6b6264580d40c89ed8d9bd7850a92306fe4edba376a77d",
            "0ae609b95f8748cb0ce3effbdce882d1034127f890fb28c3df57e31a0c8afb58",
            "6b35677a5a1b44a5bd322750f8221c7023536fc476bceee654c0f00a38f4c3dd" },
        { "BASIA001.3DC", 1,
            "25ef5a13057808610a9098600f05b4313af603f060bff3d935387d46fc08e203",
            "f356a875acdaf5552eb8ee70f4c5d5bf1785ba724075dda5ea6bc949197bd104",
            "b8c76531534508f977574e2c84ce09a4782e9a6610ff5f501f434c5e25313819" },
        { "BASIA001.3DC", 2,
            "fcf0087ad3b6db5e994f33de320a2133c6e2360f5166270d355055d7901beca5",
            "c8da1105d9f748ef04a93e2a9724e2a15ee69c3e9401e3b22ca7c9cc6163f633",
            "22a1eccb49c83e2763cf2832d8b36beb9dd943956abcef8e4221ee8beb0956be" },
        { "BASIA001.3DC", 3,
            "c8ef6035ae889012c4f56a13522b8ed96f415002c8ecc6de99fbfa82fe622b40",
            "7f0979001f8209a47222c5e34dc4c2ea3a59dfba28c8f3ac62051348d170b44d",
            "27e9d46d37fe91b3a41e368f4ae3f3fcfe54249ab0575edb12e864e8b0604a0e" },
        { "BASIA001.3DC", 62,
            "8554a250208b216989d02a8e32aafae58042b7ddfc90e525d94c88569da71717",
            "2956e398af234a86cceac2657a9856fadafad7b557fe1cd727269a5be944f8e6",
            "d43ca6486e0faf03b60cb11815d5d531c60f7452a03e28dfa679301cb4c1a202" },
        { "BASIA001.3DC", 124,
            "c4cb6c99ae793086e0d2bc9803111e45ca249f35eb1a103ccf8a4f73ce1e42f5",
            "2bb3d2a15543ca51dce5e3618d7b5c134dfe0a0bd8a8865bf7407a67cb69ac93",
            "4e4761f205251284e3a23cff7a965d92abc925a7a6c3ce54640dc08435a1e75e" }
    };

    /// <summary>The staged words' SHA-256 for the five files the design names (design 4.2 item 3).</summary>
    private static readonly Dictionary<string, string> FiveWordDigests = new(StringComparer.Ordinal)
    {
        ["BAT.3DC"] = "d4723b03c82e87ed5357c808eba859f353012bde75bc6cc39d3e854617e03988",
        ["AVIKA001.3DC"] = "78e7b78d9920d325ca6e962b1a76b00978844064d8bee5a59439c871d1e5a2c9",
        ["BWAGA001.3DC"] = "1f2c85756e36c24dc3eae8bda6c5771e4fef9b59b46a8c3a39eb28c0414057ef",
        ["BASIA001.3DC"] = "0542794ee501fd9d2cfcc272f74f6a926558828f8bfa88b7fffc58d87b6d1986",
        ["GOLMA001.3DC"] = "cdb6283f6a589c1dfd0e72ffd14b6ac8db7a3020d3ff6883c213661e7fa6a351"
    };

    /// <summary>The SHA-256 of "NAME:digest\n" over all 147 files in ordinal name order.</summary>
    private const string CombinedWordDigest = "fb6edf1e86a82d42a00eaf7840241380ebabae4c8a9e8bc468af99204307331e";

    /// <summary>
    ///     Points, normals and plane data of 27 frames of five files (four narrow, GOLMA001 wide) equal RG.EXE's expander
    ///     bit for bit (C2, R2, R3). Near misses: the narrow plane data without the left shift and the narrow normals read
    ///     with x and z swapped hash differently on every narrow frame.
    /// </summary>
    [Theory]
    [MemberData(nameof(EmulatedFrames))]
    public void EmulatedFrames_ExpandBitForBit(string name, int frame, string points, string normals, string planeData)
    {
        var file = Redguard3DcFile.Parse(File.ReadAllBytes(Path.Combine(RequireArt(), name)), name);

        Assert.Equal(points, Digest(file.Pose(frame).SelectMany(static p => new[] { p.X, p.Y, p.Z })));
        Assert.Equal(normals, Digest(file.Normals(frame).SelectMany(static n => new[] { n.X, n.Y, n.Z })));
        var gradients = file.Gradients(frame);
        Assert.Equal(planeData, Digest(gradients.SelectMany(static g => new[] { g.Ux, g.Uy, g.Uz, g.Vx, g.Vy, g.Vz })));
        if (!file.WideFrames)
        {
            Assert.NotEqual(planeData, Digest(file.StoredPlaneDataValues(frame)));
            Assert.NotEqual(normals, Digest(file.Normals(frame).SelectMany(static n => new[] { n.Z, n.Y, n.X })));
        }
    }

    /// <summary>
    ///     The preamble and the layout over all 147 files (C1, C4, C5, R4): the flags agree with the record width (0x2011 on
    ///     110 narrow files, 0x4012 on 37 wide); K = 0 and S = 0 on every narrow file; the compiled flag 1; the stored
    ///     maximum is max |Pose(f) - Pose(0)| per component over the frames (L-infinity, D16) on 147; corner 0's stored u
    ///     has a zero low nibble on all 51,267 textured planes, and the arithmetic and logical shifts differ on 845 of them;
    ///     the cell index decodes on the 146 files with a region (BEAMA001 has none), its 114,016 entries all on plane
    ///     starts, its declared count the record count on 82 files and 0 on 64; the fourth dword is a 4-aligned in-file
    ///     offset for every record on 0 of the 37 wide files.
    /// </summary>
    [Fact]
    public void EveryFile_PreambleLayoutAndCellIndex()
    {
        var art = RequireArt();
        var paths = Directory.GetFiles(art, "*.3DC");
        Assert.Equal(147, paths.Length);

        int narrow2011 = 0, wide4012 = 0, keyShift = 0, compiled = 0, maximum = 0, textured = 0, zeroNibble = 0;
        int shiftsDiffer = 0, decoded = 0, noRegion = 0, entries = 0, counted = 0, uncounted = 0, offsetFiles = 0;
        foreach (var path in paths)
        {
            var file = Redguard3DcFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path));
            narrow2011 += !file.WideFrames && file.PreambleFlags == 0x2011 ? 1 : 0;
            wide4012 += file.WideFrames && file.PreambleFlags == 0x4012 ? 1 : 0;
            keyShift += !file.WideFrames && file.KeyFrame == 0 && file.DeltaShift == 0 ? 1 : 0;
            compiled += file.CompiledFlag == 1 ? 1 : 0;
            maximum += file.StoredMaximum == MaximumDisplacement(file) ? 1 : 0;

            foreach (var plane in file.StoredMesh.Planes.Where(static p => p.TextureBits >= Redguard3DcUvWords.TexturedWord && p.Points.Count >= 3))
            {
                textured++;
                var corner = plane.Points[0];
                zeroNibble += (corner.U & 0xF) == 0 ? 1 : 0;
                var dword = (uint)(ushort)corner.U | (uint)(ushort)corner.V << 16;
                shiftsDiffer += (int)dword >> 4 != (int)(dword >> 4) ? 1 : 0;
            }

            if (file.CellIndexLength == 0)
            {
                noRegion++;
                Assert.Equal("BEAMA001.3DC", file.Name, ignoreCase: true);
            }
            else if (file.CellIndex is { } index)
            {
                decoded++;
                entries += index.Cells.Sum(static cell => cell.Entries.Count);
                counted += index.DeclaredCount == index.Cells.Count ? 1 : 0;
                uncounted += index.DeclaredCount == 0 ? 1 : 0;
            }

            if (file.WideFrames && file.FrameTable.All(r => r.FourthDword is { } fourth && fourth % 4 == 0 && fourth >= 0 &&
                                                            fourth < file.Bytes.Length))
            {
                offsetFiles++;
            }
        }

        Assert.Equal((110, 37, 110, 147, 147), (narrow2011, wide4012, keyShift, compiled, maximum));
        Assert.Equal((51_267, 51_267, 845), (textured, zeroNibble, shiftsDiffer));
        Assert.Equal((146, 1, 114_016, 82, 64), (decoded, noRegion, entries, counted, uncounted));
        Assert.Equal(0, offsetFiles);
    }

    /// <summary>
    ///     The UV-word recovery over all 147 files (R5) reproduces the design's staged totals exactly: narrow 38,384
    ///     textured planes, components stage 1 76,301, stage 2 466, stage 3 1, stage 4 0, valid plane-frames 2,750,945 of
    ///     which 2,750,904 reproduced, 216 without a basis; wide 12,883 planes, 25,700 / 66 / 0 / 0, 1,014,381 of 1,014,381,
    ///     9 without a basis; no file reaches the search budget. The per-file word digests of the five named files and the
    ///     combined digest over all 147 equal the reference's. Near miss (D2, the reviewer's count under the staged words):
    ///     the keyframe reading, frame 0's basis applied to every frame, reproduces only 84,136 narrow and 18,314 wide
    ///     plane-frames. The wall time is written to the test output (O-6).
    /// </summary>
    [Fact]
    public void EveryFile_UvWordsEqualTheStagedReference()
    {
        var art = RequireArt();
        var paths = Directory.GetFiles(art, "*.3DC").Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(147, paths.Length);
        var narrow = new long[8];
        var wide = new long[8];
        long narrowKeyframe = 0, wideKeyframe = 0;
        var combined = new StringBuilder();
        var budget = new List<string>();
        var clock = Stopwatch.StartNew();
        foreach (var path in paths)
        {
            var name = Path.GetFileName(path);
            var file = Redguard3DcFile.Parse(File.ReadAllBytes(path), name);
            var words = file.RecoverUvWords(TestContext.Current.CancellationToken);
            var totals = file.WideFrames ? wide : narrow;
            totals[0] += words.TexturedPlanes;
            for (var stage = 1; stage <= 4; stage++)
            {
                totals[stage] += words.ComponentStages[stage];
            }

            totals[5] += words.ValidPlaneFrames;
            totals[6] += words.ReproducedPlaneFrames;
            totals[7] += words.BailPlaneFrames;
            if (words.SearchBudgetReached)
            {
                budget.Add(name);
            }

            var digest = WordDigest(words);
            combined.Append(CultureInfo.InvariantCulture, $"{name}:{digest}\n");
            if (FiveWordDigests.TryGetValue(name, out var pinned))
            {
                Assert.Equal(pinned, digest);
            }

            var keyframe = KeyframeReading(file, words);
            if (file.WideFrames)
            {
                wideKeyframe += keyframe;
            }
            else
            {
                narrowKeyframe += keyframe;
            }
        }

        clock.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"UV-word recovery over 147 files: {clock.Elapsed.TotalSeconds:F1} s"));
        Assert.Empty(budget);
        Assert.Equal(new long[] { 38_384, 76_301, 466, 1, 0, 2_750_945, 2_750_904, 216 }, narrow);
        Assert.Equal(new long[] { 12_883, 25_700, 66, 0, 0, 1_014_381, 1_014_381, 9 }, wide);
        Assert.Equal(CombinedWordDigest, Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(combined.ToString()))));
        Assert.Equal((84_136L, 18_314L), (narrowKeyframe, wideKeyframe));
    }

    /// <summary>The canonical word list's SHA-256: <c>[[plane,[U1,V1,U2,V2]],...]</c> by plane, no spaces (design 4.2 item 3).</summary>
    private static string WordDigest(Redguard3DcUvWords words)
    {
        var json = new StringBuilder("[");
        foreach (var plane in words.Planes.Where(static p => p is not null))
        {
            if (json.Length > 1)
            {
                json.Append(',');
            }

            json.Append(CultureInfo.InvariantCulture, $"[{plane!.Plane},[{plane.U1},{plane.V1},{plane.U2},{plane.V2}]]");
        }

        json.Append(']');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(json.ToString())));
    }

    /// <summary>
    ///     The keyframe reading's reproduced plane-frames: per textured plane whose frame-0 basis exists, the frames whose
    ///     stored gradients both components reproduce under frame 0's basis and the recovered words.
    /// </summary>
    private static long KeyframeReading(Redguard3DcFile file, Redguard3DcUvWords words)
    {
        long reproduced = 0;
        var key = file.Pose(0);
        var stored = Enumerable.Range(0, file.FrameCount).Select(file.StoredPlaneDataValues).ToArray();
        foreach (var plane in words.Planes.Where(static p => p is not null))
        {
            var corners = file.StoredMesh.Planes[plane!.Plane].Points;
            if (Redguard3DcUvWords.Basis(key[corners[0].PointIndex], key[corners[1].PointIndex],
                    key[corners[2].PointIndex]) is not { } basis)
            {
                continue;
            }

            var u = Redguard3DcUvWords.Gradient(basis, plane.U1, plane.U2);
            var v = Redguard3DcUvWords.Gradient(basis, plane.V1, plane.V2);
            for (var f = 0; f < file.FrameCount; f++)
            {
                var values = stored[f].AsSpan(plane.Plane * 6, 6);
                if (Redguard3DcUvWords.Reproduces(u, values[..3], !file.WideFrames) &&
                    Redguard3DcUvWords.Reproduces(v, values[3..], !file.WideFrames))
                {
                    reproduced++;
                }
            }
        }

        return reproduced;
    }

    /// <summary>The largest per-component displacement of any point from frame 0 over the frames (L-infinity).</summary>
    private static long MaximumDisplacement(Redguard3DcFile file)
    {
        var key = file.Pose(0);
        long maximum = 0;
        for (var f = 1; f < file.FrameCount; f++)
        {
            var pose = file.Pose(f);
            for (var i = 0; i < pose.Count; i++)
            {
                maximum = Math.Max(maximum, Math.Abs((long)pose[i].X - key[i].X));
                maximum = Math.Max(maximum, Math.Abs((long)pose[i].Y - key[i].Y));
                maximum = Math.Max(maximum, Math.Abs((long)pose[i].Z - key[i].Z));
            }
        }

        return maximum;
    }

    private static string Digest(IEnumerable<int> values)
    {
        var list = values.ToArray();
        var bytes = new byte[4 * list.Length];
        for (var i = 0; i < list.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4 * i), list[i]);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string RequireArt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var art = Path.Combine(root, "3dart");
        Assert.SkipWhen(!Directory.Exists(art), RealAssetPaths.SkipMessage("Redguard 3dart"));
        return art;
    }
}
