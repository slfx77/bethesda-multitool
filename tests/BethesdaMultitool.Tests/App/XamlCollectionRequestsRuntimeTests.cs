using System.Reflection;
using System.Runtime.InteropServices;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The window's answer to WinUI's collection requests is built on .NET's own host object, which the runtime does
///     not expose. A runtime that names or lays it out differently would leave the blocking collections in place
///     without a word, so an update of .NET is checked here.
/// </summary>
public sealed class XamlCollectionRequestsRuntimeTests
{
    private const int HostSlots = 9;

    [Fact]
    public void RuntimeStillHasTheHostTheWindowBuildsOn()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "WinUI and .NET's host for it exist on Windows only.");

        var field = Type.GetType("System.Runtime.InteropServices.ReferenceTrackerHost, System.Private.CoreLib")?
            .GetField("s_globalHostServices", BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(field);
        var table = Assert.IsType<nint>(field.GetValue(null));
        Assert.NotEqual(0, table);
        for (var slot = 0; slot < HostSlots; slot++)
        {
            Assert.NotEqual(0, Marshal.ReadIntPtr(table, slot * IntPtr.Size));
        }
    }
}
