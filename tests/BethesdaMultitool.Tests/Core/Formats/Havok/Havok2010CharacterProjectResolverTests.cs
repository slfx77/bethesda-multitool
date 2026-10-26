// SPDX-License-Identifier: 0BSD
using System.Security.Cryptography;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Formats.Havok.Havok2010ProjectFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Authored source selection, path confinement, ambiguity and retained ownership without a renderer.</summary>
public sealed class Havok2010CharacterProjectResolverTests : IDisposable
{
    private const string ProjectPath = "meshes/actors/character/authored.hkx";
    private const string CharacterPath = "meshes/actors/character/Characters/authored.hkx";
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "bmt-hkx-project-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ResolvesOnlyAuthoredCharacterAndRetainsExactReadOwners()
    {
        var project = Fixture.Project();
        var character = Fixture.Character();
        await WriteSourcesAsync(project, character);
        using var selection = Open();
        var resolved = Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath, TestContext.Current.CancellationToken);
        Assert.Equal(CharacterPath, resolved.CharacterPath);
        Assert.Equal("meshes/actors/character/Character Assets/skeleton.hkx", resolved.RigPath);
        Assert.Equal("meshes/actors/character/Behaviors/master.hkx", resolved.BehaviorPath);
        Assert.Equal("meshes/actors/character/Animations/male/Idle.hkx",
            resolved.ResolveAnimationPath(@"Animations\female\IDLE.HKX"));
        Assert.Equal(new[] { 0, 1 }, resolved.Animations.Select(animation => animation.Index));
        Assert.Equal(new[] { project.Bytes, character.Bytes }.Select(bytes => Convert.ToHexStringLower(SHA256.HashData(bytes))),
            resolved.SourceReceipts.Select(receipt => receipt.PayloadSha256));
        Assert.All(resolved.SourceReceipts, receipt =>
        {
            Assert.Equal(selection.Plan.Identity, receipt.PlanIdentity);
            Assert.Equal(Path.Combine(_directory, receipt.RequestedPath.Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar)), receipt.Selected!.SourcePath, ignoreCase: true);
            Assert.False(receipt.EnginePriorityVerified);
            Assert.Equal("read", Assert.Single(receipt.Attempts).Status);
        });
        Assert.Equal(2, selection.Sequence); // Rig, graph and clips were deliberately not read or played.
        Assert.NotNull(selection.Read(ProjectPath).Value); // Resolver borrowed, rather than disposed, the selection.
        project.Bytes.AsSpan().Fill(0);
        Assert.Equal((byte)0x57, resolved.ProjectFile.SourceBytes[0]);
        Assert.Throws<InvalidDataException>(() => resolved.ResolveAnimationPath(@"Animations\missing.hkx"));
    }

    [Fact]
    public async Task ResolvesAuthoredAlternateFilenamesWithoutChoosingAnIdle()
    {
        await WriteSourcesAsync(Fixture.Project(), Fixture.Character(filenames: [@"Custom\one.hkx", @"Custom\two.hkx"]));
        using var selection = Open();
        var resolved = Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath, TestContext.Current.CancellationToken);
        Assert.Equal("meshes/actors/character/Custom/one.hkx", resolved.ResolveAnimationPath(@"Graph\Idle.hkx"));
    }

    [Theory]
    [InlineData("../../../outside.hkx")]
    [InlineData("C:\\outside.hkx")]
    [InlineData("\\\\server\\share.hkx")]
    [InlineData("/absolute.hkx")]
    [InlineData("Characters//empty.hkx")]
    [InlineData("Characters/./dot.hkx")]
    [InlineData("Characters/trailing.\\asset.hkx")]
    public async Task RejectsEscapingOrAmbiguousAuthoredPathsBeforeSecondRead(string path)
    {
        await WriteSourcesAsync(Fixture.Project(path), Fixture.Character());
        using var selection = Open();
        Assert.Throws<InvalidDataException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, selection.Sequence);
    }

    [Fact]
    public async Task RejectsMultipleAuthoredCharactersInsteadOfTakingTheFirst()
    {
        await WriteSourcesAsync(Fixture.Project(@"Characters\authored.hkx", @"Characters\second.hkx"), Fixture.Character());
        using var selection = Open();
        Assert.Throws<InvalidDataException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, selection.Sequence);
    }

    [Fact]
    public async Task RetainsAuthoredSharedParentReferencesWithinTheMeshRoot()
    {
        await WriteSourcesAsync(Fixture.Project(), Fixture.Character(names: [@"..\SharedKillMoves\Pair.hkx"]));
        using var selection = Open();
        var resolved = Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath, TestContext.Current.CancellationToken);
        Assert.Equal("meshes/actors/SharedKillMoves/Pair.hkx", resolved.ResolveAnimationPath(@"..\SharedKillMoves\Pair.hkx"));
        Assert.Equal(@"..\SharedKillMoves\Pair.hkx", Assert.Single(resolved.Animations).BindingName);
    }

    [Fact]
    public async Task RejectsWrongTypedStringRelationshipInsteadOfScanningForAnotherObject()
    {
        var project = Fixture.Project();
        Fixture.Put(project.Bytes, project.OwnerStringFixup + 4, 64); // A declared object, but the wrong class.
        await WriteSourcesAsync(project, Fixture.Character());
        using var selection = Open();
        Assert.Throws<InvalidDataException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectsEmptyCharacterListAndDuplicateRootVariants(bool duplicateRoot)
    {
        await WriteSourcesAsync(duplicateRoot ? Fixture.DuplicateRootProject() : Fixture.EmptyProject(), Fixture.Character());
        using var selection = Open();
        Assert.Throws<InvalidDataException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, selection.Sequence);
    }

    [Fact]
    public async Task RefusesUnqualifiedProjectPathOverrides()
    {
        await WriteSourcesAsync(Fixture.ProjectWithPathOverride(), Fixture.Character());
        using var selection = Open();
        Assert.Throws<NotSupportedException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RejectsAmbiguousClipBindingWithoutAFileSearch()
    {
        await WriteSourcesAsync(Fixture.Project(), Fixture.Character(names: [@"A\idle.hkx", @"B\IDLE.HKX"]));
        using var selection = Open();
        var resolved = Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidDataException>(() => resolved.ResolveAnimationPath(@"Graph\idle.hkx"));
        Assert.Equal(2, selection.Sequence);
    }

    [Fact]
    public async Task RejectsMismatchedParallelFilenameTable()
    {
        await WriteSourcesAsync(Fixture.Project(), Fixture.Character(filenames: [@"Custom\one.hkx"]));
        using var selection = Open();
        Assert.Throws<InvalidDataException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MalformedWinningSourceDoesNotFallThroughToLowerPriorityValidBytes()
    {
        var project = Fixture.Project();
        await WriteSourcesAsync(project, Fixture.Character());
        var highPriority = Path.Combine(_directory, "override");
        await WriteAsync(highPriority, ProjectPath, [1, 2, 3]);
        using var selection = new AssetSelectionSession(AssetSourcePlan.FromPaths([highPriority, _directory]));
        Assert.Throws<InvalidDataException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            TestContext.Current.CancellationToken));
        var receipt = Assert.Single(selection.Receipts());
        Assert.Equal(Path.Combine(highPriority, ProjectPath.Replace('/', Path.DirectorySeparatorChar)),
            receipt.Selected!.SourcePath, ignoreCase: true);
        Assert.Single(receipt.Attempts);
    }

    [Fact]
    public async Task MissingAuthoredCharacterStaysMissingDespiteOtherAvailableCharacters()
    {
        await WriteSourcesAsync(Fixture.Project(@"Characters\absent.hkx"), Fixture.Character());
        using var selection = Open();
        Assert.Throws<InvalidDataException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            TestContext.Current.CancellationToken));
        Assert.Equal(AssetSelectionStatus.Missing, selection.Receipts()[1].Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnreadableWinningSourceDoesNotAcceptLowerPriorityValidBytes(bool characterSource)
    {
        var project = Fixture.Project();
        var character = Fixture.Character();
        await WriteSourcesAsync(project, character);
        var highPriority = Path.Combine(_directory, "override");
        var path = characterSource ? CharacterPath : ProjectPath;
        await WriteAsync(highPriority, path, characterSource ? character.Bytes : project.Bytes);
        var lockedPath = Path.Combine(highPriority, path.Replace('/', Path.DirectorySeparatorChar));
        using var lockedSource = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var selection = new AssetSelectionSession(AssetSourcePlan.FromPaths([highPriority, _directory]));
        Assert.Throws<InvalidDataException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            TestContext.Current.CancellationToken));
        Assert.Equal(characterSource ? 2 : 1, selection.Sequence);
        var receipt = selection.Receipts()[^1];
        Assert.Equal(AssetSelectionStatus.Selected, receipt.Status); // The generic read did fall through.
        Assert.Equal(Path.Combine(_directory, path.Replace('/', Path.DirectorySeparatorChar)),
            receipt.Selected!.SourcePath, ignoreCase: true);
        Assert.Collection(receipt.Attempts,
            attempt => Assert.Equal("read-failed:IOException", attempt.Status),
            attempt => Assert.Equal("read", attempt.Status));
    }

    [Fact]
    public void CancellationBeforeResolutionReadsNothing()
    {
        Directory.CreateDirectory(_directory);
        using var selection = Open();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => Havok2010CharacterProjectResolver.Resolve(selection, ProjectPath,
            cancellation.Token));
        Assert.Empty(selection.Receipts());
    }

    private AssetSelectionSession Open() => new(AssetSourcePlan.FromPaths([_directory]));

    private async Task WriteSourcesAsync(Fixture project, Fixture character)
    {
        await WriteAsync(_directory, ProjectPath, project.Bytes);
        await WriteAsync(_directory, CharacterPath, character.Bytes);
    }

    private static async Task WriteAsync(string root, string path, byte[] bytes)
    {
        var fullPath = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, bytes, TestContext.Current.CancellationToken);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
