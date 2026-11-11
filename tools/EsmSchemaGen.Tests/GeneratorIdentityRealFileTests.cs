using System.Security.Cryptography;
using System.Text;
using EsmSchemaGen;
using EsmSchemaGen.Emit;
using Xunit;

namespace EsmSchemaGen.Tests;

/// <summary>
///     SF-SCHEMA rule P11 (G18): the Starfield forms change nothing for the seven committed games. Each game's
///     definitions are loaded with Common and emitted in memory, exactly as <c>EsmSchemaGen emit</c> writes them (UTF-8,
///     no byte-order mark, LF), and the text's SHA-256 must equal the HEAD generator's output for the same file, recorded
///     by the integrator BEFORE the generator change was applied (integration step 0) in
///     <c>tools/EsmSchemaGen.Tests/GeneratorIdentity.head.sha256</c> (one "&lt;sha256&gt;  &lt;Class&gt;.g.cs" line per
///     game). These are HEAD's generator outputs, not the committed .g.cs files, which predate HEAD (C1). Skipped when
///     the xEdit checkout is absent; FAILS when the recorded table is missing, so the identity cannot pass vacuously.
/// </summary>
public class GeneratorIdentityRealFileTests
{
    private const string ExpectedTable = "tools/EsmSchemaGen.Tests/GeneratorIdentity.head.sha256";

    private static readonly (string Suffix, string Class)[] CommittedGames =
    [
        ("TES3", "Tes3Schema"), ("TES4", "OblivionSchema"), ("FO3", "Fallout3Schema"), ("FNV", "FalloutNvSchema"),
        ("TES5", "SkyrimSchema"), ("FO4", "Fallout4Schema"), ("FO76", "Fallout76Schema")
    ];

    [Fact]
    public void CommittedGames_EmitHeadsOutput_ByteForByte()
    {
        var common = TestPaths.FindRepoFile("Sample/Reference_Code/TES5Edit/Core/wbDefinitionsCommon.pas");
        Assert.SkipUnless(common is not null, "The xEdit checkout (wbDefinitionsCommon.pas) is not under the repo.");
        var table = TestPaths.FindRepoFile(ExpectedTable);
        Assert.True(table is not null,
            $"{ExpectedTable} is missing: record HEAD's generator output hashes (integration step 0) before trusting P11.");

        var expected = File.ReadAllLines(table!)
            .Where(line => line.Trim().Length > 0)
            .Select(line => line.Split("  ", 2, StringSplitOptions.TrimEntries))
            .ToDictionary(parts => parts[1].TrimStart('*'), parts => parts[0].ToLowerInvariant(),
                StringComparer.Ordinal);
        var core = Path.GetDirectoryName(common!)!;
        var compared = 0;
        foreach (var (suffix, className) in CommittedGames)
        {
            var definitions = Path.Combine(core, $"wbDefinitions{suffix}.pas");
            Assert.True(File.Exists(definitions), $"{definitions} is missing from the xEdit checkout.");
            Assert.True(expected.TryGetValue($"{className}.g.cs", out var recorded),
                $"{ExpectedTable} has no line for {className}.g.cs.");

            var parser = DefinitionsFileParser.LoadWithCommon(definitions);
            var text = SchemaEmitter.EmitGame(className, parser.Records);
            var actual = Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false).GetBytes(text)))
                .ToLowerInvariant();

            Assert.False(parser.Builder.IsStarfield);
            Assert.True(actual == recorded,
                $"{className}: the generator's output moved (HEAD {recorded}, now {actual}); rule P11 is broken.");
            compared++;
        }

        Assert.Equal(CommittedGames.Length, compared);
    }
}
