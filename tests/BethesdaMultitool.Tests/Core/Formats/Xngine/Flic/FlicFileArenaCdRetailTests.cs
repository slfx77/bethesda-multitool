using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): every FLIC on the Arena CD decodes, the demos' partial palette updates
///     included. The figures were measured 2026-10-13 by an independent Python walk of the disc (NOTES.txt of
///     the arena-flic-xmi-fixes-20261013 package): 91 FLICs, found by content rather than extension (20 at the
///     root, 45 under the NCAA demo, the Delta-V demo's loose ANIM.001 and 25 entries of its GLOBAL.BSA), seven
///     of which the whole-palette reader refused as "truncated palette chunk". Arena's own 20, the root's, also
///     draw as Arena's player draws them (<see cref="FlicPlayback.ArenaAcd" />).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FlicFileArenaCdRetailTests
{
    private const string ArenaCdBuild = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";

    private const string QtButton = @"DEMOS\DELTAV\GLOBAL.BSA::QT-BOTN.CEL";

    /// <summary>SHA-256 of QT-BOTN.CEL's 10,270 bytes: the digests below belong to this file.</summary>
    private const string QtButtonSourceHash = "04a558e75939544ba72387f687e4f95fe1b31e30060a1c54ef695dbd35bbb2cc";

    /// <summary>
    ///     SHA-256 of each of QT-BOTN.CEL's 23 display frames' indices (95 x 111, row-major), computed 2026-10-13 by
    ///     an independent Python decoder written from the rule that a bit-15-only control word sets the row's last
    ///     pixel and leaves the row where it is (flic_mirror.py, rule "autodesk", in the flic-qt-botn-20261013
    ///     package). Frames 17 to 22 are the ones the earlier reading drew with every line after that word one row
    ///     low (82, 68, 15, 71, 64 and 328 pixels different).
    /// </summary>
    private static readonly string[] QtButtonFrameHashes =
    [
        "8c1e8852ac505bc598ad0a336d7ffb7d508edc9f27bf2885718890dc732c5bd8",
        "906171b0514ae4bebee29c9a3f3a86281f80d4f9a4625a604231d12e46573f0d",
        "d7fa662e602f45479b91943c67ab8d3eb473e4e4483e000c3b3d3810f2dae4c8",
        "f731bec7e2decdbe1f554299335ab6bbf76b18338af5f58ab1d215d2d61bbda9",
        "4a9bca4c5695eda95b00b528d1586ac54a1a209735ad0a146d63837c7cb8538f",
        "8926f721375386b1e07e1da4a8fab646b50eea22a963c469b84dc6525b579ac3",
        "201f5437ce2c9bbdb03ebfdc9c8fc453f06156ccf9e444df2345b25823006fbf",
        "3eb2770bdb018f7e0b7316ed654a590ac0f1d38396f75302008b85daeaee9d2f",
        "72a3722b744a5f6c81508d17c7a29ab5160fc45742ec04877055205e7290e99d",
        "d59633b9b6f594a3e996c9b93473e500e18d4d8b67bd2e69af2c5df767ec04c0",
        "1376d0d5dbe02580c1831990aeeee4426c045b2c51e5a1aed4e420803498b073",
        "2945a266278aa48c18bbbf71ac4a908f3fd3697df93ff2cdd6c6c0b9c8e535e2",
        "b812fc1f7c29db5d03b33831b253a3e49b3692983a43b729a8b0f92fcb661cc0",
        "1e398a8f8b831dc7c69348636f7ad2487a9e0ba588c1c9592b3de2d688a839f6",
        "b1f94aa49e3f87aba2960612f93b2a46da956aaa39b7dabeb9141c16ee706234",
        "1b839f6a8212d333c9ec687232a39b62e5c9b4233c73e2a6ae231faae6eff0f3",
        "74fabbaa956fc636653cc579e5905f8e015a9cd64033566b84382c30971b6706",
        "8d07b9e2b8edc0944086ddaa0391ffcb6047c4e682ca041690ab61b859c1899d",
        "496692ba028d0b43acc0f0c6419a9c966adf8ea9c0e8d02a17422d51bc98df82",
        "ea71d81361419a7d060639d85becd8e82d39043705189dd1f6f89eaea46e8bd9",
        "a3fe4db557ad1ff5212666be84f8c8fc359af2d910e149862d80676733e4e4de",
        "2d99c605819711dd84139a0f12484d2ec4ec30ded9c73eda7db6f629e65c561f",
        "d4e7f8d6fdee5cfa7b2aa3b66f3d55008e316bec685c6fb773a4ce32209d73d6"
    ];

    /// <summary>
    ///     Arena's 20 root FLICs (the Steam install ships the same bytes): display frames, how many of them Arena's player
    ///     draws differently from the format, and the SHA-256 over every display frame's indices in display order as the
    ///     format reads the file and as Arena's player draws it. Computed 2026-10-13 by the arena-flic-pairfill-20261013
    ///     package's own Python decoder, written from the fill rule (scripts/flic_pairfill.py and census_arena.py); the
    ///     counts reproduce the flic-qt-botn-verify-20261013 census, 13 files and 609 of 1,061 display frames.
    /// </summary>
    private static readonly Dictionary<string, (int Frames, int ArenaDiffering, string FormatDigest, string ArenaDigest)>
        ArenaRootFlics = new(StringComparer.OrdinalIgnoreCase)
        {
            ["AFLC2.FLC"] = (30, 29,
                "f103fe47c6ea6962c0c06ce1ba08ed47c3290bdc6bfe7077d6f66afec88fe6e1",
                "4a4888f4c551a771af0b13b8c59180bd70901345573e449dfbc14c6319b8f5fe"),
            ["CHAOSVSN.FLC"] = (31, 30,
                "92ebc62e961dbe3e35f37d50ced9f23230e269bf458889727077d86a190141f1",
                "0ce68ce63b56baa8360f4d80f7dee4b155bbef297496ce61fcd748d271e4d3c9"),
            ["END01.FLC"] = (21, 0,
                "50f630a54a3b852f0088a2b2de625761e72be2824c799f8226055508da9d7b3e",
                "50f630a54a3b852f0088a2b2de625761e72be2824c799f8226055508da9d7b3e"),
            ["END02.FLC"] = (55, 0,
                "6ddc53546df5076ec72f59b58282737637cd35afb3d40bf619ae7c029445c6b8",
                "6ddc53546df5076ec72f59b58282737637cd35afb3d40bf619ae7c029445c6b8"),
            ["INTRO.FLC"] = (76, 42,
                "73626d0fc003a910516c96d706c5d179358cda6ead99f953422a59eb061a8ec3",
                "a15ea28c3061ddac888199b21bbf1cd872e4d83cc9772559dc7afaaa48b85c05"),
            ["JAGAR.FLC"] = (28, 0,
                "7bd5b074a7558387d67aa9b5f5119f30d7d65e1bbd117a245cc37edbd8375234",
                "7bd5b074a7558387d67aa9b5f5119f30d7d65e1bbd117a245cc37edbd8375234"),
            ["JAGARDTH.FLC"] = (58, 0,
                "7fd2560db3888404f3314320566f490b6657d5d991a836545042c00d47bd45af",
                "7fd2560db3888404f3314320566f490b6657d5d991a836545042c00d47bd45af"),
            ["JAGRSHLD.FLC"] = (17, 0,
                "479d1d7e5c06c93d643b479817d1bd5819af82f9c9b90721d48cf915dcac6d4f",
                "479d1d7e5c06c93d643b479817d1bd5819af82f9c9b90721d48cf915dcac6d4f"),
            ["KING.FLC"] = (90, 77,
                "7b4c0507e08fea5cfb192c96b45cffcf79e494ce8684e000ce56dfafd1c2127b",
                "94da761ad8e1b604156706ae169e1a24a3e54f20efcfe912be670839e8b2fe2b"),
            ["MAGE.CEL"] = (15, 10,
                "5d9b2637a0463918136deed1add7ee3043216a9ecff4b837e55eef828fcd27b0",
                "1fd39cc84417f88187feb4125ee15c2f3b85dfa4b386c530ffc5a67d4cb7741c"),
            ["MORPH.FLC"] = (27, 7,
                "c6aaa37b9e1458c8840ff31f7eefc2544b445b22b53a83f8ccb621bc770610da",
                "1fd8d8238281ce1881b3b75fce3968fee4ae5102b710c06ac8306391d0ead709"),
            ["NUJAGDTH.FLC"] = (62, 36,
                "d18e52b67db65dc6f9683f16a6ba175598623072ba9440d173e34ef1fac6ef26",
                "b1671470430ea394197f9437ee88d9645a7d050abd6eeac6e11fb1eac3397b21"),
            ["NUKING.FLC"] = (17, 0,
                "6a28c0dabac90a13a1917647e41f1ee482adaa71356fadb8b1414529d63f622a",
                "6a28c0dabac90a13a1917647e41f1ee482adaa71356fadb8b1414529d63f622a"),
            ["ROGUE.CEL"] = (10, 3,
                "76e0049875d4edf2ad9ff6b5572a3e92cdab9964c357f9a9d4982fb3ac261d7c",
                "1798a2f9e4ddc85428376ac96acefc179a3081e9ca577d3ff6894a9039a4875d"),
            ["SCROLL.FLC"] = (50, 47,
                "7272b5a70c2635db6b63ad92ee79cd353c92a61d1a5712e7bd07641d00e8109f",
                "3dc1adb7175c3129118b3c1bd467b988a383db8013c5c71a12d1b7fffd480e15"),
            ["STAFF.FLC"] = (31, 20,
                "ebb2f9bd82452a41c370c82b14799bee2e43be4e8b5b824fbae41e7bb7909c81",
                "3eb320614e80ab540a630ae7246ecfe5c308fff94191fb5e3320e70940656dc7"),
            ["VISION.FLC"] = (20, 19,
                "800c90b6adbc6512cd4555b644aa3a7acbb99a1329a5847f1f70f81fff366a9f",
                "d06fd7a0e32e8915eb10332fb76023ba4cc5e00d9d1ec31d62cfbd3b0e6bf4fc"),
            ["WALK.FLC"] = (390, 278,
                "c9bf75af52c6bf483fe2ab6a0e6d10b816ad48e835ad60de3352cf511adcaea6",
                "215e125d18b5d19f0f52be33481803f29a6ef9f62a3d106054596a6ad16e6e78"),
            ["WARHAFT.FLC"] = (18, 0,
                "e379a8ad4440912a0760353020146e590b2b51b8a90a0ea3a1b2385e98ecc107",
                "e379a8ad4440912a0760353020146e590b2b51b8a90a0ea3a1b2385e98ecc107"),
            ["WARRIOR.CEL"] = (15, 11,
                "f2ae0880b587bc13b1d0d4e8913115ca68c7df3d61e1544e6f6f70551989868b",
                "4e5c6b6a99f0aaa560bf7a825eb4292d1f7b77bbeb2729a3a9b4ce59db48dfa0")
        };

    /// <summary>The seven that need partial palette packets, with their measured geometry and display frames.</summary>
    private static readonly Dictionary<string, (int Width, int Height, int Frames)> PartialPaletteFlics =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [@"DEMOS\NCAA2\LOGO1.FLC"] = (320, 200, 37),
            [@"DEMOS\NCAA2\LOGO2.FLC"] = (320, 200, 25),
            [@"DEMOS\DELTAV\GLOBAL.BSA::REP-BOTN.CEL"] = (232, 89, 56),
            [@"DEMOS\DELTAV\GLOBAL.BSA::QT-BOTN.CEL"] = (95, 111, 23),
            [@"DEMOS\DELTAV\GLOBAL.BSA::NG-BOTN.CEL"] = (320, 117, 54),
            [@"DEMOS\DELTAV\GLOBAL.BSA::INTRO5.FLC"] = (320, 200, 9),
            [@"DEMOS\DELTAV\GLOBAL.BSA::DEATH15.FLC"] = (320, 200, 31)
        };

    /// <summary>
    ///     Every FLIC decodes to its declared frame count on the CLI's route, and the strict media route decodes
    ///     the same pixels and palettes for all 91, QT-BOTN.CEL included. That one used to be refused: blocks 17,
    ///     18 and 20 each seemed to write two pixels on row 111 of its 111-row canvas, because a last-pixel control
    ///     word earlier in each block was read as advancing the row. Read as the demo's player D.EXE reads it
    ///     (18D1:0989), the word leaves the row alone and those lines are on row 110. A source declaring Arena routes
    ///     exactly the 20 root FLICs to Arena's player (<see cref="FlicPlaybackRouting" />); the two demos' 71 keep the
    ///     format, which this test decodes for every file.
    /// </summary>
    [Fact]
    public void EveryFlicOnTheDisc_DecodesToItsDeclaredFrameCount()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(ArenaCdBuild);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena 1994-10-18 CD build"));

        var flics = 0;
        var partial = 0;
        var arenaRouted = 0;
        var qtButtonChecked = false;
        foreach (var (label, bytes) in EnumerateFlics(root))
        {
            flics++;

            // A source declaring Arena routes exactly its 20 root FLICs to Arena's player; the demos keep the format.
            if (FlicPlaybackRouting.Select(BethesdaGame.Arena, label) == FlicPlayback.ArenaAcd)
            {
                Assert.True(ArenaRootFlics.ContainsKey(label), $"{label} routes to Arena's player but is not Arena's.");
                arenaRouted++;
            }

            var flic = FlicFile.Parse(bytes, label);
            Assert.Equal(flic.DeclaredFrameCount, flic.Frames.Count);
            if (PartialPaletteFlics.TryGetValue(label, out var expected))
            {
                Assert.Equal(expected, (flic.Width, flic.Height, flic.Frames.Count));
                partial++;
            }

            // No refusal is expected: a strict-route exception names the file and fails the test.
            var bounded = FlicFile.ParseBounded(bytes, label, new FlicDecodeLimits());
            Assert.Equal(flic.Frames.Count, bounded.Frames.Count);
            for (var i = 0; i < flic.Frames.Count; i++)
            {
                Assert.Equal(flic.Frames[i].Image.Indices, bounded.Frames[i].Image.Indices);
                Assert.True(flic.Frames[i].Palette.Rgba.SequenceEqual(bounded.Frames[i].Palette.Rgba),
                    $"{label} frame {i}: the two routes disagree on the palette.");
            }

            if (label.Equals(QtButton, StringComparison.OrdinalIgnoreCase))
            {
                Assert.Equal(QtButtonSourceHash, Hash(bytes));
                Assert.Equal<string[]>(QtButtonFrameHashes,
                    [.. bounded.Frames.Select(static frame => Hash(frame.Image.Indices))]);
                qtButtonChecked = true;
            }
        }

        Assert.Equal(91, flics);
        Assert.Equal(PartialPaletteFlics.Count, partial);
        Assert.Equal(ArenaRootFlics.Count, arenaRouted);
        Assert.True(qtButtonChecked, $"{QtButton} was not found on the disc.");
    }

    /// <summary>
    ///     Arena's 20 root FLICs draw as Arena's player draws them (ACD.EXE fills a repeated pair through 0000:77CE): both
    ///     routes agree under <see cref="FlicPlayback.ArenaAcd" />, the strict route verifies every loop-back block on the
    ///     format's reading (8 of these files keep wrongly filled pixels through theirs), the fill leaves every palette
    ///     alone, and the frames match the independent decoder's digests under both readings. 13 files and 609 of the
    ///     1,061 display frames differ from the format's reading: KING.FLC 77 of 90, WALK.FLC 278 of 390, MAGE.CEL 10 of
    ///     15. The format's digests pin that reading as it was.
    /// </summary>
    [Fact]
    public void ArenasRootFlics_DrawAsArenasPlayerDrawsThem()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(ArenaCdBuild);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena 1994-10-18 CD build"));

        var files = 0;
        var frames = 0;
        var differing = 0;
        var affected = 0;
        foreach (var path in Directory.EnumerateFiles(root).Order(StringComparer.OrdinalIgnoreCase))
        {
            var label = Path.GetFileName(path);
            if (!ArenaRootFlics.TryGetValue(label, out var expected))
            {
                continue;
            }

            var bytes = File.ReadAllBytes(path);
            var format = FlicFile.ParseBounded(bytes, label, new FlicDecodeLimits());
            var legacy = FlicFile.Parse(bytes, label, FlicPlayback.ArenaAcd);
            var arena = FlicFile.ParseBounded(bytes, label, new FlicDecodeLimits(), FlicPlayback.ArenaAcd);

            Assert.Equal(expected.Frames, arena.Frames.Count);
            Assert.Equal(arena.Frames.Count, legacy.Frames.Count);
            Assert.Equal(arena.Frames.Count, format.Frames.Count);
            var changed = 0;
            for (var i = 0; i < arena.Frames.Count; i++)
            {
                Assert.Equal(arena.Frames[i].Image.Indices, legacy.Frames[i].Image.Indices);
                Assert.True(arena.Frames[i].Palette.Rgba.SequenceEqual(format.Frames[i].Palette.Rgba),
                    $"{label} frame {i}: the fill changed a palette.");
                changed += arena.Frames[i].Image.Indices.AsSpan().SequenceEqual(format.Frames[i].Image.Indices) ? 0 : 1;
            }

            Assert.Equal(expected.ArenaDiffering, changed);
            Assert.Equal(expected.FormatDigest, SequenceHash(format));
            Assert.Equal(expected.ArenaDigest, SequenceHash(arena));
            files++;
            frames += arena.Frames.Count;
            differing += changed;
            affected += changed > 0 ? 1 : 0;
        }

        Assert.Equal((20, 1061, 609, 13), (files, frames, differing, affected));
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>SHA-256 over every display frame's indices, in display order.</summary>
    private static string SequenceHash(FlicFile flic)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var frame in flic.Frames)
        {
            hash.AppendData(frame.Image.Indices);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    ///     Loose files whose header carries a FLIC magic, then the entries of each GLOBAL.BSA, labeled by their
    ///     path under the build (an entry as <c>archive::entry</c>). One file is read at a time.
    /// </summary>
    private static IEnumerable<(string Label, byte[] Bytes)> EnumerateFlics(string root)
    {
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var path in files)
        {
            var head = new byte[6];
            int read;
            using (var stream = File.OpenRead(path))
            {
                read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            }

            if (read == head.Length && FlicFile.IsFlic(head))
            {
                yield return (Path.GetRelativePath(root, path), File.ReadAllBytes(path));
            }
        }

        foreach (var path in files.Where(static f => Path.GetFileName(f).Equals("GLOBAL.BSA", StringComparison.OrdinalIgnoreCase)))
        {
            using var archive = ArchiveReader.Open(path);
            foreach (var entry in archive.ListFiles())
            {
                var bytes = archive.Extract(entry);
                if (FlicFile.IsFlic(bytes))
                {
                    yield return ($"{Path.GetRelativePath(root, path)}::{entry.Name}", bytes);
                }
            }
        }
    }
}
