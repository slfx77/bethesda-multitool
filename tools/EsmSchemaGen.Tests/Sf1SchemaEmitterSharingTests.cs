using System.Text;
using System.Text.RegularExpressions;
using EsmSchemaGen.Emit;
using EsmSchemaGen.Ir;
using Xunit;

namespace EsmSchemaGen.Tests;

/// <summary>Factory emission must expand to the unchanged schema expressions, including every literal and field.</summary>
public sealed class Sf1SchemaEmitterSharingTests
{
    [Fact]
    public void EqualSeparatelyAllocatedSubtreesShareCodeButKeepFreshConstructionCalls()
    {
        static StructDef Make() => new([new FieldDef(PrimType.Float) { Name = "Value" }]) { Signature = "DATA" };
        RecordDef[] records = [new("ZZZZ", [Make(), Make()]), new("AAAA", [Make()])];

        var ordinary = SchemaEmitter.EmitGame("X", records);
        var factored = SchemaEmitter.EmitGame("X", records, factorMembers: true);

        Assert.Single(FactoryPattern.Matches(factored).Cast<Match>());
        Assert.Equal(3, ReferencePattern.Matches(factored).Count);
        Assert.Contains("private static MemberDef SchemaMember0000() =>\n        new StructDef(", factored,
            StringComparison.Ordinal);
        Assert.Equal(ordinary, ExpandFactories(factored));
        Assert.Equal(factored, SchemaEmitter.EmitGame("X", records, factorMembers: true));
        Assert.Equal(ordinary, SchemaEmitter.EmitGame("X", records));
    }

    [Fact]
    public void DifferentMetadataAndOrderedChildrenRemainDifferentExpressions()
    {
        var field = new FieldDef(PrimType.LenString)
        {
            Signature = "TEXT", Name = "literal SchemaMember0000(), ; \" \\", Required = true,
            MinFormVersion = 2, MaxFormVersionExclusive = 8, DefaultValue = -7, FixedSize = 4, LengthPrefix = 2,
            EnumRefName = "enum", InlineEnum = new EnumDef("choices", [new EnumMember(4, "four")]),
            InlineFlags = new FlagsDef("flags", [new FlagMember(3, "third")])
        };
        var structure = new StructDef([field, new FormIdDef { Targets = ["WEAP", "ARMO"] }])
        {
            Signature = "DATA", Name = "", Required = true, DefaultValue = 5,
            MinFormVersion = 3, MaxFormVersionExclusive = 9, OptionalFromElement = 1
        };
        MemberDef[] members =
        [
            structure,
            structure with { Signature = "DAT2" },
            structure with { Name = null },
            structure with { Required = false },
            structure with { DefaultValue = null },
            structure with { MinFormVersion = null },
            structure with { MaxFormVersionExclusive = 10 },
            structure with { OptionalFromElement = null },
            structure with { Members = structure.Members.Reverse().ToArray() },
            structure with { Members = [field with { LengthPrefix = 4 }, structure.Members[1]] },
            new ArrayDef(structure) { Signature = "ARRY", Count = -2, CountRef = "count" },
            new ArrayDef(structure) { Signature = "ARRY", Count = -4, CountRef = "count" },
            new ArrayDef(structure) { Signature = "ARRY", Count = -2, CountRef = "other" },
            new UnionDef("first", [new EmptyDef(), new UnusedDef(-255), new UnknownMemberDef("opaque")]),
            new UnionDef("second", [new EmptyDef(), new UnusedDef(-255), new UnknownMemberDef("opaque")])
        ];
        RecordDef[] records = [new("TEST", members) { Name = "first" }, new("TEST", []) { Name = "second" }];

        var factored = SchemaEmitter.EmitGame("X", records, factorMembers: true);

        Assert.Equal(members.Length, FactoryPattern.Matches(factored).Count);
        Assert.Equal(SchemaEmitter.EmitGame("X", records), ExpandFactories(factored));
    }

    [Fact]
    public void EmptyGameAndLeafOnlyRecordsNeedNoFactories()
    {
        Assert.Equal(SchemaEmitter.EmitGame("X", []), SchemaEmitter.EmitGame("X", [], factorMembers: true));
        RecordDef[] records = [new("TEST", [new FieldDef(PrimType.U32) { Signature = "DATA" }])];

        Assert.Equal(SchemaEmitter.EmitGame("X", records), SchemaEmitter.EmitGame("X", records, factorMembers: true));
    }

    [Fact]
    public void FullStarfieldFactoryExpansionEqualsAllOriginalRecordExpressions()
    {
        var path = TestPaths.FindRepoFile("Sample/Reference_Code/TES5Edit/Core/wbDefinitionsSF1.pas");
        Assert.SkipUnless(path is not null, "wbDefinitionsSF1.pas not found under the repo.");
        var parser = DefinitionsFileParser.LoadWithCommon(path!);
        Assert.Equal(202, parser.Records.Count);
        Assert.Equal(0, parser.ParseFailures);

        var ordinary = SchemaEmitter.EmitGame("StarfieldSchema", parser.Records);
        var factored = SchemaEmitter.EmitGame("StarfieldSchema", parser.Records, factorMembers: true);
        var expanded = ExpandFactories(factored);

        Assert.True(string.Equals(ordinary, expanded, StringComparison.Ordinal),
            "Expanding Starfield factories changed an original record expression or its authored order.");
        // The original 43.8 MB source exhausted the bounded compiler. Keep a discriminating reduction check.
        Assert.InRange(factored.Length, 1, ordinary.Length / 10);
    }

    // Match whole generated code lines only, never names or apparent calls embedded in schema string literals.
    private static readonly Regex FactoryPattern = new(
        "\n    private static MemberDef (?<name>SchemaMember[0-9]+)\\(\\) =>\n(?<body>(?: {8}[^\n]*\n)+)",
        RegexOptions.CultureInvariant);

    private static readonly Regex ReferencePattern = new(
        "^(?<indent> *)(?<name>SchemaMember[0-9]+)\\(\\)(?<suffix>,?)$",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static string ExpandFactories(string source)
    {
        var bodies = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var records = FactoryPattern.Replace(source, match =>
        {
            var body = match.Groups["body"].Value.TrimEnd('\n');
            Assert.EndsWith(";", body, StringComparison.Ordinal);
            bodies.Add(match.Groups["name"].Value, body[..^1].Split('\n').Select(line => line[8..]).ToArray());
            return string.Empty;
        });
        var output = new StringBuilder();
        var lines = records.Split('\n');
        Assert.Equal(string.Empty, lines[^1]);
        foreach (var line in lines[..^1])
        {
            AppendLine(line, output, bodies);
        }

        return output.ToString();
    }

    private static void AppendLine(string line, StringBuilder output, IReadOnlyDictionary<string, string[]> bodies)
    {
        var match = ReferencePattern.Match(line);
        if (!match.Success)
        {
            output.Append(line).Append('\n');
            return;
        }

        Assert.True(bodies.TryGetValue(match.Groups["name"].Value, out var body), "Missing factory body.");
        for (var index = 0; index < body!.Length; index++)
        {
            var expanded = match.Groups["indent"].Value + body[index];
            if (index == body.Length - 1)
            {
                expanded += match.Groups["suffix"].Value;
            }

            AppendLine(expanded, output, bodies);
        }
    }
}
