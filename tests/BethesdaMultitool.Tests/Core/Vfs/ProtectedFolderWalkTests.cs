using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>
///     Opening a folder that holds a subfolder the user may not list (Documents and its "My Music" junction, found
///     December 21): the walk leaves that subfolder out and keeps every other file. A chosen folder that itself may not
///     be listed is still refused, never shown as empty. The refusal is a real access rule on a temporary folder.
/// </summary>
public sealed class ProtectedFolderWalkTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bmt-protected-" + Guid.NewGuid().ToString("N"));

    public ProtectedFolderWalkTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Open", "Deep"));
        Directory.CreateDirectory(Path.Combine(_root, "Locked"));
        File.WriteAllText(Path.Combine(_root, "a.txt"), "a");
        File.WriteAllText(Path.Combine(_root, "Open", "Deep", "b.txt"), "b");
        File.WriteAllText(Path.Combine(_root, "Locked", "c.txt"), "c");
        File.SetAttributes(Path.Combine(_root, "a.txt"), FileAttributes.Hidden);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    [SupportedOSPlatform("windows")]
    public void AProtectedSubfolderIsLeftOutAndTheRestIsKept()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The refusal is a Windows access rule.");
        var locked = Path.Combine(_root, "Locked");
        WhileListingIsDenied(locked, () =>
        {
            // The control: the plain walk ends here, as the opened folder did.
            Assert.Throws<UnauthorizedAccessException>(() =>
                Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Count());
            using var files = new LooseFileSystem(_root);
            Assert.Equal(["a.txt", @"Open\Deep\b.txt"],
                files.EnumerateFiles().Select(static entry => entry.Path).Order(StringComparer.OrdinalIgnoreCase));
        });

        using var readable = new LooseFileSystem(_root);
        Assert.Equal(3, readable.EnumerateFiles().Count());
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void AChosenFolderThatMayNotBeListedIsRefusedNotEmpty()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The refusal is a Windows access rule.");
        var locked = Path.Combine(_root, "Locked");
        WhileListingIsDenied(locked, () =>
            Assert.Throws<UnauthorizedAccessException>(() => HostPath.EnumerateTree(locked, "*").Count()));
    }

    [SupportedOSPlatform("windows")]
    private static void WhileListingIsDenied(string folder, Action check)
    {
        var directory = new DirectoryInfo(folder);
        var rule = new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = directory.GetAccessControl();
        security.AddAccessRule(rule);
        directory.SetAccessControl(security);
        try
        {
            check();
        }
        finally
        {
            security.RemoveAccessRule(rule);
            directory.SetAccessControl(security);
        }
    }
}
