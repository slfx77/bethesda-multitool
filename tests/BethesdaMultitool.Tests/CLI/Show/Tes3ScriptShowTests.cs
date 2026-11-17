using System.Globalization;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.CLI.Show;

/// <summary>
///     `show &lt;id&gt;` on a Morrowind plugin after script ids (SCHD) exist: an id a script shares with a record no
///     Morrowind view shows keeps showing the record it showed before (the first match that is not a script, as the
///     generic renderer shows it), followed by the Morrowind renderer's "Also" line for the script. Measured cases:
///     SOUN sound_boat_creak in Morrowind.esm, SSCR ids in Tribunal.esm and Bloodmoon.esm. Each plugin goes through
///     the real loader; "before" is the same plugin with the script renamed, so every FormID is the same.
/// </summary>
public sealed class Tes3ScriptShowTests
{
    private const int WideConsole = 400;
    private const string SoundId = "sound_boat_creak";

    /// <summary>
    ///     SOUN first, then the SCPT: the SOUN's output exactly as before, then one Also line naming the script.
    ///     Near miss: the generic renderer's FirstOrDefault over the type-sorted list ("SCPT" sorts before "SOUN"),
    ///     which prints the script's panel instead.
    /// </summary>
    [Fact]
    public async Task ASoundAndAScriptOfOneIdShowTheSoundAndNameTheScript()
    {
        await AssertBeforePlusAlsoLineAsync(scriptFirst: false);
    }

    /// <summary>The same with the SCPT first in the file. Near miss: the first match in file order shown.</summary>
    [Fact]
    public async Task TheScriptFirstInTheFileChangesNothing()
    {
        await AssertBeforePlusAlsoLineAsync(scriptFirst: true);
    }

    /// <summary>An id only a script has: the script is shown. Near miss: scripts left out of `show`.</summary>
    [Fact]
    public async Task AnIdOnlyAScriptHasShowsTheScript()
    {
        var (records, resolver) = await LoadAsync(Script("lonely_script"));

        var (rendered, output) = Render(records, resolver, "lonely_script");

        Assert.True(rendered);
        Assert.Contains("SCPT lonely_script", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Also", output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Two records of one id without a script (SOUN and SSCR, neither with a Morrowind view): as before, the
    ///     first by type, no Also line. Near miss: the new path taken without a script among the matches.
    /// </summary>
    [Fact]
    public async Task TwoRecordsWithoutAScriptShowAsBefore()
    {
        var (records, resolver) = await LoadAsync(
            Sound("twin"),
            Record("SSCR", ("DATA", Z("1")), ("NAME", Z("twin"))));

        var (rendered, output) = Render(records, resolver, "twin");

        Assert.True(rendered);
        Assert.Contains("SOUN twin", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Also", output, StringComparison.Ordinal);
    }

    private static async Task AssertBeforePlusAlsoLineAsync(bool scriptFirst)
    {
        var (before, beforeResolver) = await LoadAsync(Pair(scriptFirst, "unrelated_script"));
        var (after, afterResolver) = await LoadAsync(Pair(scriptFirst, SoundId));
        var script = Nth(after, "SCPT", 0);
        var alsoLine = string.Create(CultureInfo.InvariantCulture,
            $"Also SCPT 0x{script.FormId:X8} {SoundId}: show it by its FormID.");

        var (renderedBefore, outputBefore) = Render(before, beforeResolver, SoundId);
        var (renderedAfter, outputAfter) = Render(after, afterResolver, SoundId);

        Assert.True(renderedBefore);
        Assert.True(renderedAfter);
        Assert.Contains("SOUN " + SoundId, outputBefore, StringComparison.Ordinal);
        Assert.StartsWith(outputBefore, outputAfter, StringComparison.Ordinal);
        Assert.Equal(alsoLine, outputAfter[outputBefore.Length..].Trim());
    }

    private static byte[][] Pair(bool scriptFirst, string scriptId)
    {
        return scriptFirst
            ? new[] { Script(scriptId), Sound(SoundId) }
            : new[] { Sound(SoundId), Script(scriptId) };
    }

    private static byte[] Sound(string id)
    {
        return Record("SOUN",
            ("NAME", Z(id)),
            ("FNAM", Z(@"Fx\envrn\boat_creak.wav")),
            ("DATA", new byte[] { 100, 0, 0 }));
    }

    private static (bool Rendered, string Output) Render(RecordCollection records, FormIdResolver resolver,
        string id)
    {
        var rendered = false;
        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = WideConsole;
            rendered = ShowCommand.TryRender(records, resolver, null, id, new ShowRenderContext(console));
        });
        return (rendered, output);
    }
}
