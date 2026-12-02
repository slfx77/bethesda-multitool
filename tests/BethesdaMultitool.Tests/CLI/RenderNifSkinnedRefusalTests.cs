using BethesdaMultitool.CLI.Rendering.Nif;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using Spectre.Console;
using Xunit;
using S = BethesdaMultitool.Tests.Helpers.SyntheticOblivionXboxPackedNif;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>render &lt;path&gt;</c> on the Oblivion Xbox 360 final's form (OB-X360-PACKED-NIF): a file whose header lists
///     NiSkinInstance beside the packed type is refused by name and writes no PNG, as the Assets route, Model Tools and
///     <c>export nif</c> refuse it, rather than drawing its static shapes without the skinned ones. Both routes run on
///     the CPU renderer (<c>--cpu</c>), so no device is created.
/// </summary>
/// <remarks>
///     Near miss for each: without the refusal the skinned file's L1 shape is drawn and skinned.png is written (any
///     projection wider than 0.001 gives a sprite). Control: the same file without NiSkinInstance in its table writes
///     plain.png. The console is recorded, so the class runs in the collection that owns the process-wide console.
/// </remarks>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class RenderNifSkinnedRefusalTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-ob-x360-render-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>One file: an <c>Error:</c> line naming the file and the sentence, and no PNG.</summary>
    [Fact]
    public async Task OneFile_IsRefusedByName_AndWritesNoPng()
    {
        var skinned = Write("one", "skinned.nif", S.Build(listSkinInstance: true));
        var plain = Write("one", "plain.nif", S.Build());

        var refused = await RecordedAsync(Settings(skinned, "one-skinned"),
            static (settings, token) => RenderNifProcessor.RunLocalFileAsync(settings, token));
        var drawn = await RecordedAsync(Settings(plain, "one-plain"),
            static (settings, token) => RenderNifProcessor.RunLocalFileAsync(settings, token));

        Assert.Contains("Error: skinned.nif: " + NifLittleEndianPackedGeometry.SkinnedRefusal, refused.Output,
            StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(refused.OutputDir));
        Assert.DoesNotContain(NifLittleEndianPackedGeometry.SkinnedRefusal, drawn.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(drawn.OutputDir, "plain.png")));
    }

    /// <summary>A folder: a <c>Skipped:</c> line naming the file and the sentence; only plain.png is written.</summary>
    [Fact]
    public async Task Folder_SkipsTheSkinnedFileByName()
    {
        var skinned = Write("folder", "skinned.nif", S.Build(listSkinInstance: true));
        _ = Write("folder", "plain.nif", S.Build());

        var batch = await RecordedAsync(Settings(Path.GetDirectoryName(skinned)!, "folder-out"),
            static (settings, token) => RenderNifProcessor.RunLocalDirectoryAsync(settings, token));

        Assert.Contains("Skipped: " + skinned + ": " + NifLittleEndianPackedGeometry.SkinnedRefusal, batch.Output,
            StringComparison.Ordinal);
        Assert.Equal(["plain.png"],
            Directory.GetFiles(batch.OutputDir, "*.png").Select(static f => Path.GetFileName(f)));
    }

    private string Write(string folder, string name, byte[] bytes)
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, folder)).FullName, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private NifRenderSettings Settings(string path, string output) => new()
    {
        Path = path,
        OutputDir = Path.Combine(_root, output),
        Render = new RenderParams(1f, 16, 64),
        FixedSize = 64,
        ForceCpu = true
    };

    /// <summary>Runs one route with Spectre's console recorded (no line wraps at 4096), then restores it.</summary>
    private static async Task<(string Output, string OutputDir)> RecordedAsync(NifRenderSettings settings,
        Func<NifRenderSettings, CancellationToken, Task> run)
    {
        await using var writer = new StringWriter();
        var recording = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No
        });
        recording.Profile.Width = 4096;
        var previous = AnsiConsole.Console;
        AnsiConsole.Console = recording;
        try
        {
            await run(settings, TestContext.Current.CancellationToken);
        }
        finally
        {
            AnsiConsole.Console = previous;
        }

        return (writer.ToString(), settings.OutputDir);
    }
}
