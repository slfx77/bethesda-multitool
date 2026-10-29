using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     MW-K8 rule R6 through the model reader: a 4.0.0.2 file's NiTextKeyExtraData becomes one
///     <see cref="NifModelTes3TextKeys.Kind" /> row with every note's verdict and the frames, and an order problem the
///     engine warns about becomes an Information diagnostic quoting its text. The block's coverage stays NativeOnly.
/// </summary>
public sealed class NifModelTes3TextKeysTests
{
    /// <summary>
    ///     Idle: Start 0, Idle: Stop 1, Idle: Loop Stop 0.2, Idle: Loop Start 0.5 give four group keys, frames
    ///     [0, 15, 8, 3] and one Loop Stop before Loop Start diagnostic. Near miss: Start 1 and Stop 0 raise the
    ///     Stop-before-Start text (and the loop one, as the defaults copy the slots).
    /// </summary>
    [Fact]
    public void TextKeysBecomeARowAndOrderDiagnostics()
    {
        var document = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            TextKeys = [(0f, "Idle: Start"), (1f, "Idle: Stop"), (0.2f, "Idle: Loop Stop"), (0.5f, "Idle: Loop Start")]
        })).Document;
        var row = JsonNode.Parse(Assert.Single(Rows(document, NifModelTes3TextKeys.Kind)).PayloadJson)!.AsObject();
        Assert.Equal(4, row["keyCount"]!.GetValue<int>());
        Assert.Equal(4, row["counts"]!["groupKeys"]!.GetValue<int>());
        Assert.True(row["consumedExactly"]!.GetValue<bool>());
        var idle = Assert.Single(row["groups"]!.AsArray())!;
        Assert.Equal("Idle", idle["name"]!.GetValue<string>());
        Assert.Equal([0, 15, 8, 3], idle["frames"]!.AsArray().Select(frame => frame!.GetValue<int>()).ToArray());
        var order = Assert.Single(document.Diagnostics, diagnostic => diagnostic.Code == NifModelTes3TextKeys.OrderDiagnostic);
        Assert.Equal(SceneDiagnosticSeverity.Information, order.Severity);
        Assert.Contains("Loop Stop frame is before Loop Start frame", DiagnosticText(order), StringComparison.Ordinal);

        var reversed = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            TextKeys = [(1f, "Idle: Start"), (0f, "Idle: Stop")]
        })).Document;
        Assert.Contains(reversed.Diagnostics, diagnostic => diagnostic.Code == NifModelTes3TextKeys.OrderDiagnostic &&
                                                            DiagnosticText(diagnostic).Contains(
                                                                "Idle: Stop frame is before Start frame",
                                                                StringComparison.Ordinal));
    }

    /// <summary>
    ///     A bad note is typed as such in the row and reported once per block. Control: the fixture without text keys has
    ///     no row and no text-key diagnostic.
    /// </summary>
    [Fact]
    public void BadNotesAreReportedAndNoKeysMeanNoRow()
    {
        var document = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            TextKeys = [(0f, "Talk: Start"), (0f, "Idle: Start\nSound: AM_dart")]
        })).Document;
        var row = JsonNode.Parse(Assert.Single(Rows(document, NifModelTes3TextKeys.Kind)).PayloadJson)!.AsObject();
        Assert.Equal(1, row["counts"]!["badNotes"]!.GetValue<int>());
        Assert.Equal(1, row["counts"]!["sounds"]!.GetValue<int>());
        Assert.Equal(3, row["noteCount"]!.GetValue<int>());
        Assert.Equal("BadNote", row["notes"]![0]!["kind"]!.GetValue<string>());
        Assert.Single(document.Diagnostics, diagnostic => diagnostic.Code == NifModelTes3TextKeys.BadNoteDiagnostic);

        var plain = Read(NifK8MorrowindFixtures.Scene()).Document;
        Assert.Empty(Rows(plain, NifModelTes3TextKeys.Kind));
        Assert.DoesNotContain(plain.Diagnostics, diagnostic => diagnostic.Code is NifModelTes3TextKeys.OrderDiagnostic
            or NifModelTes3TextKeys.BadNoteDiagnostic);
    }

    /// <summary>
    ///     Every note is kept: 65 notes stay one row holding all 65 (near miss: a row cut at the 64 inline elements
    ///     holds 64, as 77 retail blocks would), and 1,025 notes split into two rows of the same block, part 0 with
    ///     1,024 notes, the groups and the warnings, part 1 with the last note from firstNote 1,024 and the same counts.
    /// </summary>
    [Fact]
    public void EveryNoteIsKeptAndLargeBlocksSplit()
    {
        var small = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            TextKeys = Keys(65)
        })).Document;
        var row = JsonNode.Parse(Assert.Single(Rows(small, NifModelTes3TextKeys.Kind)).PayloadJson)!.AsObject();
        Assert.Equal(65, row["noteCount"]!.GetValue<int>());
        Assert.Equal(65, row["notes"]!.AsArray().Count);
        Assert.Equal(64, row["notes"]![64]!["key"]!.GetValue<int>());
        Assert.Equal(1, row["partCount"]!.GetValue<int>());

        var large = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            TextKeys = Keys(1025)
        })).Document;
        var parts = Rows(large, NifModelTes3TextKeys.Kind)
            .Select(state => JsonNode.Parse(state.PayloadJson)!.AsObject())
            .OrderBy(part => part["part"]!.GetValue<int>())
            .ToArray();
        Assert.Equal(2, parts.Length);
        Assert.All(parts, part => Assert.Equal(2, part["partCount"]!.GetValue<int>()));
        Assert.All(parts, part => Assert.Equal(1025, part["noteCount"]!.GetValue<int>()));
        Assert.All(parts, part => Assert.Equal(1025, part["counts"]!["groupKeys"]!.GetValue<int>()));
        Assert.Equal(0, parts[0]["firstNote"]!.GetValue<int>());
        Assert.Equal(1024, parts[0]["notes"]!.AsArray().Count);
        Assert.Single(parts[0]["groups"]!.AsArray());
        Assert.NotNull(parts[0]["warnings"]);
        Assert.Equal(1024, parts[1]["firstNote"]!.GetValue<int>());
        Assert.Equal(1024, Assert.Single(parts[1]["notes"]!.AsArray())!["key"]!.GetValue<int>());
        Assert.Null(parts[1]["groups"]);
        Assert.Null(parts[1]["warnings"]);
    }

    /// <summary>The model admits the exact expanded-note limit across blocks and refuses one extra note.</summary>
    [Fact]
    public void NoteBudgetIsSharedAcrossBlocksAndKeepsEveryAdmittedNote()
    {
        var half = NifModelTes3TextKeys.MaximumExpandedNotes / 2;
        var first = string.Concat(Enumerable.Repeat("x\n", half));
        var second = string.Concat(Enumerable.Repeat("y\n", half));
        var document = Read(TextKeyScene(first, second)).Document;
        var parts = Rows(document, NifModelTes3TextKeys.Kind)
            .Select(row => JsonNode.Parse(row.PayloadJson)!.AsObject()).ToArray();
        Assert.Equal(64, parts.Length);
        Assert.Equal(NifModelTes3TextKeys.MaximumExpandedNotes,
            parts.Sum(part => part["notes"]!.AsArray().Count));
        Assert.Equal(2, parts.Select(part => part["block"]!.GetValue<int>()).Distinct().Count());
        Assert.All(parts, part =>
        {
            Assert.Equal(half, part["noteCount"]!.GetValue<int>());
            Assert.Equal(half, part["counts"]!["badNotes"]!.GetValue<int>());
            Assert.Equal(32, part["partCount"]!.GetValue<int>());
        });
        Assert.Equal("x", parts[0]["notes"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("y", parts[^1]["notes"]![1023]!["text"]!.GetValue<string>());

        var exception = Assert.Throws<NotSupportedException>(() => Read(TextKeyScene(first, second + "z")));
        Assert.Contains("65536 expanded notes", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Retained-text admission spans blocks; long diagnostic quotes disclose their length without expanding.</summary>
    [Fact]
    public void TextBudgetIsSharedAndDiagnosticQuotesAreBounded()
    {
        var half = NifModelTes3TextKeys.MaximumRetainedTextCharacters / 2;
        var first = new string('x', half);
        var second = new string('y', half);
        var document = Read(TextKeyScene(first, second)).Document;
        var rows = Rows(document, NifModelTes3TextKeys.Kind);
        Assert.Equal(2, rows.Count);
        foreach (var row in rows)
        {
            var note = Assert.Single(JsonNode.Parse(row.PayloadJson)!["notes"]!.AsArray())!;
            Assert.Equal(half, note["textLength"]!.GetValue<int>());
            Assert.Equal(256, note["text"]!.GetValue<string>().Length);
        }

        var diagnostics = document.Diagnostics.Where(diagnostic =>
            diagnostic.Code == NifModelTes3TextKeys.BadNoteDiagnostic).ToArray();
        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, diagnostic =>
        {
            var text = DiagnosticText(diagnostic);
            Assert.Contains("note text truncated; original length 524288", text, StringComparison.Ordinal);
            Assert.True(text.Length < 1024, $"Diagnostic grew to {text.Length} characters.");
        });

        var exception = Assert.Throws<NotSupportedException>(() => Read(TextKeyScene(first, second + "z")));
        Assert.Contains("1048576 retained text characters", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Two or more original-layout text-key blocks on separate child nodes, using the established fixture writer.</summary>
    private static byte[] TextKeyScene(params string[] labels)
    {
        var stream = new NifK8Stream();
        var root = stream.Reserve();
        var children = new List<int>();
        foreach (var label in labels)
        {
            var keys = stream.Add("NiTextKeyExtraData", writer =>
                NifK8MorrowindFixtures.TextKeyExtraData(writer, [(0f, label)]));
            children.Add(stream.Add("NiNode", writer =>
                NifK8MorrowindFixtures.Node(writer, "Text key owner", [], [], extraData: keys)));
        }

        stream.Set(root, "NiNode", writer => NifK8MorrowindFixtures.Node(writer, "Root", children.ToArray(), []));
        return stream.Build(root);
    }

    private static (float Time, string Text)[] Keys(int count) =>
        Enumerable.Range(0, count).Select(static index => (index / 15f, "Idle: Start")).ToArray();
}
