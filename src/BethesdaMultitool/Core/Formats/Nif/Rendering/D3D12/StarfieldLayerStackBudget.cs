using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The texture and descriptor budget of a Starfield layer stack (SF-LAYERS Part B, B21, N6): whether a stack may
///     acquire its upper-layer and mask entries, decided once per submesh build from the texture cache's persistent
///     descriptor use and the device's local video memory. Platform-neutral: no device and no Vortice type; the caller
///     reads both inputs (<c>GpuTextureCache12.PersistentDescriptorUse</c>, <c>TryQueryLocalVideoMemoryMb</c>).
/// </summary>
/// <remarks>
///     <para>
///         The thresholds are BMT policy, not engine values (SA-B14): the game streams its textures by its own rules,
///         which are not read. The descriptor reserve keeps every non-stack texture loadable, since the persistent
///         descriptor region throws when it is exhausted.
///     </para>
///     <para>
///         A refused stack keeps the base layer until its submesh is built again; an admitted stack is never dropped.
///     </para>
/// </remarks>
internal static class StarfieldLayerStackBudget
{
    /// <summary>The most entries one stack can acquire: four upper colors, four upper normals, four masks.</summary>
    internal const int MaxEntriesPerStack = 12;

    /// <summary>The descriptor reserve as a fraction of the capacity: free slots after the stack stay at least 1/8.</summary>
    internal const int DescriptorReserveDivisor = 8;

    /// <summary>The local memory ceiling: usage at most 80 percent of the reported budget.</summary>
    internal const int LocalMemoryPercent = 80;

    /// <summary>
    ///     B21's two tests. Descriptors: when <paramref name="persistentCapacity" /> is above 0, the free slots left
    ///     after this stack's own <paramref name="newEntries" /> are at least capacity / 8 (compared exactly, without
    ///     rounding the eighth); a capacity of 0 skips the test. Bytes: when both memory figures are known (the query
    ///     succeeded), the current usage is at most 80 percent of the budget; when either is null the test is skipped.
    ///     With both tests skipped the stack is admitted.
    /// </summary>
    /// <param name="newEntries">The stack's own entry count (upper colors, upper normals, masks with a path), 0 to 12.</param>
    /// <param name="persistentUsed">Persistent descriptor slots in use now, this stack's entries not included.</param>
    /// <param name="persistentCapacity">Persistent descriptor slots in all; 0 when the cache has no persistent region.</param>
    /// <param name="localUsageMb">The device's current local video memory usage in MB, or null when the query failed.</param>
    /// <param name="localBudgetMb">The device's local video memory budget in MB, or null when the query failed.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="newEntries" /> is outside 0 to 12.</exception>
    internal static bool Admit(int newEntries, uint persistentUsed, uint persistentCapacity, long? localUsageMb,
        long? localBudgetMb)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(newEntries);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(newEntries, MaxEntriesPerStack);

        if (persistentCapacity > 0)
        {
            var freeAfter = FreeDescriptors(persistentUsed, persistentCapacity) - newEntries;
            if (freeAfter * DescriptorReserveDivisor < persistentCapacity)
            {
                return false;
            }
        }

        if (localUsageMb is { } usage && localBudgetMb is { } budget)
        {
            if (usage * 100 > budget * LocalMemoryPercent)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     The refusal text item 15 records for a stack <see cref="Admit" /> refused (11 U10):
    ///     <c>budget: &lt;descriptors&gt;, &lt;memory&gt;</c>, where the descriptor term is
    ///     <c>{free} of {capacity} descriptors free</c> (free = the slots free now, before this stack) or
    ///     <c>descriptors not limited</c> when the capacity is 0, and the memory term is <c>{usage} of {budget} MB</c> or
    ///     <c>memory not known</c> when either figure is null. Numbers are invariant integers without group separators.
    ///     Only called for a refusal: with both tests skipped <see cref="Admit" /> admits and no text is written.
    /// </summary>
    internal static string FormatRefusal(uint persistentUsed, uint persistentCapacity, long? localUsageMb,
        long? localBudgetMb)
    {
        var descriptors = persistentCapacity > 0
            ? string.Create(CultureInfo.InvariantCulture,
                $"{FreeDescriptors(persistentUsed, persistentCapacity)} of {persistentCapacity} descriptors free")
            : "descriptors not limited";
        var memory = localUsageMb is { } usage && localBudgetMb is { } budget
            ? string.Create(CultureInfo.InvariantCulture, $"{usage} of {budget} MB")
            : "memory not known";
        return "budget: " + descriptors + ", " + memory;
    }

    /// <summary>Free persistent slots now; a use above the capacity (never expected) counts as none free.</summary>
    private static long FreeDescriptors(uint persistentUsed, uint persistentCapacity)
    {
        return persistentUsed >= persistentCapacity ? 0L : (long)persistentCapacity - persistentUsed;
    }
}
