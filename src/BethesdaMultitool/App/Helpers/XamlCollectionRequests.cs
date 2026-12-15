using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Diagnostics;
using Microsoft.UI.Xaml.Media;
using WinRT;

namespace BethesdaMultitool;

/// <summary>
///     Answers WinUI's requests for a garbage collection without stopping the window. WinUI asks for one when the
///     working set has grown by more than 50 MB over 50 redraws of its controls (<c>CCoreServices::TrackMemory</c>), and
///     .NET answers with a full blocking <see cref="GC.Collect()" />: with a game world in memory, a freeze of a third
///     of a second, again and again while the world streams in. Only that answer is replaced; .NET's own host
///     (<c>IReferenceTrackerHost</c>) keeps every other duty. Even a background collection stops the window, because
///     WinUI locks its references until the collection ends, so a request is granted at most once a minute.
/// </summary>
internal static unsafe class XamlCollectionRequests
{
    private const int HostSlots = 9;
    private const int DisconnectSlot = 3;
    private const int SetHostSlot = 6;
    private const int GetManagerSlot = 6;

    private static readonly Guid ReferenceTracker = new("11d3b13a-180e-4789-a8be-7712882893e6");

    private static readonly FullCollectionSpacing Spacing = new(
        TimeProvider.System, static () => GC.CollectionCount(GC.MaxGeneration), TimeSpan.FromMinutes(1));

    private static delegate* unmanaged[MemberFunction]<nint, uint, int> _runtimeAnswer;

    /// <summary>
    ///     Installs the answer on the window thread, once .NET has registered its host (any WinUI object does that).
    ///     Returns false, with nothing changed, on a runtime whose host is not found.
    /// </summary>
    internal static bool Install()
    {
        var table = RuntimeHostTable();
        if (table == 0)
        {
            return false;
        }

        // A sealed WinUI object of our own leads to WinUI's reference tracker manager.
        var brush = new SolidColorBrush();
        if (Marshal.QueryInterface(((IWinRTObject)brush).NativeObject.ThisPtr, in ReferenceTracker, out var tracker) < 0)
        {
            return false;
        }

        try
        {
            nint manager;
            if (((delegate* unmanaged[MemberFunction]<nint, nint*, int>)Slot(tracker, GetManagerSlot))(tracker, &manager) < 0)
            {
                return false;
            }

            try
            {
                return ((delegate* unmanaged[MemberFunction]<nint, nint, int>)Slot(manager, SetHostSlot))(
                    manager, CreateHost(table)) >= 0;
            }
            finally
            {
                Marshal.Release(manager);
            }
        }
        finally
        {
            Marshal.Release(tracker);
            GC.KeepAlive(brush);
        }
    }

    /// <summary>The function table of .NET's host, which the runtime does not expose, or zero.</summary>
    internal static nint RuntimeHostTable()
    {
        return Type.GetType("System.Runtime.InteropServices.ReferenceTrackerHost, System.Private.CoreLib")?
            .GetField("s_globalHostServices", BindingFlags.NonPublic | BindingFlags.Static)?
            .GetValue(null) is nint table
            ? table
            : 0;
    }

    /// <summary>A COM object with .NET's functions and our answer in the one slot. WinUI holds it until the process ends.</summary>
    private static nint CreateHost(nint runtimeTable)
    {
        var host = (nint*)NativeMemory.Alloc(1 + HostSlots, (nuint)sizeof(nint));
        host[0] = (nint)(host + 1);
        new ReadOnlySpan<nint>((void*)runtimeTable, HostSlots).CopyTo(new Span<nint>(host + 1, HostSlots));
        _runtimeAnswer = (delegate* unmanaged[MemberFunction]<nint, uint, int>)host[1 + DisconnectSlot];
        host[1 + DisconnectSlot] = (nint)(delegate* unmanaged[MemberFunction]<nint, uint, int>)&Answer;
        return (nint)host;
    }

    private static nint Slot(nint instance, int slot) => (*(nint**)instance)[slot];

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvMemberFunction)])]
    private static int Answer(nint host, uint options)
    {
        // Anything but the plain request comes with suspension or shutdown, where the runtime's own answer is right.
        if (options != 0)
        {
            return _runtimeAnswer(host, options);
        }

        if (Spacing.Grant())
        {
            // The collector decides whether one is due, as it does without WinUI.
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
        }

        return 0;
    }
}
