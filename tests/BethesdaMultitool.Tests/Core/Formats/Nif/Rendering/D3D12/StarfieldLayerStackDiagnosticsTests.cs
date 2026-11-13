using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The Starfield layer-stack diagnostics (SF-LAYERS Part B, N7): one line and one count per material path on its
///     first sighting, the counters the Diagnostics tab lists, and the two line forms. Every test constructs its own
///     instance with a capturing write delegate: none touches the global <see cref="Logger" />, the process-wide
///     <see cref="StarfieldLayerStackDiagnostics.Viewer" /> or <see cref="ResourceRegistry.Instance" />.
/// </summary>
public sealed class StarfieldLayerStackDiagnosticsTests
{
    private const string DrawnPath = @"materials\terrain\rocks\rockcliff01.mat";
    private const string RefusedPath = @"materials\setdressing\crate01.mat";
    private const string BudgetPath = @"materials\architecture\wall02.mat";
    private const string NoDrawPath = @"materials\vehicles\hull03.mat";
    private const string NoColorPath = @"materials\architecture\trim07.mat";

    private const string DefaultsNote = "defaults: root binding Inferred (O3)";
    private const string PastCountNote = "past-count: layers 2..2 not drawn (the game's cut, Read)";
    private const string ShaderModelRefusal =
        "shader-model: Eye1Layer is not a model BMT draws through the layered merge";
    private const string BudgetRefusal = "budget: 6152 of 49152 descriptors free, 7000 of 8192 MB";
    private const string VertexRefusal =
        "uv-second-set: layer 1 samples the mesh's second UV set, which BMT does not carry yet";

    private const string NoDrawRefusal =
        "no-draw: the material resolves no color in any slot (today's skip, kept); refused first: " + VertexRefusal;

    private const string NoColorNote = "no-color: no layer names a color; drawn as its stack only";

    /// <summary>
    ///     Test 31: two records of one path and one of another give EntryCount 2 and two lines (near miss: counting
    ///     every call, EntryCount 3); a refusal gives Misses 1, Failures 1 and LastError its text, a <c>budget:</c> one
    ///     also Processed 1; a drawn stack gives Hits 1; each line holds the path and the refusal or the notes, in the
    ///     two exact forms.
    /// </summary>
    [Fact]
    public void Record_CountsOncePerMaterialAndWritesItsText()
    {
        var lines = new List<string>();
        var diagnostics = new StarfieldLayerStackDiagnostics(lines.Add);

        diagnostics.Record(DrawnPath, null, [DefaultsNote, PastCountNote], 2);
        diagnostics.Record(DrawnPath.ToUpperInvariant(), ShaderModelRefusal, [], 0);
        diagnostics.Record(RefusedPath, ShaderModelRefusal, [], 0);

        var stats = diagnostics.GetStats();
        Assert.Equal(2, stats.EntryCount);
        Assert.Equal(1, stats.Hits);
        Assert.Equal(1, stats.Misses);
        Assert.Equal(1, stats.Failures);
        Assert.Equal(0, stats.Processed);
        Assert.Equal(ShaderModelRefusal, stats.LastError);
        Assert.Equal(
            [
                "[Starfield layers] " + DrawnPath + ": drew 2 layers; " + DefaultsNote + "; " + PastCountNote,
                "[Starfield layers] " + RefusedPath + ": kept the base layer: " + ShaderModelRefusal
            ],
            lines);

        // A budget refusal is also Processed; it becomes the last refusal text.
        diagnostics.Record(BudgetPath, BudgetRefusal, [], 0);
        stats = diagnostics.GetStats();
        Assert.Equal(3, stats.EntryCount);
        Assert.Equal(2, stats.Misses);
        Assert.Equal(2, stats.Failures);
        Assert.Equal(1, stats.Processed);
        Assert.Equal(BudgetRefusal, stats.LastError);
        Assert.Equal("[Starfield layers] " + BudgetPath + ": kept the base layer: " + BudgetRefusal, lines[^1]);
    }

    /// <summary>
    ///     A <c>no-draw:</c> text that carries the refusal made first counts once as a refusal (Misses, Failures), never
    ///     Processed, and its one line holds both texts. Near miss (asserted): a line holding only the <c>no-draw:</c>
    ///     text fails the check for the refusal. A <c>no-color:</c> note (appended last to a drawn stack's notes, 11
    ///     U9) counts as a drawn stack (Hits), never a refusal. Near miss (asserted): counting the <c>no-draw:</c>
    ///     record as a drawn stack, or the <c>no-color:</c> one as a refusal, moves Hits and Misses apart from 1 and 1.
    /// </summary>
    [Fact]
    public void Record_CountsNoDrawAsARefusalAndNoColorAsADraw()
    {
        var lines = new List<string>();
        var diagnostics = new StarfieldLayerStackDiagnostics(lines.Add);

        diagnostics.Record(NoDrawPath, NoDrawRefusal, [], 0);
        diagnostics.Record(NoDrawPath, NoDrawRefusal, [], 0);
        diagnostics.Record(NoColorPath, null, [DefaultsNote, NoColorNote], 3);

        var stats = diagnostics.GetStats();
        Assert.Equal(2, stats.EntryCount);
        Assert.Equal(1, stats.Hits);
        Assert.Equal(1, stats.Misses);
        Assert.Equal(1, stats.Failures);
        Assert.Equal(0, stats.Processed);
        Assert.Equal(NoDrawRefusal, stats.LastError);
        Assert.Equal(2, lines.Count);

        var noDrawLine = lines[0];
        Assert.True(HoldsBothTexts(noDrawLine), noDrawLine);
        var noDrawOnly = "[Starfield layers] " + NoDrawPath + ": kept the base layer: " +
                         "no-draw: the material resolves no color in any slot (today's skip, kept)";
        Assert.False(HoldsBothTexts(noDrawOnly));

        Assert.Equal(
            "[Starfield layers] " + NoColorPath + ": drew 3 layers; " + DefaultsNote + "; " + NoColorNote,
            lines[1]);
        Assert.EndsWith(NoColorNote, lines[1], StringComparison.Ordinal);
    }

