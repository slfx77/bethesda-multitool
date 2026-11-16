using BethesdaMultitool.CLI.Commands.Scene;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Scene;

/// <summary>
///     The <c>scene</c> shell over a synthetic Stormhold JAR (travels-export): the lines <c>scene info</c> prints, the
///     usage and not-found exits of a wrong entry, and the three diagnostics <c>scene convert</c> prints as source
///     warnings.
/// </summary>
public sealed class TravelsSceneCommandTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-travels-shell-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     <c>scene info &lt;JAR&gt; -e travels/dungeon/2</c> prints the file, format, texture-count and dimension lines
    ///     of the worked example, and with <c>--verbose</c> the native-row count, the census and the two derived layer
    ///     lines. The exit is not asserted: with fidelity resolved the Blender writer is located on this machine's own tool
    ///     settings, and a stale saved Blender path would make a right inspection exit 1 (the exits are pinned by the next
    ///     test).
    /// </summary>
    [Fact]
    public async Task Info_PrintsTheWorkedLines()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();

        var lines = await InfoLinesAsync(install.Root, false);
        Assert.Contains("file: travels/dungeon/2", lines);
        Assert.Contains("textures: 4", lines);
        Assert.Contains("dimension: 3D (2D also available)", lines);
        Assert.Contains(lines, static line =>
            line.StartsWith("format: bmt.travels.generated | Stormhold or Dawnstar generated map: ",
                StringComparison.Ordinal) &&
            line.EndsWith("; stormhold map 2, 35 x 35 cells", StringComparison.Ordinal));

        var verbose = await InfoLinesAsync(install.Root, true);
        Assert.Contains("nativeStates: 1", verbose);
        Assert.Contains("sourceCoverage: total 1226, typed 1226, native 0, dropped 0", verbose);
        Assert.Contains("layer: scene.terrain | terrain: the floor, a derived tile | default off | 1 members | " +
                        "bmt.scene.include | exclusive ?", verbose);
        Assert.Contains("layer: scene.ceilings | ceilings: a derived tile | default on | 1 members | " +
                        "bmt.scene.include | exclusive ?", verbose);
    }

    /// <summary>
    ///     The wrong spelling <c>dungeon/2</c> is a usage error (exit 2) naming the right entry; a map past the last is
    ///     not found (exit 1), naming the first and last maps.
    /// </summary>
    [Fact]
    public async Task Info_WrongSpelling_IsAUsageError()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();

        var (spellingExit, spellingError) = await InfoErrorAsync(install.Root, "dungeon/2");
        Assert.Equal(2, spellingExit);
        Assert.Contains("Stormhold maps are named travels/dungeon/1 to travels/dungeon/37 in the scene commands, " +
                        "as in classic map export and render classic-world; 'dungeon/2' is not such a name (use -e " +
                        "travels/dungeon/2).", spellingError, StringComparison.Ordinal);
        var (pastExit, pastError) = await InfoErrorAsync(install.Root, "travels/dungeon/38");
        Assert.Equal(1, pastExit);
        Assert.Contains("The Stormhold install has no map 'travels/dungeon/38': its maps are travels/dungeon/1 to " +
                        "travels/dungeon/37.", pastError, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>scene convert &lt;JAR&gt; -e travels/dungeon/2 &lt;dir&gt;</c> exits 0 and prints the document's three
    ///     diagnostics as source warnings, in the order generated, geometry, tiles (the geometry warning opening with
    ///     the model's disclaimer), none omitted by Shared's bound, and the exit line last.
    /// </summary>
    [Fact]
    public async Task Convert_PrintsTheDiagnosticsAsSourceWarnings()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        using var text = new StringWriter();
        using var error = new StringWriter();

        var request = new SceneConvertRequest(install.Root, Path.Combine(_directory, "out"), "glb")
        {
            Entry = "travels/dungeon/2"
        };
        var exit = await SceneCommand.ExecuteConvertAsync(request, text, error, Token,
            TravelsDungeonSceneModelReaderTests.AmpleMemory());

        Assert.True(exit == 0, error.ToString());
        var lines = Lines(text.ToString());
        var generated = lines.FindIndex(static line =>
            line.StartsWith("source warning [bmt.travels.generated-map]: ", StringComparison.Ordinal));
        var geometry = lines.FindIndex(static line =>
            line.StartsWith("source warning [bmt.travels.geometry-assumed]: ", StringComparison.Ordinal));
        var floorCeiling = lines.FindIndex(static line =>
            line.StartsWith("source warning [bmt.travels.derived-floor-ceiling]: ", StringComparison.Ordinal));
        Assert.True(generated >= 0 && generated < geometry && geometry < floorCeiling,
            $"warnings at {generated}, {geometry}, {floorCeiling}");
        Assert.Contains("Floor and ceiling are DERIVED tiles, not the game's art", lines[floorCeiling],
            StringComparison.Ordinal);
        Assert.Contains("This mesh is not evidence that the game's art was polygonal", lines[geometry],
            StringComparison.Ordinal);
        Assert.DoesNotContain(lines,
            static line => line.StartsWith("source warnings omitted", StringComparison.Ordinal));
        Assert.Equal("exit code: 0", lines[^1]);
    }

    private static async Task<List<string>> InfoLinesAsync(string root, bool verbose)
    {
        using var text = new StringWriter();
        using var error = new StringWriter();
        using var binary = new MemoryStream();
        await SceneCommand.ExecuteInfoAsync(root, "travels/dungeon/2", null, false, verbose, text, binary,
            error, Token, TravelsDungeonSceneModelReaderTests.AmpleMemory());
        return Lines(text.ToString());
    }

    private static async Task<(int Exit, string Error)> InfoErrorAsync(string root, string entry)
    {
        using var error = new StringWriter();
        using var text = new StringWriter();
        using var binary = new MemoryStream();
        var exit = await SceneCommand.ExecuteInfoAsync(root, entry, null, false, false, text,
            binary, error, Token, TravelsDungeonSceneModelReaderTests.AmpleMemory());
        return (exit, error.ToString());
    }

    private static List<string> Lines(string text)
    {
        return text.Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.Length > 0)
            .ToList();
    }
}
