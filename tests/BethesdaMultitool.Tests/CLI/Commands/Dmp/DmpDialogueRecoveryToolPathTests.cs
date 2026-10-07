using BethesdaMultitool.CLI.Commands.Dmp;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Dmp;

/// <summary>
///     Pins the tool identity <c>dmp dialogue-recovery</c> records in its corpus manifest (Phase F P76, IL3000).
///     <para>
///         <c>Assembly.Location</c> is an empty string inside the single-file CLI, so the command used to throw while
///         hashing the tool before reading any capture. The replacement chooses between two files: the application
///         assembly when it sits on disk beside the host, else the host executable, which in a single-file publish is
///         the bundle that carries the assembly. The layout overload takes the base directory, the assembly file name
///         and the process path, so both branches, and the failure when neither file has a path, run here on
///         synthetic layouts. The in-process case pins that the running test host still names the very file
///         <c>Assembly.Location</c> names. Only the published exe can show that <c>Environment.ProcessPath</c> is the
///         bundle there; the main-session published smoke covers that.
///     </para>
/// </summary>
public sealed class DmpDialogueRecoveryToolPathTests : IDisposable
{
    private const string AssemblyFileName = "BethesdaMultitool.dll";
    private const string HostFileName = "BethesdaMultitool.exe";

    // Placeholder file content: only existence matters to the layout overload.
    private static readonly byte[] PlaceholderBytes = [0x4D, 0x5A];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-tool-path-").FullName;

    /// <summary>Deletes the synthetic layouts.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; a leaked temp directory is harmless.
        }
    }

    [Fact]
    public void ToolAssemblyPath_IsTheLoadedAssemblyWhenItIsOnDisk()
    {
        var expected = typeof(DmpDialogueRecoveryCommand).Assembly.Location;
        Assert.False(string.IsNullOrEmpty(expected), "The test host must load the app assembly from disk.");

        var actual = DmpDialogueRecoveryCommand.ResolveToolAssemblyPath();

        Assert.Equal(Path.GetFullPath(expected), Path.GetFullPath(actual), StringComparer.OrdinalIgnoreCase);
        Assert.True(File.Exists(actual));
    }

    [Fact]
    public void LayoutWithTheAssemblyOnDisk_NamesTheAssemblyNotTheHost()
    {
        var assembly = Path.Combine(_root, AssemblyFileName);
        var host = Path.Combine(_root, HostFileName);
        File.WriteAllBytes(assembly, PlaceholderBytes);
        File.WriteAllBytes(host, PlaceholderBytes);

        Assert.Equal(assembly, DmpDialogueRecoveryCommand.ResolveToolAssemblyPath(_root, AssemblyFileName, host));
    }

    [Fact]
    public void SingleFileLayout_NamesTheHostExecutable()
    {
        // A single-file publish carries the assembly inside the host, so no .dll sits beside it.
        var host = Path.Combine(_root, HostFileName);
        File.WriteAllBytes(host, PlaceholderBytes);
        Assert.False(File.Exists(Path.Combine(_root, AssemblyFileName)));

        Assert.Equal(host, DmpDialogueRecoveryCommand.ResolveToolAssemblyPath(_root, AssemblyFileName, host));
    }

    [Fact]
    public void LayoutWithNeitherPath_Throws()
    {
        Assert.Throws<InvalidOperationException>(
            () => DmpDialogueRecoveryCommand.ResolveToolAssemblyPath(_root, AssemblyFileName, null));
    }
}