    /// <summary>
    ///     A drawn stack with no notes writes the line without a trailing separator; a drawn record needs its count
    ///     (2 to 5) and a refusal ignores it; an empty path or null notes throw; a later sighting of a counted path,
    ///     whatever it says, neither counts nor writes nor replaces the last refusal text.
    /// </summary>
    [Fact]
    public void Record_ValidatesItsArgumentsAndIgnoresLaterSightings()
    {
        var lines = new List<string>();
        var diagnostics = new StarfieldLayerStackDiagnostics(lines.Add);

        diagnostics.Record(DrawnPath, null, [], 4);
        Assert.Equal(["[Starfield layers] " + DrawnPath + ": drew 4 layers"], lines);

        Assert.Throws<ArgumentOutOfRangeException>(() => diagnostics.Record(RefusedPath, null, [], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => diagnostics.Record(RefusedPath, null, [], 6));
        Assert.Throws<ArgumentException>(() => diagnostics.Record("", ShaderModelRefusal, [], 0));
        Assert.Throws<ArgumentNullException>(() => diagnostics.Record(RefusedPath, ShaderModelRefusal, null!, 0));
        Assert.Throws<ArgumentNullException>(() => new StarfieldLayerStackDiagnostics(null!));

        diagnostics.Record(RefusedPath, ShaderModelRefusal, [], 0);
        diagnostics.Record(RefusedPath, BudgetRefusal, [], 0);
        diagnostics.Record(DrawnPath, BudgetRefusal, [], 0);

        var stats = diagnostics.GetStats();
        Assert.Equal(2, stats.EntryCount);
        Assert.Equal(1, stats.Hits);
        Assert.Equal(1, stats.Misses);
        Assert.Equal(0, stats.Processed);
        Assert.Equal(ShaderModelRefusal, stats.LastError);
        Assert.Equal(2, lines.Count);
    }

    /// <summary>
    ///     Many threads recording the same 64 paths count each path once and write one line per path. Near miss: a
    ///     check-then-add on a plain set counts a path twice when two threads see it at once.
    /// </summary>
    [Fact]
    public void Record_CountsEachPathOnceAcrossThreads()
    {
        var lines = new System.Collections.Concurrent.ConcurrentBag<string>();
        var diagnostics = new StarfieldLayerStackDiagnostics(lines.Add);

        Parallel.For(0, 8 * 64, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            var path = $@"materials\test\m{i % 64}.mat";
            if (i % 2 == 0)
            {
                diagnostics.Record(path, null, [DefaultsNote], 2);
            }
            else
            {
                diagnostics.Record(path, BudgetRefusal, [], 0);
            }
        });

        var stats = diagnostics.GetStats();
        Assert.Equal(64, stats.EntryCount);
        Assert.Equal(64, stats.Hits + stats.Misses);
        Assert.Equal(stats.Misses, stats.Processed);
        Assert.Equal(64, lines.Count);
    }

    /// <summary>
    ///     Registered with a registry of the test's own (never <see cref="ResourceRegistry.Instance" />) under the
    ///     world tag, the row is <c>StarfieldLayerStacks[starfield-layer-stacks]</c> and carries the instance's counters;
    ///     disposing the handle removes it. The two tags are the design's.
    /// </summary>
    [Fact]
    public void Registration_ListsTheRowUnderItsTag()
    {
        Assert.Equal("starfield-layer-stacks", StarfieldLayerStackDiagnostics.WorldInstanceTag);
        Assert.Equal("starfield-layer-stacks-viewer", StarfieldLayerStackDiagnostics.ViewerInstanceTag);

        var registry = new ResourceRegistry();
        var diagnostics = new StarfieldLayerStackDiagnostics(static _ => { });
        using (registry.Register(diagnostics, StarfieldLayerStackDiagnostics.WorldInstanceTag))
        {
            diagnostics.Record(BudgetPath, BudgetRefusal, [], 0);

            var row = Assert.Single(registry.GetSnapshot());
            Assert.Equal("StarfieldLayerStacks[starfield-layer-stacks]", row.DisplayName);
            Assert.Equal(ResourceCategory.GpuMeta, row.Category);
            Assert.Equal(1, row.Stats.EntryCount);
            Assert.Equal(1, row.Stats.Processed);
        }

        Assert.Empty(registry.GetSnapshot());
    }

    private static bool HoldsBothTexts(string line)
    {
        return line.Contains("no-draw: ", StringComparison.Ordinal) &&
               line.Contains(VertexRefusal, StringComparison.Ordinal);
    }
}
