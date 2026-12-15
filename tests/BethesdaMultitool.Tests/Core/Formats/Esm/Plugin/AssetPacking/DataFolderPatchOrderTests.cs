using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>A Data folder's index serves the copy a patch archive holds, as the games do by loading the patch last.</summary>
public sealed class DataFolderPatchOrderTests : IDisposable
{
    private const string Shared = @"meshes\shared.nif";
    private const string Own = @"meshes\own.nif";
    private readonly string _root = Directory.CreateTempSubdirectory("data-folder-patch-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, true);
    }

    [Fact]
    public void Build_ServesThePatchedCopy()
    {
        Write("Game - Meshes01.bsa", (Shared, [1]), (Own, [2]));
        Write("Game - MeshesPatch.bsa", (Shared, [3]));
        using var index = new DataFolderIndex(_root, xbox360FormatHint: false);

        index.Build();

        Assert.True(index.TryResolveExact(Shared, out var patched));
        Assert.Equal([3], patched.Read());
        Assert.True(index.TryResolveExact(Own, out var kept));
        Assert.Equal([2], kept.Read());
    }

    private void Write(string fileName, params (string Path, byte[] Data)[] files)
    {
        using var writer = new BsaWriter(false, embedFileNames: false);
        foreach (var (path, data) in files)
        {
            writer.AddFile(path, data);
        }

        writer.Write(Path.Combine(_root, fileName));
    }
}
