using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Classic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The <c>*CEILING</c> state a level loads with (<see cref="ArenaVoxelCeiling.Resolve" /> over
///     <see cref="ArenaInfFile.Ceilings" />), pinned against ACD.EXE v1.07's own handler 0000:EF7A (with 0000:F06B and the C
///     runtime's <c>atoi</c>) run in unicorn on each vector through the B7b verifier's harness, every <c>*CEILING</c> in
///     file order on one level-load state (the B7b package's <c>scripts/handler_vectors.py</c>, 19 of 19 agreeing;
///     <c>TestOutput/arena-walk-ceiling-20261010/receipts/handler_vectors.json</c>). The same rule matches the verifier's
///     emulation of all 93 retail .INF files (<c>receipts/retail_ceilings.json</c>). Each vector gives the wall height D80C,
///     the fog-interior flag CB5C and two of the 56 raised-platform words as the handler leaves them: interior height 7
///     (87 unscaled) and thickness 15 (100). Every near miss gets at least one vector wrong.
/// </summary>
public sealed class ArenaInfCeilingTests
{
    /// <summary>(name, text, D80C, CB5C, interior height word 7, thickness word 15), the emulated handler's values.</summary>
    private static readonly (string Name, string Text, int Height, bool Fog, int Word7, int Word39)[] Vectors =
    [
        ("one-numeric", "@FLOORS\r\n*CEILING 150 384\r\nfloora.set #2\r\n", 150, false, 130, 150),
        ("rd1-shape", "@FLOORS\r\n*BOXCAP 0\r\n*CEILING 110 282\r\n*CEILING\r\nrfloora.set\t#3\r\n", 100, false, 95, 110),
        ("rd2-shape", "@FLOORS\r\n*CEILING 120 308\r\nr2floora.set #3\r\n*CEILING\r\n*BOXCAP 3\r\nr2floord.set #3\r\n", 100,
            false, 104, 120),
        ("bare-only", "@FLOORS\r\n*CEILING\r\nifloor1.img\r\n", 100, false, 87, 100),
        ("fog-then-bare", "@FLOORS\r\n*CEILING 150 384 1\r\n*CEILING\r\nfloor.img\r\n", 100, false, 130, 150),
        ("fog-zero", "@FLOORS\r\n*CEILING 150 384 0\r\nfloor.img\r\n", 150, false, 130, 150),
        ("fog-seven", "@FLOORS\r\n*CEILING 150 384 7\r\nfloor.img\r\n", 150, true, 130, 150),
        ("height-32", "@FLOORS\r\n*CEILING 32 384\r\nfloor.img\r\n", 100, false, 130, 150),
        ("height-33-scale-31", "@FLOORS\r\n*CEILING 33 31\r\nfloor.img\r\n", 33, false, 87, 100),
        ("scale-32", "@FLOORS\r\n*CEILING 150 32\r\nfloor.img\r\n", 150, false, 10, 12),
        ("cross-line-scale", "@FLOORS\r\n*CEILING 200\r\n*BOXCAP 64\r\nfloor.img\r\n", 200, false, 21, 25),
        ("cross-line-hash", "@FLOORS\r\n*CEILING 150\r\nfloora.set #400\r\n", 150, false, 87, 100),
        ("third-on-next-line", "@FLOORS\r\n*CEILING 150 384\r\n5\r\n", 150, false, 130, 150),
        ("trailing-space-then-next", "@FLOORS\r\n*CEILING 150 384 \r\n5\r\n", 150, false, 130, 150),
        ("wrap-16-bit", "@FLOORS\r\n*CEILING 70000 300\r\nfloor.img\r\n", 4464, false, 101, 117),
        ("letters-and-signs", "@FLOORS\r\n*CEILING abc 150 x384\r\nfloor.img\r\n", 150, false, 130, 150),
        ("minus-signs", "@FLOORS\r\n*CEILING -5 -40\r\nfloor.img\r\n", 100, false, 13, 15),
        ("two-scales", "@FLOORS\r\n*CEILING 120 282\r\nfloor.img\r\n*CEILING 130 300\r\nfloor2.img\r\n", 130, false, 111,
            128),
        ("token-suffix", "@FLOORS\r\n*CEILING 140abc 300x\r\nfloor.img\r\n", 140, false, 101, 117)
    ];

    /// <summary>The vectors as theory rows.</summary>
    public static TheoryData<string> VectorNames
    {
        get
        {
            var names = new TheoryData<string>();
            foreach (var vector in Vectors)
            {
                names.Add(vector.Name);
            }

            return names;
        }
    }

    /// <summary>
    ///     Each vector's state is the handler's, and the same text with bare line feeds reads the same (the parser rejoins
    ///     the lines with CRLF, the retail files' line end, before it reads a number).
    /// </summary>
    /// <param name="name">The vector.</param>
    [Theory]
    [MemberData(nameof(VectorNames))]
    public void State_IsWhatTheGamesHandlerLeaves(string name)
    {
        var vector = Vectors.Single(candidate => candidate.Name == name);
        var ceiling = Resolve(vector.Text);
        var lineFeeds = Resolve(vector.Text.Replace("\r\n", "\n", StringComparison.Ordinal));

        Assert.Equal(vector.Height, ceiling.Height);
        Assert.Equal(vector.Fog, ceiling.FogInterior);
        Assert.Equal(vector.Word7, Word7(ceiling.BoxScales));
        Assert.Equal(vector.Word39,
            ArenaRaisedPlatformTable.Retail.Thickness(ArenaMapKind.Interior, 15, ceiling.BoxScales));
        Assert.Equal(ceiling.Height, lineFeeds.Height);
        Assert.Equal(ceiling.BoxScales, lineFeeds.BoxScales);
        Assert.Equal(ceiling.FogInterior, lineFeeds.FogInterior);
    }

    /// <summary>
    ///     Every near miss gets a vector wrong: the first line alone (RD1's 110), the last line alone (RD1 unscaled), BMT's
    ///     former reading, the first @FLOORS entry's directive (RD1 unscaled, RD2 at 120), numbers read from the directive's
    ///     own line only (the cross-line scale of 64), two scales as one product (111 is 112), a first number of 32 kept as
    ///     the height, and the fog flag kept from an earlier line.
    /// </summary>
    [Fact]
    public void NearMisses_EachGetAVectorWrong()
    {
        var nearMisses = new Dictionary<string, Func<string, (int Height, bool Fog, int Word7)>>
        {
            ["first line only"] = static text => Apply(Parse(text).Ceilings.Take(1)),
            ["last line only"] = static text => Apply(Parse(text).Ceilings.TakeLast(1)),
            ["the first floor entry's directive"] = static text =>
                Apply(Parse(text).Floors.Select(static floor => floor.Ceiling).OfType<ArenaInfCeiling>().Take(1)),
            ["numbers from the directive's line only"] = static text => Apply(LineBounded(text)),
            ["two scales as one product"] = static text => Product(Parse(text).Ceilings),
            ["a first number of 32 or less kept"] = static text =>
            {
                var ceilings = Parse(text).Ceilings;
                var state = Apply(ceilings);
                return ceilings.Count > 0 && ceilings[^1].Height > 0 ? (ceilings[^1].Height, state.Fog, state.Word7) : state;
            },
            ["the fog flag kept from an earlier line"] = static text =>
            {
                var ceilings = Parse(text).Ceilings;
                var state = Apply(ceilings);
                return (state.Height, ceilings.Any(static c => c.FogInterior), state.Word7);
            }
        };

        foreach (var (label, nearMiss) in nearMisses)
        {
            var wrong = Vectors.Count(vector => nearMiss(vector.Text) != (vector.Height, vector.Fog, vector.Word7));
            Assert.True(wrong > 0, label + " matches every vector");
        }

        Assert.All(Vectors, static vector =>
            Assert.Equal((vector.Height, vector.Fog, vector.Word7), Apply(Parse(vector.Text).Ceilings)));
    }

    /// <summary>
    ///     RD2.INF's shape: the interior ceiling draws with the texture loaded after the LAST <c>*CEILING</c> (0000:EF85 stores
    ///     it on every line), r2floord.set's first tile, slot 9 after three 3-tile sets; the first line's texture is slot 0.
    /// </summary>
    [Fact]
    public void CeilingTexture_IsTheOneLoadedAfterTheLastLine()
    {
        var inf = ArenaInfFile.ParseText(
            "@FLOORS\r\n*BOXCAP 0\r\n*CEILING 120 308\r\nr2floora.set\t#3\r\n*BOXCAP 1\r\nr2floorb.set\t#3\r\n*BOXCAP 2\r\n" +
            "r2floorc.set\t#3\r\n*CEILING\r\n*BOXCAP 3\r\nr2floord.set\t#3\r\n\r\n@WALLS\r\nwall.img\r\n", "RD2.INF");

        var textures = ArenaInfVoxelTextures.FromInf(inf);

        Assert.Equal(2, inf.Ceilings.Count);
        Assert.Equal(0, inf.Ceilings[0].FloorIndex);
        Assert.Equal(3, inf.Ceilings[1].FloorIndex);
        Assert.Equal(9, textures.Ceiling.TextureIndex);
        Assert.Equal(new ArenaVoxelTextureSlot("R2FLOORD.SET", 0), textures.Slots[9]);
        Assert.Equal(100, textures.Ceiling.Height);
        Assert.Equal([308], textures.Ceiling.BoxScales);
    }

    /// <summary>
    ///     A blank line between a directive and its texture line no longer drops it: the game runs the line when it meets
    ///     it. The texture entry keeps no directive (as authored) while the level's state has it; BMT's former reading, the
    ///     first entry's directive, saw none and loaded 100 unscaled. A file without <c>*CEILING</c> loads the default.
    /// </summary>
    [Fact]
    public void BlankLine_DoesNotDropADirective_AndNoneIsTheDefault()
    {
        var inf = ArenaInfFile.ParseText("@FLOORS\r\n*CEILING 150 384\r\n\r\nfloora.set #2\r\n", "T.INF");
        var none = ArenaInfFile.ParseText("@FLOORS\r\nfloor.img\r\n", "N.INF");

        var ceiling = ArenaInfVoxelTextures.FromInf(inf).Ceiling;
        var standard = ArenaInfVoxelTextures.FromInf(none).Ceiling;

        Assert.Null(Assert.Single(inf.Floors).Ceiling);
        Assert.Equal(150, ceiling.Height);
        Assert.Equal([384], ceiling.BoxScales);
        Assert.Equal(0, ceiling.TextureIndex);
        Assert.Empty(none.Ceilings);
        Assert.Same(ArenaVoxelCeiling.Default, standard);
        Assert.Equal(100, standard.Height);
        Assert.Empty(standard.BoxScales);
        Assert.False(standard.FogInterior);
        Assert.Null(standard.TextureIndex);
    }

    /// <summary>
    ///     The record browser shows the state the level loads: RD1.INF's shape reads 100 high with its 282 scale and two
    ///     directives, where the first texture entry's directive (BMT's former field) read no height and no scale.
    /// </summary>
    [Fact]
    public void Record_ShowsTheStateTheLevelLoads()
    {
        var record = ArenaRecordSource.BuildInfRecord("RD1.INF",
            Encoding.Latin1.GetBytes("@FLOORS\r\n*BOXCAP 0\r\n*CEILING 110 282\r\n*CEILING\r\nrfloora.set\t#3\r\n"));

        Assert.Equal(100, record.Fields["CeilingHeight"]);
        Assert.Equal("282", record.Fields["CeilingBoxScale"]);
        Assert.False((bool)record.Fields["FogInterior"]!);
        Assert.Equal(2, record.Fields["CeilingDirectives"]);
    }

    private static ArenaVoxelCeiling Resolve(string text)
    {
        return ArenaInfVoxelTextures.FromInf(Parse(text)).Ceiling;
    }

    private static int Word7(IReadOnlyList<int> scales)
    {
        return ArenaRaisedPlatformTable.Retail.Height(ArenaMapKind.Interior, 7, scales);
    }

    /// <summary>The handler's rule over some of the directives, written out independently of the resolver.</summary>
    private static (int Height, bool Fog, int Word7) Apply(IEnumerable<ArenaInfCeiling> directives)
    {
        var height = 100;
        var fog = false;
        var scales = new List<int>();
        foreach (var directive in directives)
        {
            height = directive.Height > 32 ? directive.Height : 100;
            if (directive.BoxScale >= 32)
            {
                scales.Add(directive.BoxScale);
            }

            fog = directive.FogInterior;
        }

        return (height, fog, Word7(scales));
    }

    /// <summary>The rule with every scale applied as one product, truncated once.</summary>
    private static (int Height, bool Fog, int Word7) Product(IReadOnlyList<ArenaInfCeiling> directives)
    {
        var state = Apply(directives);
        var product = directives.Where(static d => d.BoxScale >= 32).Aggregate(87L, static (word, d) => word * d.BoxScale);
        var count = directives.Count(static d => d.BoxScale >= 32);
        return (state.Height, state.Fog, (int)(product >> (8 * count)));
    }

    /// <summary>
    ///     The directives with every number read from the directive's own line only, token by token (a token's first run of
    ///     digits), instead of by the game's search, which runs on into the next line after a number that ends its line.
    /// </summary>
    private static IEnumerable<ArenaInfCeiling> LineBounded(string text)
    {
        foreach (var line in text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
        {
            var tokens = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0 || !tokens[0].Equals("*CEILING", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var numbers = tokens.Skip(1).Select(Digits).OfType<int>().ToList();
            yield return new ArenaInfCeiling(numbers.ElementAtOrDefault(0), numbers.ElementAtOrDefault(1),
                numbers.ElementAtOrDefault(2) != 0, 0);
        }
    }

    /// <summary>A token's first run of ASCII digits as a 16-bit value, or null when it has none.</summary>
    private static int? Digits(string token)
    {
        var start = 0;
        while (start < token.Length && !char.IsAsciiDigit(token[start]))
        {
            start++;
        }

        if (start == token.Length)
        {
            return null;
        }

        var value = 0;
        for (var index = start; index < token.Length && char.IsAsciiDigit(token[index]); index++)
        {
            value = (value * 10 + (token[index] - '0')) & 0xFFFF;
        }

        return value;
    }

    private static ArenaInfFile Parse(string text)
    {
        return ArenaInfFile.ParseText(text, "T.INF");
    }
}
