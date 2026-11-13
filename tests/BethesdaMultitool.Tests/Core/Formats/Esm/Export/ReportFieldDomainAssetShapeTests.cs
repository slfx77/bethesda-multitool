using System.Reflection;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Esm.Export.Report;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export;

/// <summary>
///     Bounds for the asset-path shape of <see cref="ReportFieldDomain" /> (layer 4 of the sample-shape list): it
///     runs on the non-backtracking engine with its pattern text unchanged, sits at its old place in the list with
///     its old rule, keeps every result the old backtracking engine gave, and stays linear on a long display without
///     a path shape. Every expected value is a hand walk of the old pattern; the differential check runs the old text
///     on the old engine.
/// </summary>
public sealed class ReportFieldDomainAssetShapeTests
{
    private const string OldAssetText =
        @"[\\/].+\.(nif|dds|ddx|bsa|wav|xwm|xma|mp3|lip|kf|ini|txt|esp|esm|bmp|jpg|png)\b";

    // A record type, section and key that miss layers 1 to 3: "ZZQQ" is no record type of BuildRules or
    // BuildSectionWildcardRules (none of those uses "*"), and "zzqq" is no suffix of BuildSuffixFamily.
    private const string ProbeRecordType = "ZZQQ";
    private const string ProbeSection = "Zzqq Probe";
    private const string ProbeKey = "Zzqq";

    // The old element was built with RegexOptions.IgnoreCase | CultureInvariant | Compiled; without Compiled the
    // oracle is the plain backtracking interpreter. The timeout only stops a runaway oracle: the oracle never sees
    // a large input.
    private static readonly TimeSpan OracleTimeout = TimeSpan.FromSeconds(1);

    // Catches: the field reverted to RegexOptions.Compiled, Compiled kept beside NonBacktracking, IgnoreCase or
    // CultureInvariant dropped, another option added, or any edit to the pattern text (the language would no
    // longer be the old one).
    [Fact]
    public void Asset_shape_runs_non_backtracking_with_its_old_text()
    {
        var regex = ReportFieldDomain.AssetPathShape;

        Assert.Equal(
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
            regex.Options);
        Assert.False(regex.Options.HasFlag(RegexOptions.Compiled));
        Assert.Equal(OldAssetText, regex.ToString());
    }

    // Catches: the list still building its own inline asset regex (so production keeps the old engine while the
    // field passes its own test), the field declared below the list (the fourth element would be null), the
    // element moved or given another rule, and any change to the other four elements (text, options or order).
    [Fact]
    public void Sample_shape_list_uses_the_field_at_its_old_place_and_keeps_the_other_rules()
    {
        AssertListUsesTheAssetField();

        var rules = SampleShapeRules();
        const RegexOptions oldOptions = RegexOptions.CultureInvariant | RegexOptions.Compiled;

        Assert.Equal(@"\(0x[0-9A-Fa-f]{8}\)\s*$", rules[0].Pattern.ToString());
        Assert.Equal(oldOptions, rules[0].Pattern.Options);
        Assert.IsType<ReportFieldDomain.ResolvedReference>(rules[0].Rule);

        Assert.Equal("^(Yes|No|True|False)$", rules[1].Pattern.ToString());
        Assert.Equal(oldOptions, rules[1].Pattern.Options);
        Assert.IsType<ReportFieldDomain.BoolAny>(rules[1].Rule);

        Assert.Equal("^0x[0-9A-Fa-f]+$", rules[2].Pattern.ToString());
        Assert.Equal(oldOptions, rules[2].Pattern.Options);
        Assert.IsType<ReportFieldDomain.HexBitmask>(rules[2].Rule);

        Assert.Equal(@"^-?\d+(\.\d+)?$", rules[4].Pattern.ToString());
        Assert.Equal(oldOptions, rules[4].Pattern.Options);
        Assert.IsType<ReportFieldDomain.NumericAny>(rules[4].Rule);
    }

