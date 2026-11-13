using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Export;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.Nif;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Handled export and sprite prerequisite errors reach the CLI exit code without rendered output.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ExportOptionExitCodeTests : IDisposable
{
    private readonly CliExeRunner.TempDirectory _directory = CliExeRunner.CreateTempDirectory();

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    [Theory]
    [InlineData("missing")]
    [InlineData("extension")]
    [InlineData("data-root")]
    [InlineData("textures")]
    public async Task Nif_InvalidPathOptions_ExitOneWithoutOutput(string problem)
    {
        var input = Path.Combine(_directory.Path, problem == "extension" ? "mesh.txt" : "mesh.nif");
        if (problem != "missing") { File.WriteAllBytes(input, Array.Empty<byte>()); }
        var output = Path.Combine(_directory.Path, "out");
        string[] options = problem switch
        {
            "data-root" => ["--data-root", Path.Combine(_directory.Path, "absent-data")],
            "textures" => ["--textures-archive", Path.Combine(_directory.Path, "absent-textures.bsa")],
            _ => []
        };
        var expected = problem switch
        {
            "missing" => "NIF file not found:",
            "extension" => "Input is not a NIF file:",
            "data-root" => "Data root not found:",
            _ => "Texture source not found:"
        };

        var result = await Invoke(ExportNifCommand.Create(), [input, "-o", output, .. options]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(expected, result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    [Theory]
    [InlineData("export-npc", "meshes")]
    [InlineData("render-glb", "meshes")]
    [InlineData("render-sprite", "meshes")]
    [InlineData("export-npc", "extra-meshes")]
    [InlineData("render-glb", "extra-meshes")]
    [InlineData("render-sprite", "extra-meshes")]
    [InlineData("export-npc", "esm")]
    [InlineData("render-glb", "esm")]
    [InlineData("render-sprite", "esm")]
    [InlineData("export-npc", "textures")]
    [InlineData("render-glb", "textures")]
    [InlineData("render-sprite", "textures")]
    [InlineData("export-npc", "dmp")]
    [InlineData("render-glb", "dmp")]
    [InlineData("render-sprite", "dmp")]
    [InlineData("export-npc", "npc-file")]
    [InlineData("render-glb", "npc-file")]
    [InlineData("render-sprite", "npc-file")]
    [InlineData("export-npc", "dmp-equip")]
    [InlineData("render-glb", "dmp-equip")]
    [InlineData("render-sprite", "dmp-equip")]
    public async Task Npc_InvalidOptionsAndPrerequisites_ExitOneWithoutOutput(string route, string problem)
    {
        var mesh = WriteEmpty("meshes.bsa");
        var esm = CliExeRunner.WriteFalloutNvEsm(_directory, new EsmTestFileBuilder());
        var textures = WriteEmpty("textures.bsa");
        var missing = Path.Combine(_directory.Path, "absent");
        var output = Path.Combine(_directory.Path, "out");
        string[] options = problem switch
        {
            "extra-meshes" => ["--extra-meshes-archive", missing],
            "dmp" => ["--dmp", missing],
            "npc-file" => ["--npc-file", missing],
            "dmp-equip" => ["--dmp-equip"],
            _ => []
        };
        var expected = problem switch
        {
            "meshes" => "Meshes BSA not found:",
            "extra-meshes" => "Extra meshes BSA not found:",
            "esm" => "ESM file not found:",
            "textures" => "Texture source not found:",
            "dmp" => "DMP file not found:",
            "npc-file" => "NPC filter file not found:",
            _ => "--dmp-equip requires --dmp"
        };
        var command = CreateCommand(route);
        string[] mode = route == "render-glb" ? ["--glb"] : [];

        var result = await Invoke(command,
        [
            problem == "meshes" ? missing : mesh, "--esm", problem == "esm" ? missing : esm,
            "-o", output, "--textures-archive", problem == "textures" ? missing : textures,
            .. mode, .. options
        ]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(expected, result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public async Task RenderSprite_InvalidEsm_ExitsOneWithoutRenderedFiles()
    {
        var mesh = WriteMeshArchive();
        var esm = WriteEmpty("invalid.esm");
        var textures = Directory.CreateDirectory(Path.Combine(_directory.Path, "textures")).FullName;
        var output = Path.Combine(_directory.Path, "out");

        var result = await InvokeSprite(
            [mesh, "--esm", esm, "-o", output, "--textures-archive", textures, "--cpu"]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Failed to load ESM file", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Parsing meshes BSA:", result.Output, StringComparison.Ordinal);
        // The existing pipeline creates its output directory before loading the ESM.
        Assert.True(Directory.Exists(output));
        Assert.Empty(Directory.EnumerateFileSystemEntries(output));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RenderSprite_ValidEmptyPlugin_RemainsSuccessfulWithNoMatchingActors(bool selectAbsentActor)
    {
        var mesh = WriteMeshArchive();
        var esm = CliExeRunner.WriteFalloutNvEsm(_directory, new EsmTestFileBuilder());
        var textures = Directory.CreateDirectory(Path.Combine(_directory.Path, "textures")).FullName;
        var output = Path.Combine(_directory.Path, "out");
        string[] selection = selectAbsentActor ? ["--npc", "AbsentActor"] : [];

        var result = await InvokeSprite(
            [mesh, "--esm", esm, "-o", output, "--textures-archive", textures, "--cpu", .. selection]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Found 0 NPCs, 0 creatures, 0 races", result.Output, StringComparison.Ordinal);
        Assert.Contains("Parsing meshes BSA:", result.Output, StringComparison.Ordinal);
        if (selectAbsentActor)
        {
            Assert.Contains("None of the specified NPCs or creatures found in ESM", result.Output,
                StringComparison.Ordinal);
        }
        Assert.Empty(Directory.EnumerateFileSystemEntries(output));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Creature_MissingRequiredSource_ExitsOneWithoutOutput(bool missingEsm)
    {
        var mesh = missingEsm ? WriteEmpty("meshes.bsa") : Path.Combine(_directory.Path, "absent.bsa");
        var esm = Path.Combine(_directory.Path, "absent.esm");
        var output = Path.Combine(_directory.Path, "out");

        var result = await Invoke(ExportCreatureCommand.Create(), [mesh, "--esm", esm, "-o", output]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(missingEsm ? "ESM file not found:" : "Meshes BSA not found:",
            result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    public static TheoryData<string[], string> RenderGlbOptionErrors => new()
    {
        { new[] { "--size", "256" }, "--size is not supported in GLB export mode" },
        { new[] { "--wireframe" }, "--wireframe is not supported in GLB export mode" },
        { new[] { "--weapon", "--no-weapon" }, "--weapon and --no-weapon are mutually exclusive" },
        { new[] { "--compare-race-fgts" }, "--compare-race-fgts is not supported in GLB export mode" },
        { new[] { "--iso", "--side" }, "--iso, --side, and --trimetric are mutually exclusive" }
    };

    [Theory]
    [MemberData(nameof(RenderGlbOptionErrors))]
    public async Task RenderGlb_HandledOptionConflicts_ExitOneWithoutOutput(string[] options, string expected)
    {
        var output = Path.Combine(_directory.Path, "out");

        var result = await Invoke(RenderNpcCommand.Create(),
            ["unused.bsa", "--esm", "unused.esm", "-o", output, "--glb", .. options]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(expected, result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    [Theory]
    [InlineData("export-nif")]
    [InlineData("export-npc")]
    [InlineData("export-creature")]
    [InlineData("render-npc")]
    public async Task Help_RemainsSuccessfulWithoutInputsOrOutputs(string route)
    {
        var result = await Invoke(CreateCommand(route), ["--help"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory.Path));
    }

    [Theory]
    [InlineData("export-npc", false)]
    [InlineData("export-npc", true)]
    [InlineData("export-creature", false)]
    [InlineData("export-creature", true)]
    [InlineData("render-npc", false)]
    [InlineData("render-npc", true)]
    public async Task ValidEmptyPlugin_RemainsSuccessfulWithNoMatchingActors(string route, bool selectAbsentActor)
    {
        var mesh = WriteEmpty("meshes.bsa");
        var esm = CliExeRunner.WriteFalloutNvEsm(_directory, new EsmTestFileBuilder());
        var textures = WriteEmpty("textures.bsa");
        var output = Path.Combine(_directory.Path, "out");
        string[] mode = route == "render-npc" ? ["--glb"] : [];
        string[] selection = selectAbsentActor
            ? [route == "export-creature" ? "--creature" : "--npc", "AbsentActor"] : [];

        var result = await Invoke(CreateCommand(route),
            [mesh, "--esm", esm, "-o", output, "--textures-archive", textures, .. mode, .. selection]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains(route == "export-creature" ? "Scanning ESM for creature records" : "Loading ESM:",
            result.Output, StringComparison.Ordinal);
        Assert.Empty(Directory.Exists(output) ? Directory.EnumerateFileSystemEntries(output) : []);
    }

    [Fact]
    public async Task RenderGlb_ExistingThrownOptionErrorStillPropagatesToTheInvoker()
    {
        var output = Path.Combine(_directory.Path, "out");

        var error = await Assert.ThrowsAsync<ArgumentException>(() => Invoke(RenderNpcCommand.Create(),
            ["unused.bsa", "--esm", "unused.esm", "-o", output, "--glb", "--portrait"]));

        Assert.Contains("--portrait is not supported in GLB export mode", error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public void Nif_ValidPathOptionsStillResolveWithoutWritingOutput()
    {
        var input = WriteEmpty("mesh.nif");
        var output = Path.Combine(_directory.Path, "out", "mesh.glb");
        var success = NifExportPathResolver.TryResolve(new NifExportSettings
        {
            InputPath = input, OutputPath = output, DataRoots = [_directory.Path],
            TextureSourcePaths = [_directory.Path]
        }, out var resolved, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.Equal(output, resolved!.OutputPath);
        Assert.Equal(new[] { _directory.Path }, resolved.TextureSourcePaths);
        Assert.False(Directory.Exists(Path.GetDirectoryName(output)));
    }

    private static Command CreateCommand(string route) => route switch
    {
        "export-nif" => ExportNifCommand.Create(),
        "export-npc" => ExportNpcCommand.Create(),
        "export-creature" => ExportCreatureCommand.Create(),
        "render-npc" or "render-glb" or "render-sprite" => RenderNpcCommand.Create(),
        _ => throw new ArgumentOutOfRangeException(nameof(route))
    };

    private static Task<(int ExitCode, string Output)> Invoke(Command command, string[] arguments) =>
        SemanticTes3CommandInvoker.InvokeAsync(command, arguments, TestContext.Current.CancellationToken);

    private static async Task<(int ExitCode, string Output)> InvokeSprite(string[] arguments)
    {
        var previous = (FaceGenTextureMorpher.DebugExportDir, NifSpriteRenderer.DisableBilinear,
            NifSpriteRenderer.DisableBumpMapping, NifSpriteRenderer.DisableTextures,
            NifSpriteRenderer.DrawWireframeOverlay);
        try
        {
            return await Invoke(RenderNpcCommand.Create(), arguments);
        }
        finally
        {
            (FaceGenTextureMorpher.DebugExportDir, NifSpriteRenderer.DisableBilinear,
                NifSpriteRenderer.DisableBumpMapping, NifSpriteRenderer.DisableTextures,
                NifSpriteRenderer.DrawWireframeOverlay) = previous;
        }
    }

    private string WriteMeshArchive()
    {
        var path = Path.Combine(_directory.Path, "meshes.bsa");
        using var writer = BsaWriter.CreateWithAutoFlags([@"meshes\unused.txt"]);
        writer.AddFile(@"meshes\unused.txt", "Unused archive member"u8.ToArray());
        writer.Write(path);
        return path;
    }

    private string WriteEmpty(string name)
    {
        var path = Path.Combine(_directory.Path, name);
        File.WriteAllBytes(path, Array.Empty<byte>());
        return path;
    }
}
