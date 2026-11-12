using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     The four color-table slots of one Fallout 4 frame as the image-space settings carry them (FO4-IMGSPACE2, L6 to
///     L8): each slot's table NAME as written in the IMGS TX00 (no "Textures\" prefix) and its WeightedAdd weight, in
///     the game's slot order. It holds names and weights only, never loaded tables, and compares by value (strings by
///     content), so the settings record that carries it stays value-compared. An empty name (null or "") is an empty
///     slot, which draws the identity table with its weight.
/// </summary>
internal readonly record struct Fallout4LutBlend(
    string? Path0,
    float Weight0,
    string? Path1,
    float Weight1,
    string? Path2,
    float Weight2,
    string? Path3,
    float Weight3)
{
    /// <summary>The slot count of the LUT pass (g18 binds t3 to t6).</summary>
    internal const int SlotCount = 4;

    /// <summary>A cell or room image space (L8): <c>(path, 1)</c> in slot 0, the other three empty with weight 0.</summary>
    internal static Fallout4LutBlend Single(string? path) => new(path, 1f, null, 0f, null, 0f, null, 0f);

    /// <summary>Slot <paramref name="slot" />'s table name as written in the TX00, or null when empty.</summary>
    internal string? PathAt(int slot) => slot switch
    {
        0 => Path0,
        1 => Path1,
        2 => Path2,
        3 => Path3,
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "A color-table blend has four slots.")
    };

    /// <summary>Slot <paramref name="slot" />'s weight, unchanged (no renormalization).</summary>
    internal float WeightAt(int slot) => slot switch
    {
        0 => Weight0,
        1 => Weight1,
        2 => Weight2,
        3 => Weight3,
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "A color-table blend has four slots.")
    };
}

/// <summary>What one resolved color-table slot binds (FO4-IMGSPACE2, section 4).</summary>
internal enum Fallout4LutStatus
{
    /// <summary>No name: the slot binds the identity table (L5).</summary>
    Empty,

    /// <summary>The named file passed the game's acceptance test (L4): the slot binds its table.</summary>
    Loaded,

    /// <summary>
    ///     No file under the name, or no library to read it: BMT binds the identity table (what the game binds is not
    ///     read, R2).
    /// </summary>
    Missing,

    /// <summary>The file fails the game's acceptance test (L4): BMT binds the identity table (R2).</summary>
    Refused
}

/// <summary>
///     One resolved slot: the full table path ("Textures\" + TX00, L7; null when empty), its weight as carried, the
///     loaded table (only when <see cref="Status" /> is Loaded), the status and, for Missing or Refused, the reason.
/// </summary>
internal readonly record struct Fallout4LutSlot(
    string? Path,
    float Weight,
    Fallout4ColorLookupTable? Table,
    Fallout4LutStatus Status,
    string? Reason)
{
    /// <summary>An empty slot with its weight.</summary>
    internal static Fallout4LutSlot Empty(float weight) => new(null, weight, null, Fallout4LutStatus.Empty, null);

    /// <summary>The table the pass binds: the slot's own when Loaded, the identity volume otherwise.</summary>
    internal Fallout4ColorLookupTable BoundTable =>
        Status == Fallout4LutStatus.Loaded && Table is not null ? Table : Fallout4ColorLookupTable.Identity;
}

/// <summary>
///     The four resolved slots the LUT pass binds and telemetry prints (FO4-IMGSPACE2, section 4): built by
///     <see cref="Fallout4LutLibrary.Resolve" />, in the blend's slot order, weights unchanged.
/// </summary>
internal sealed class Fallout4LutBinding
{
    private readonly Fallout4LutSlot[] _slots;

    internal Fallout4LutBinding(Fallout4LutSlot slot0, Fallout4LutSlot slot1, Fallout4LutSlot slot2, Fallout4LutSlot slot3)
    {
        _slots = [slot0, slot1, slot2, slot3];
    }

    /// <summary>
    ///     No table named (a null blend): slot 0 empty with weight 1, the other three empty with weight 0, so the pass
    ///     draws the identity table with weight 1.
    /// </summary>
    internal static Fallout4LutBinding Identity { get; } = new(
        Fallout4LutSlot.Empty(1f), Fallout4LutSlot.Empty(0f), Fallout4LutSlot.Empty(0f), Fallout4LutSlot.Empty(0f));

    /// <summary>Slot <paramref name="slot" />, 0 to 3.</summary>
    internal Fallout4LutSlot this[int slot] => slot is >= 0 and < Fallout4LutBlend.SlotCount
        ? _slots[slot]
        : throw new ArgumentOutOfRangeException(nameof(slot), slot, "A color-table binding has four slots.");

    /// <summary>
    ///     One line, the four slots in order, comma-separated, each <c>path@weight:status</c>: the full path or "-" when
    ///     empty, the weight with up to three decimals (invariant culture, as the weather telemetry prints weights) and
    ///     the status in lower case, e.g.
    ///     <c>Textures\Effects\LUTs\LUT_CW_ClearDAY.DDS@0.75:loaded,-@0.25:empty,-@0:empty,-@0:empty</c>.
    /// </summary>
    internal string Describe()
    {
        return string.Join(",", _slots.Select(DescribeSlot));
    }

    private static string DescribeSlot(Fallout4LutSlot slot)
    {
        var path = string.IsNullOrEmpty(slot.Path) ? "-" : slot.Path;
        var weight = slot.Weight.ToString("0.###", CultureInfo.InvariantCulture);
        var status = slot.Status switch
        {
            Fallout4LutStatus.Empty => "empty",
            Fallout4LutStatus.Loaded => "loaded",
            Fallout4LutStatus.Missing => "missing",
            Fallout4LutStatus.Refused => "refused",
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot.Status, "Unknown color-table status.")
        };
        return path + "@" + weight + ":" + status;
    }
}
