using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>Physical traversal budgets and iterator ownership, using small temporary trees and controlled directory operations.</summary>
public sealed class LooseFileObservationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bmt-loose-observation-" + Guid.NewGuid().ToString("N"));
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public LooseFileObservationTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(11, false)]
    [InlineData(12, true)]
    public void SparsePhysicalTree_ChargesEmptyDirectoriesAndEndProbes(int steps, bool complete)
    {
        File.WriteAllText(Path.Combine(_root, "A.QRC"), "quest");
        for (var index = 0; index < 3; index++)
        {
            Directory.CreateDirectory(Path.Combine(_root, "empty" + index));
        }

        using var filesystem = new LooseFileSystem(_root);
        var budget = new LooseFileSystem.TraversalBudget(steps);
        var result = filesystem.ObserveFilesBounded(null, 8, budget, Token);
        Assert.Equal(complete, result.IsComplete);
        Assert.Equal(0, budget.Remaining);
        Assert.True(result.Entries.Count <= 1);
        if (complete)
        {
            var entry = Assert.Single(result.Entries);
            Assert.Equal("A.QRC", entry.Path);
            Assert.Equal(5, entry.Size);
            Assert.Equal(_root, entry.Source);
        }
    }

    [Fact]
    public void PrefixFilter_StillChargesUnmatchedPhysicalEntries()
    {
        File.WriteAllText(Path.Combine(_root, "A.QRC"), "quest");
        File.WriteAllText(Path.Combine(_root, "B.QBN"), "program");
        File.WriteAllText(Path.Combine(_root, "C.TXT"), "other");
        using var filesystem = new LooseFileSystem(_root);
        var limited = filesystem.ObserveFilesBounded("A.QRC", 8, new LooseFileSystem.TraversalBudget(4), Token);
        Assert.False(limited.IsComplete);
        var complete = filesystem.ObserveFilesBounded("A.QRC", 8, new LooseFileSystem.TraversalBudget(5), Token);
        Assert.True(complete.IsComplete);
        Assert.Equal("A.QRC", Assert.Single(complete.Entries).Path);
    }

    [Fact]
    public void ResultCap_RemainsSeparateFromTraversalBudget_AndLegacyPageBehaviorIsUnchanged()
    {
        File.WriteAllText(Path.Combine(_root, "A.QRC"), "quest");
        File.WriteAllText(Path.Combine(_root, "B.QRC"), "quest");
        using var filesystem = new LooseFileSystem(_root);
        var result = filesystem.ObserveFilesBounded(null, 1, new LooseFileSystem.TraversalBudget(20), Token);
        Assert.False(result.IsComplete);
        Assert.Single(result.Entries);
        var legacy = filesystem.EnumerateFilesBounded(null, 2);
        Assert.False(legacy.IsTruncated);
        Assert.Equal(2, legacy.Entries.Count);
    }

    [Fact]
    public void OneAllowance_IsConsumedAcrossDistinctLooseLayers()
    {
        var first = Directory.CreateDirectory(Path.Combine(_root, "first"));
        var second = Directory.CreateDirectory(Path.Combine(_root, "second"));
        File.WriteAllText(Path.Combine(first.FullName, "A.QRC"), "first");
        File.WriteAllText(Path.Combine(second.FullName, "B.QRC"), "second");
        using var firstLayer = new LooseFileSystem(first.FullName);
        using var secondLayer = new LooseFileSystem(second.FullName);
        var budget = new LooseFileSystem.TraversalBudget(3);
        Assert.True(firstLayer.ObserveFilesBounded(null, 8, budget, Token).IsComplete);
        var result = secondLayer.ObserveFilesBounded(null, 8, budget, Token);
        Assert.False(result.IsComplete);
        Assert.Empty(result.Entries);
        Assert.Equal(0, budget.Remaining);
    }

    [Fact]
    public void Exhaustion_DisposesIteratorWithoutAnotherAdvance()
    {
        var file = Path.Combine(_root, "A.QRC");
        File.WriteAllText(file, "quest");
        using var filesystem = new LooseFileSystem(_root);
        var advanced = 0;
        var disposed = false;
        IEnumerable<FileSystemInfo> Enumerate(DirectoryInfo directory)
        {
            Assert.Equal(_root, directory.FullName);
            try
            {
                for (var index = 0; index < 10; index++)
                {
                    advanced++;
                    yield return new FileInfo(file);
                }
            }
            finally
            {
                disposed = true;
            }
        }

        var result = filesystem.ObserveFilesBounded(null, 8, new LooseFileSystem.TraversalBudget(3), Enumerate, Token);
        Assert.False(result.IsComplete);
        Assert.Equal(2, advanced);
        Assert.Equal(2, result.Entries.Count);
        Assert.True(disposed);
    }

    [Fact]
    public void CancellationDuringAdvance_DisposesIteratorAndNeverDescends()
    {
        var child = Directory.CreateDirectory(Path.Combine(_root, "child"));
        using var filesystem = new LooseFileSystem(_root);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var enumeratedDirectories = new List<string>();
        var disposed = false;
        var advanced = 0;
        IEnumerable<FileSystemInfo> Enumerate(DirectoryInfo directory)
        {
            enumeratedDirectories.Add(directory.FullName);
            try
            {
                advanced++;
                cancellation.Cancel();
                yield return child;
                advanced++;
            }
            finally
            {
                disposed = true;
            }
        }

        var error = Assert.Throws<OperationCanceledException>(() => filesystem.ObserveFilesBounded(
            null, 8, new LooseFileSystem.TraversalBudget(20), Enumerate, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(_root, Assert.Single(enumeratedDirectories));
        Assert.Equal(1, advanced);
        Assert.True(disposed);
    }

    [Fact]
    public void ZeroBudgetAndPreCancellation_DoNotOpenDirectoryIterators()
    {
        using var filesystem = new LooseFileSystem(_root);
        IEnumerable<FileSystemInfo> Forbidden(DirectoryInfo _) => throw new InvalidOperationException("Directory was opened.");
        var result = filesystem.ObserveFilesBounded(null, 8, new LooseFileSystem.TraversalBudget(0), Forbidden, Token);
        Assert.False(result.IsComplete);
        Assert.Empty(result.Entries);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => filesystem.ObserveFilesBounded(
            null, 8, new LooseFileSystem.TraversalBudget(20), Forbidden, cancellation.Token));
    }

    [Fact]
    public void ReparseDirectory_IsIncompleteEvenWhenItContainsNoFiles()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "target"));
        var link = Path.Combine(_root, "link");
        try
        {
            try
            {
                Directory.CreateSymbolicLink(link, target.FullName);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or PlatformNotSupportedException)
            {
                Assert.Skip("Symbolic-link creation is unavailable: " + error.Message);
            }
            catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == unchecked((int)0x80070522))
            {
                Assert.Skip("Windows symbolic-link privilege is unavailable (ERROR_PRIVILEGE_NOT_HELD).");
            }

            using var filesystem = new LooseFileSystem(_root);
            var result = filesystem.ObserveFilesBounded(null, 8, new LooseFileSystem.TraversalBudget(20), Token);
            Assert.False(result.IsComplete);
            Assert.Empty(result.Entries);
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }
        }
    }
}
