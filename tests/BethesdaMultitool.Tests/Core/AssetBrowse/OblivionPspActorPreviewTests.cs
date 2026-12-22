using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>An Oblivion PSP character's preview scene, on the synthetic tree of the member model tests.</summary>
public sealed class OblivionPspActorPreviewTests
{
    private const string Crate = "Box/0001.clump";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     A head is drawn beside the body with its own textures. The two are one model here, so both bind a texture of
    ///     one name: a scene that kept one path prefix would give both the same path.
    /// </summary>
    [Fact]
    public async Task BodyAndHead_AreDrawnTogetherWithTheirOwnTextures()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        await using var source = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install));

        var body = OblivionPspActorPreviewSource.Compose(source, "A", new(Crate, null, null, null, null), Token);
        var both = OblivionPspActorPreviewSource.Compose(source, "A", new(Crate, "Body", Crate, "Head1", null), Token);

        Assert.NotEmpty(body.MeshParts);
        Assert.Equal(2 * body.MeshParts.Count, both.MeshParts.Count);
        Assert.Contains(body.MeshParts, static part => part.Submesh.DiffuseTexturePath == "psp/crate");
        Assert.DoesNotContain(body.MeshParts, static part => part.Submesh.DiffuseTexturePath == "psp/1/crate");
        Assert.Contains(both.MeshParts, static part => part.Submesh.DiffuseTexturePath == "psp/crate");
        Assert.Contains(both.MeshParts, static part => part.Submesh.DiffuseTexturePath == "psp/1/crate");
        Assert.Equal(both.MeshParts.Count, both.MeshParts.Select(static part => part.Name).Distinct().Count());
        Assert.StartsWith("head Head1, drawn where it is stored", both.SourceNotes[0], StringComparison.Ordinal);
        Assert.DoesNotContain(body.SourceNotes, static note => note.Contains("head", StringComparison.Ordinal));
    }

    /// <summary>A head the pack does not hold is said to be missing, and the body is drawn.</summary>
    [Fact]
    public async Task MissingHead_IsStated()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        await using var source = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install));

        var scene = OblivionPspActorPreviewSource.Compose(source, "A", new(Crate, null, null, "Head1", null), Token);

        Assert.NotEmpty(scene.MeshParts);
        Assert.StartsWith("drawn without its head: the part Head1", scene.SourceNotes[0], StringComparison.Ordinal);
    }

    /// <summary>A character without a body is refused with its reason, before any pack is opened.</summary>
    [Fact]
    public async Task NoBody_IsRefusedWithItsReason()
    {
        var failure = await Assert.ThrowsAsync<InvalidDataException>(() =>
            OblivionPspActorPreviewSource.LoadAsync("no such pack", "A", new(null, null, null, null, "It has no body."),
                Token));

        Assert.Equal("It has no body.", failure.Message);
    }
}
