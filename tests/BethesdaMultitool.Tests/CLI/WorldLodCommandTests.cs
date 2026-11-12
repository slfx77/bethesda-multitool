using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Tests.Core.WorldData.ObjectLod;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>world lod</c> over a temporary Data folder holding one hand-built GNRL BA2 (no BA2 writer exists for GNRL):
///     the census, the JSON, the selection at a cell center, and the refusals (an existing output, a missing .lod, a lone
///     --x).
/// </summary>
public sealed class WorldLodCommandTests
{
    /// <summary>
    ///     Registration under <c>world</c>; -w is required; every description resolves from Resources.resw (a missing
    ///     entry resolves to its own key, which this test refuses: RESW-hunks.txt must land with the command).
    /// </summary>
    [Fact]
    public void Command_IsRegisteredAndRequiresTheWorld()
    {
        var world = WorldCommand.Create();
        var lod = Assert.Single(world.Subcommands, item => item.Name == "lod");
        Assert.Empty(lod.Parse("Data --worldspace Appalachia --x -40 --y 20 --json").Errors);
        Assert.NotEmpty(lod.Parse("Data").Errors);
        var descriptions = lod.Options.Where(option => option.Name != "--help")
            .Select(option => option.Description).Append(lod.Description)
            .Concat(lod.Arguments.Select(argument => argument.Description)).ToArray();
        // Seven options (with --terrain and --radius-cells, FO76-TERRLOD 4.10), the command and the input argument.
        Assert.Equal(9, descriptions.Length);
        Assert.All(descriptions, text =>
        {
            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.DoesNotContain("Cli_WorldLod_", text, StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     The census and the selection at cell (12, 0)'s center (51,200, 2,048): L8 (0, 0) lies 18,432 units west, past
    ///     L0 (14,336), so it is selected unsplit; L8 (8, 0) holds the camera and splits, and its L4 (8, 0) is selected.
    /// </summary>
    [Fact]
    public async Task Cli_WorldLod_PrintsCensusAndSelection()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-");
        try
        {
            WriteDataFolder(directory.FullName);
            using var stdout = new StringWriter(CultureInfo.InvariantCulture);
            using var stderr = new StringWriter(CultureInfo.InvariantCulture);
            var exit = await WorldLodCommand.ExecuteAsync(directory.FullName, "TestWorld", 12, 0, true, null, stdout,
                stderr, TestContext.Current.CancellationToken);
            Assert.Equal(0, exit);
            Assert.Empty(stderr.ToString());
            using var json = JsonDocument.Parse(stdout.ToString());
            var root = json.RootElement;
            Assert.Equal(WorldLodCommand.Schema, root.GetProperty("schema").GetString());
            Assert.Equal(64, root.GetProperty("grid").GetProperty("gridCells").GetInt32());
            Assert.Equal(2, root.GetProperty("alignedBlocks").GetInt32());
            Assert.Equal(2, root.GetProperty("refused").GetArrayLength());
            // With the second archive gone, both blocks lack their parent: L4 (8, 0) (no L8 (8, 0)) and L8 (0, 0) (no
            // L16 (0, 0)), in level order.
            var orphans = root.GetProperty("orphans").EnumerateArray()
                .Select(key => (key.GetProperty("level").GetInt32(), key.GetProperty("x").GetInt32(),
                    key.GetProperty("y").GetInt32())).ToArray();
            (int, int, int)[] expectedOrphans = [(4, 8, 0), (8, 0, 0)];
            Assert.Equal(expectedOrphans, orphans);
            var instanced = root.GetProperty("instanced");
            Assert.Equal(1, instanced.GetProperty("blocks").GetInt32());
            Assert.Equal(1, instanced.GetProperty("instances").GetInt32());
            Assert.Equal(2, instanced.GetProperty("transforms").GetInt32());
            Assert.Equal(1, instanced.GetProperty("distinctMeshes").GetInt32());
            Assert.Equal(0, instanced.GetProperty("unresolvedResourceIds").GetInt32());
            Assert.Equal(0, instanced.GetProperty("hashRecheckFailures").GetInt32());
            Assert.Equal(0, instanced.GetProperty("nodeWarnings").GetInt32());
            var selection = root.GetProperty("selection");
            Assert.Equal(51_200f, selection.GetProperty("cameraX").GetSingle());
            var blocks = selection.GetProperty("blocks").EnumerateArray()
                .Select(key => (key.GetProperty("level").GetInt32(), key.GetProperty("x").GetInt32(),
                    key.GetProperty("y").GetInt32())).ToArray();
            (int, int, int)[] expected = [(8, 0, 0), (4, 8, 0)];
            Assert.Equal(expected, blocks);
            Assert.Equal(2, selection.GetProperty("byLevel").GetProperty("8").GetProperty("transforms").GetInt32());
            Assert.Equal(1, selection.GetProperty("byLevel").GetProperty("4").GetProperty("blocks").GetInt32());
            Assert.Equal(2, selection.GetProperty("totalTransforms").GetInt32());

            using var text = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory.FullName, "testworld", null, null, false, null,
                text, stderr, TestContext.Current.CancellationToken));
            Assert.Contains("Instanced blocks: 1; instances 1; transforms 2 (L8 2)", text.ToString(),
                StringComparison.Ordinal);
            Assert.DoesNotContain("Selection", text.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>An existing -o, a world with no .lod and a lone --x all exit 1; -o writes a new file once.</summary>
    [Fact]
    public async Task Cli_WorldLod_RefusesExistingOutputAndMissingLod()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-");
        try
        {
            WriteDataFolder(directory.FullName);
            var output = Path.Combine(directory.FullName, "out", "lod.json");
            using var stdout = new StringWriter(CultureInfo.InvariantCulture);
            using var stderr = new StringWriter(CultureInfo.InvariantCulture);
            var token = TestContext.Current.CancellationToken;
            Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory.FullName, "TestWorld", null, null, false, output,
                stdout, stderr, token));
            using (var written = JsonDocument.Parse(await File.ReadAllTextAsync(output, token)))
            {
                Assert.Equal(WorldLodCommand.Schema, written.RootElement.GetProperty("schema").GetString());
            }

            Assert.Equal(1, await WorldLodCommand.ExecuteAsync(directory.FullName, "TestWorld", null, null, false, output,
                stdout, stderr, token));
            Assert.Contains("Output already exists", stderr.ToString(), StringComparison.Ordinal);
            Assert.Equal(1, await WorldLodCommand.ExecuteAsync(directory.FullName, "OtherWorld", null, null, false, null,
                stdout, stderr, token));
            Assert.Contains(@"no mesh archive holds lodsettings\OtherWorld.lod", stderr.ToString(), StringComparison.Ordinal);
            Assert.Equal(1, await WorldLodCommand.ExecuteAsync(directory.FullName, "TestWorld", 3, null, false, null,
                stdout, stderr, token));
            Assert.Contains("--x and --y", stderr.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>The first archive of <see cref="ObjectLodArchiveIndexTests.WriteArchives" /> alone, as a Data folder.</summary>
    private static void WriteDataFolder(string directory)
    {
        var (first, second) = ObjectLodArchiveIndexTests.WriteArchives(directory);
        File.Delete(second);
        Assert.True(File.Exists(first));
    }
}