    // Rows A1 to A12 of the design (section 2.2). Catches, per row: A3 a case-sensitive match; A4, A8 and A9 a
    // missing or misplaced word boundary (a pattern without \b accepts ".nifx", ".kf2" and ".mp3a"); A5 a rewrite
    // that allows zero characters between the slash and the dot; A7 a rewrite whose middle run crosses '\n'; A10 a
    // pattern that accepts a path with no slash; A12 a pattern anchored at the end of the text. Every row also
    // checks the match and its group against the old engine.
    [Theory]
    [InlineData(@"meshes\armor\helmet.nif", true)] // A1
    [InlineData("Textures/landscape.dds", true)] // A2
    [InlineData(@"Data\Sound\fx.WAV", true)] // A3, IgnoreCase
    [InlineData(@"\a.nifx", false)] // A4, no boundary between 'f' and 'x'
    [InlineData("/.nif", false)] // A5, ".+" needs one character between the slash and the dot
    [InlineData("//.nif", true)] // A6
    [InlineData("a/b\n.nif", false)] // A7, '.' does not cross '\n'
    [InlineData("x/y.kf2", false)] // A8, no boundary between 'f' and '2'
    [InlineData("x/y.kf-2", true)] // A8, a boundary between 'f' and '-'
    [InlineData("x/y.mp3", true)] // A9
    [InlineData("x/y.mp3a", false)] // A9, no boundary between '3' and 'a'
    [InlineData("Name - EditorId (0x0001F2A3)", false)] // A10, no slash
    [InlineData("set x to 1 ; //comment.txt", true)] // A11, an accidental acceptance of a script comment, kept
    [InlineData(@"C:\Games\file.esm.bak", true)] // A12, a boundary before the second dot
    public void Asset_shape_keeps_the_old_results(string input, bool expected)
    {
        Assert.Equal(expected, ReportFieldDomain.AssetPathShape.IsMatch(input));

        AssertAgreesWithOldEngine(input);
    }

    // The KELVIN SIGN row (U+212A) of the design: no literal, both engines must agree, whatever the answer.
    // Catches: an engine whose IgnoreCase table or word-character set differs from the old engine's on a letter
    // that case-folds to 'k' outside ASCII.
    [Fact]
    public void Asset_shape_agrees_with_the_old_engine_on_the_kelvin_sign()
    {
        AssertAgreesWithOldEngine("x/y.\u212Af");
    }

    // The \b word set past ASCII (review finding BEH-1): no literal, both engines must agree, whatever the answer.
    // The backtracking engine is expected to count U+200D and U+200C as word characters for \b, along with every
    // Unicode letter, mark, digit and connector (Inferred, its source not opened). Catches: an engine whose \b word set differs from the old engine's past ASCII (a display
    // such as "x/y.nif" plus U+200D would flip between a layer-4 hit, StringNonEmpty, and a miss, NumericAny or
    // AnyNonNaN). The underscore and space rows pin the same comparison on ASCII.
    [Theory]
    [InlineData("x/y.nif\u200D")] // ZERO WIDTH JOINER
    [InlineData("x/y.nif\u200C")] // ZERO WIDTH NON-JOINER
    [InlineData("x/y.nif\u00E9")] // LATIN SMALL LETTER E WITH ACUTE
    [InlineData("x/y.nif\u0660")] // ARABIC-INDIC DIGIT ZERO
    [InlineData("x/y.nif_")] // a connector
    [InlineData("x/y.nif ")] // a space
    public void Asset_shape_agrees_with_the_old_engine_on_non_ascii_word_boundaries(string input)
    {
        AssertAgreesWithOldEngine(input);
    }

    // The malformed large input of the design (section 2.2): "/." 50,000 times, 100,000 characters, has no
    // extension anywhere. Catches: the field back on the backtracking engine (the guard fails at once, before the
    // input exists, instead of the old pattern stalling the suite: every slash restarts ".+" over the rest of the
    // text), and a pattern that accepts a dot run as an extension.
    [Fact]
    public void Asset_shape_finds_nothing_in_a_long_text_of_slashes_and_dots()
    {
        Assert.True(ReportFieldDomain.AssetPathShape.Options.HasFlag(RegexOptions.NonBacktracking));

        var input = string.Concat(Enumerable.Repeat("/.", 50_000));
        Assert.Equal(100_000, input.Length);

        Assert.False(ReportFieldDomain.AssetPathShape.IsMatch(input));
    }

