using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Fallout;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): every compiled script of the two original CDs (Sample/Builds) and the two Steam
///     installs, read through each install's own mount with its own game's table, against the counts of the two reports
///     (REPORT.md part 3; VERIFY.md V5, V6, V10), and the three near misses of DESIGN-F12's P1 paragraph. Measured with
///     the package's Python model of this reader on November 20, 2026 (F12-SCRIPT-READ/measure/proto_*.txt): the model
///     reproduces the verifier's walk exactly (5 and 1 short calls; 545 and 287 leaked results).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutScriptRetailTests
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";

    private static readonly string[] Fallout1Short =
        ["GATEDEMO.INT@0B60", "GLOW4W~1.INT@01C0", "GLOW4W~1.INT@01FE", "PRISON.INT@0DC6", "SAMMY.INT@0564"];

    private static readonly string[] Fallout2CdShort = ["MITOILET.INT@0910"];

    private static readonly string[] None = [];

    private static readonly string[] Fallout2Calls = ["SCCOP.INT@1672"];

    private static readonly string[] Fallout1Bootstrap = ["SURF.INT"];

    private static readonly string[] Fallout2Bootstrap = ["MIJERKY.INT", "MIJOSHLF.INT", "SURF.INT"];

    private static readonly string[] Fallout1Leaks = ["CHILDR~1.INT"];

    private static readonly string[] Fallout2Leaks = ["DCCRAPS.INT", "VCANDY.INT", "ZCCRPDEL.INT"];

    [Theory]
    [InlineData("fallout1-cd", 952, 17_320, 740_568, 65_774, 2_960)]
    [InlineData("fallout2-cd", 1_443, 34_049, 3_558_631, 273_936, 3_608)]
    [InlineData("fallout1-steam", 952, 17_321, 740_979, 65_800, 2_960)]
    [InlineData("fallout2-steam", 1_443, 34_123, 3_550_881, 272_937, 3_614)]
    public void EveryScriptIsReadWithItsResiduesByName(
        string build, int scripts, int procedures, int instructions, int statements, int initStatements)
    {
        var (game, root) = Resolve(build);
        var stopwatch = Stopwatch.StartNew();
        var census = TakeCensus(game, root, FalloutScriptOpcodeTable.For(game));
        stopwatch.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: {census.Scripts} scripts read and walked in {stopwatch.Elapsed.TotalSeconds:F2} s"));

        Assert.Equal(scripts, census.Scripts);
        Assert.Equal(0, census.Unread);
        Assert.Equal(procedures, census.Procedures);
        Assert.Equal(instructions, census.Instructions);

        // The statement listing's unit (fix pass M4): in the bodies 65,774 on the 1997 CD, the count of the design
        // review's forward reader walked once per distinct body; the init code apart.
        Assert.Equal(statements, census.Statements);
        Assert.Equal(initStatements, census.InitStatements);
        Assert.Empty(census.Sites(FalloutScriptConditionKind.UndefinedOpcode));
        Assert.Empty(census.Sites(FalloutScriptConditionKind.BadWord));
        Assert.Empty(census.Sites(FalloutScriptConditionKind.OverBound));
        Assert.Empty(census.Sites(FalloutScriptConditionKind.FlowNotFollowed));
        Assert.Empty(census.Sites(FalloutScriptConditionKind.PathDoesNotReturn));
        var fallout2 = game == BethesdaGame.Fallout2;
        var shortCalls = build switch
        {
            "fallout2-cd" => Fallout2CdShort,
            "fallout2-steam" => None, // the Steam build's MITOILET passes set_local_var its two values
            _ => Fallout1Short
        };
        Assert.Equal(shortCalls, census.Sites(FalloutScriptConditionKind.ArgumentCountShort));
        Assert.Equal(fallout2 ? Fallout2Calls : None, census.Sites(FalloutScriptConditionKind.CallArgumentCount));
        Assert.Equal(fallout2 ? Fallout2Bootstrap : Fallout1Bootstrap,
            census.ScriptsWith(FalloutScriptConditionKind.JumpIntoBootstrap));
        Assert.Superset((fallout2 ? Fallout2Leaks : Fallout1Leaks).ToHashSet(StringComparer.Ordinal),
            census.ScriptsWith(FalloutScriptConditionKind.LeakedResult).ToHashSet(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("fallout1-cd", 776)]
    [InlineData("fallout2-cd", 4_951)]
    public void GiqOptionWithFourArgumentsBreaksThePaths(string build, int measured)
    {
        // Near miss: giq_option read as popping 4 (the documented form) leaves its fifth value on every path, and the
        // paths meet out of step (the model: 776 and 4,951 places; the verifier counted 776 and 4,994 with its own
        // effects). The true table: none.
        var (game, root) = Resolve(build);
        var table = FalloutScriptOpcodeTable.For(game);
        var rows = table.Opcodes.Select(o => o.Value == 0x8121 ? o with { Pops = 4 } : o).ToList();
        var nearMiss = new FalloutScriptOpcodeTable(game, "near miss: giq_option pops 4", rows, table.HandlerNames,
            table.HandlerSource);

        var broken = TakeCensus(game, root, nearMiss).Sites(FalloutScriptConditionKind.FlowNotFollowed).Count;

        Assert.True(broken >= measured * 9 / 10, string.Create(CultureInfo.InvariantCulture,
            $"{broken} places where paths meet out of step; the model measured {measured}"));
    }

    [Fact]
    public void TheFalloutTableOnFallout2ScriptsIsLoud()
    {
        // Near miss: Fallout 2's scripts read with the 1997 table: short calls go from 1 to 731 (the model; all
        // underflows 803, the verifier's count).
        var (game, root) = Resolve("fallout2-cd");
        Assert.Equal(BethesdaGame.Fallout2, game);

        var wrong = TakeCensus(game, root, FalloutScriptOpcodeTable.For(BethesdaGame.Fallout1));

        Assert.True(wrong.Sites(FalloutScriptConditionKind.ArgumentCountShort).Count >= 700);
    }

    [Fact]
    public void TheFallout2TableOnFalloutScriptsIsSilentAndPinnedByName()
    {
        // The SILENT near miss (VERIFY.md V7): the 18 call sites of 80E5, 80E6 and 8109 change their names and the
        // conditions change only by two short calls (BARTER, TOWNMAP), the same kind a broken script reports. The
        // listing's first line, which names the table, is what shows it.
        var (game, root) = Resolve("fallout1-cd");
        using var install = FalloutScriptInstall.Open(game, root);
        var right = new Dictionary<string, int>(StringComparer.Ordinal);
        var wrong = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var script in install.ListScripts(TestContext.Current.CancellationToken))
        {
            var bytes = install.Read(script.Path)!;
            Count(FalloutScriptFile.Parse(bytes, script.Stem, BethesdaGame.Fallout1), right);
            Count(FalloutScriptFile.Parse(bytes, script.Stem, BethesdaGame.Fallout2), wrong);
        }

        Assert.Equal(new Dictionary<string, int>
        {
            ["barter_offer"] = 5,
            ["barter_asking"] = 12,
            ["fo1_8109_set_flag"] = 1
        }, right);
        Assert.Equal(new Dictionary<string, int>
        {
            ["wm_area_set_pos"] = 5,
            ["set_exit_grids"] = 12,
            ["inven_cmds"] = 1
        }, wrong);
    }

    [Theory]
    [InlineData("fallout1-cd", 72, 6, 29)]
    [InlineData("fallout2-cd", 155, 6, 100)]
    public void TheMapHeaderScriptWordIsOneBased(string build, int maps, int withoutScript, int ownScript)
    {
        // VERIFY.md V9a: word - 1 names the map's own script on 29 and 100 maps; the near miss, the raw word as the
        // line, names it on none. 0 is none on 6 and 6 maps; no map holds -1.
        var (game, root) = Resolve(build);
        using var world = FalloutWorldInstall.Open(game, root);
        using var scripts = FalloutScriptInstall.Open(game, root);
        var list = scripts.List!;
        int count = 0, none = 0, minusOne = 0, own = 0, ownRaw = 0;
        foreach (var file in world.ListMaps(TestContext.Current.CancellationToken))
        {
            Assert.True(FalloutMapFile.TryParse(world.Read(file.Path)!, file.Stem, out var map, out var error), error);
            count++;
            none += map.ScriptWord == 0 ? 1 : 0;
            minusOne += map.ScriptWord == uint.MaxValue ? 1 : 0;
            own += map.ScriptLine is { } line && Names(list, line, file.Stem) ? 1 : 0;
            ownRaw += map.ScriptWord < list.Entries.Count && Names(list, (int)map.ScriptWord, file.Stem) ? 1 : 0;
            if (file.Stem.Equals("BRODEAD", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Equal("BroDead", list.Entries[map.ScriptLine!.Value].Stem);
                Assert.Equal(659, map.ListNumber);
            }
        }

        Assert.Equal(maps, count);
        Assert.Equal(withoutScript, none);
        Assert.Equal(0, minusOne);
        Assert.Equal(ownScript, own);
        Assert.Equal(0, ownRaw);
    }

    [Fact]
    public void KillianDarkwatersPrototypeNamesKillian()
    {
        // VERIFY.md V9b: 00000079.PRO holds 0x0400002E; line 46 (0-based) is Killian.int; the 1-based near miss names
        // line 45, Jain.
        var (game, root) = Resolve("fallout1-cd");
        using var install = FalloutScriptInstall.Open(game, root);
        var pro = FalloutProFile.Parse(install.Read(@"PROTO\CRITTERS\00000079.PRO")!, "00000079.PRO");

        Assert.Equal(0x0400002Eu, pro.ScriptId);
        Assert.Equal("Killian", install.List!.Entries[pro.ScriptLine!.Value].Stem);
        Assert.Equal("Jain", install.List.Entries[pro.ScriptLine.Value - 1].Stem);
    }

    private static bool Names(FalloutScriptList list, int line, string stem)
    {
        return line >= 0 && line < list.Entries.Count
                         && string.Equals(list.Entries[line].Stem, stem, StringComparison.OrdinalIgnoreCase);
    }

    private static void Count(FalloutScriptFile file, Dictionary<string, int> names)
    {
        foreach (var instruction in file.Instructions)
        {
            if (instruction.Value is 0x80E5 or 0x80E6 or 0x8109)
            {
                var name = file.OpcodeTable.Find(instruction.Word)!.Name;
                names[name] = names.GetValueOrDefault(name) + 1;
            }
        }
    }

    private static (BethesdaGame Game, string Root) Resolve(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = build switch
        {
            "fallout1-cd" => RealAssetPaths.SampleDirectory(Fallout1Cd),
            "fallout2-cd" => RealAssetPaths.SampleDirectory(Fallout2Cd),
            "fallout1-steam" => RealAssetPaths.Classics.Fallout1(),
            _ => RealAssetPaths.Classics.Fallout2()
        };
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(build));
        Assert.True(FalloutScriptInstall.TryLocate(root, out var game, out var located), root);
        return (game, located);
    }

    private static Census TakeCensus(BethesdaGame game, string root, FalloutScriptOpcodeTable table)
    {
        using var install = FalloutScriptInstall.Open(game, root);
        var census = new Census();
        foreach (var script in install.ListScripts(TestContext.Current.CancellationToken))
        {
            census.Scripts++;
            var bytes = install.Read(script.Path);
            if (bytes is null || !FalloutScriptFile.TryParse(bytes, script.Stem + ".INT", table, out var file, out _))
            {
                census.Unread++;
                continue;
            }

            census.Procedures += file.Procedures.Count;
            census.Instructions += file.Instructions.Count;
            var (bodies, init) = FalloutScriptStatementReader.Count(file);
            census.Statements += bodies;
            census.InitStatements += init;
            foreach (var condition in file.Conditions)
            {
                census.Add(condition.Kind, file.Name, condition.Offset);
            }
        }

        return census;
    }

    private sealed class Census
    {
        private readonly List<(FalloutScriptConditionKind Kind, string Script, int? Offset)> _conditions = [];

        public int Scripts { get; set; }

        public int Unread { get; set; }

        public int Procedures { get; set; }

        public int Instructions { get; set; }

        public int Statements { get; set; }

        public int InitStatements { get; set; }

        public void Add(FalloutScriptConditionKind kind, string script, int? offset)
        {
            _conditions.Add((kind, script.ToUpperInvariant(), offset));
        }

        /// <summary>"SCRIPT.INT@OFFS" of each condition of a kind, sorted.</summary>
        public List<string> Sites(FalloutScriptConditionKind kind)
        {
            return _conditions.Where(c => c.Kind == kind)
                .Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Script}@{c.Offset ?? 0:X4}"))
                .Order(StringComparer.Ordinal).ToList();
        }

        /// <summary>The scripts with at least one condition of a kind, sorted.</summary>
        public List<string> ScriptsWith(FalloutScriptConditionKind kind)
        {
            return _conditions.Where(c => c.Kind == kind).Select(c => c.Script).Distinct().Order(StringComparer.Ordinal)
                .ToList();
        }
    }
}