    // The same text through Evaluate: layer 4 misses, so the display falls to layer 5 (AnyNonNaN) and is accepted.
    // Catches: the list still running an inline backtracking asset regex (the guard fails at once, before the input
    // exists), and a layer 4 hit, which would apply StringNonEmpty (max 4096) and report a length violation.
    [Fact]
    public void Evaluate_accepts_a_long_display_without_a_path_shape_as_plain_text()
    {
        Assert.True(ReportFieldDomain.AssetPathShape.Options.HasFlag(RegexOptions.NonBacktracking));
        AssertListUsesTheAssetField();

        var display = string.Concat(Enumerable.Repeat("/.", 50_000));
        Assert.Equal(100_000, display.Length);

        var evaluation = ReportFieldDomain.Evaluate(ProbeReport(display), null);

        Assert.Empty(evaluation.Violations);
        Assert.Empty(evaluation.UnknownKeys);
    }

    // Row L1 of the design (section 4): a display WITH a path shape, 5,008 characters, keeps its present
    // violation. Catches: a display cap or length check that skips the path test (no violation), and a list that
    // lost the asset element or its rule (layer 5 would accept the value).
    [Fact]
    public void Evaluate_keeps_the_length_violation_of_a_long_display_with_a_path_shape()
    {
        Assert.True(ReportFieldDomain.AssetPathShape.Options.HasFlag(RegexOptions.NonBacktracking));
        AssertListUsesTheAssetField();

        // "a/b.nif " is 8 characters, so 8 + 5,000 = 5,008.
        var display = "a/b.nif " + new string('x', 5_000);
        Assert.Equal(5_008, display.Length);

        var evaluation = ReportFieldDomain.Evaluate(ProbeReport(display), null);

        var violation = Assert.Single(evaluation.Violations);
        Assert.Equal("string length 5008 exceeds max 4096", violation.Reason);
        Assert.Equal(ProbeRecordType, violation.RecordType);
        Assert.Equal(ProbeSection, violation.Section);
        Assert.Equal(ProbeKey, violation.Field);
        Assert.Equal("a/b.nif " + new string('x', 72) + "\u2026", violation.DisplayValue);
        Assert.Empty(evaluation.UnknownKeys);
    }

    private static RecordReport ProbeReport(string display)
    {
        return new RecordReport(
            ProbeRecordType,
            0x00012345,
            "ZzqqProbe",
            null,
            [
                new ReportSection(ProbeSection,
                [
                    new ReportField(ProbeKey, ReportValue.String(display))
                ])
            ]);
    }

    // The private list, read by reflection: the only way to see that production code holds the field itself.
    private static List<(Regex Pattern, ReportFieldDomain.IDomainRule Rule)> SampleShapeRules()
    {
        var field = typeof(ReportFieldDomain).GetField("SampleShapeRules", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(field);
        var rules = Assert.IsType<List<(Regex Pattern, ReportFieldDomain.IDomainRule Rule)>>(field.GetValue(null));
        Assert.Equal(5, rules.Count);
        return rules;
    }

    private static void AssertListUsesTheAssetField()
    {
        var rules = SampleShapeRules();
        Assert.Same(ReportFieldDomain.AssetPathShape, rules[3].Pattern);
        var rule = Assert.IsType<ReportFieldDomain.StringNonEmpty>(rules[3].Rule);
        Assert.Equal(4096, rule.MaxLen);
    }

    private static void AssertAgreesWithOldEngine(string input)
    {
        var oracle = new Regex(OldAssetText, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, OracleTimeout);

        Assert.Equal(oracle.IsMatch(input), ReportFieldDomain.AssetPathShape.IsMatch(input));

        var expected = oracle.Match(input);
        var actual = ReportFieldDomain.AssetPathShape.Match(input);
        Assert.Equal(expected.Success, actual.Success);
        if (expected.Success)
        {
            Assert.Equal(expected.Index, actual.Index);
            Assert.Equal(expected.Length, actual.Length);
            Assert.Equal(expected.Value, actual.Value);
            Assert.Equal(expected.Groups.Count, actual.Groups.Count);
            Assert.Equal(expected.Groups[1].Success, actual.Groups[1].Success);
            Assert.Equal(expected.Groups[1].Index, actual.Groups[1].Index);
            Assert.Equal(expected.Groups[1].Value, actual.Groups[1].Value);
        }
    }
}
