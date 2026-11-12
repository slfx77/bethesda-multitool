using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     Resolves a frame's <see cref="Fallout4LutBlend" /> into the tables the LUT pass binds (FO4-IMGSPACE2, section 4):
///     each named slot's path is <c>"Textures\" + TX00</c> (L7), read through <c>readRaw</c> and decoded by the game's
///     acceptance test (<see cref="Fallout4ColorLookupTable.TryFromDds" />, L4). Results are cached by the normalized
///     path (<see cref="NifTexturePathUtility.Normalize" />), failures included: a name is read at most once per
///     library, and a second resolve never reads again. A new data load builds a new library, so a different install,
///     load order or mod table with the same name decodes its own table object.
/// </summary>
internal sealed class Fallout4LutLibrary
{
    /// <summary>The prefix the game puts before an IMGS TX00 (0x140399C60, L7).</summary>
    internal const string TexturePrefix = "Textures\\";

    private readonly Func<string, byte[]?> _readRaw;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>
    ///     A library over <paramref name="readRaw" />, which returns a file's raw bytes by its Data-relative path (as
    ///     written, e.g. <c>Textures\Effects\LUTs\LUT_CW_ClearDAY.DDS</c>) or null when no source holds it.
    /// </summary>
    internal Fallout4LutLibrary(Func<string, byte[]?> readRaw)
    {
        ArgumentNullException.ThrowIfNull(readRaw);
        _readRaw = readRaw;
    }

    /// <summary>
    ///     The binding of <paramref name="blend" />: a null blend is <see cref="Fallout4LutBinding.Identity" /> (one
    ///     empty slot of weight 1); otherwise each slot keeps its weight, an empty name (null or "") is Empty, and a
    ///     named slot is Loaded, Missing (no file) or Refused (the file fails L4), with the reason.
    /// </summary>
    internal Fallout4LutBinding Resolve(Fallout4LutBlend? blend)
    {
        if (blend is not { } value)
        {
            return Fallout4LutBinding.Identity;
        }

        return new Fallout4LutBinding(
            ResolveSlot(value.PathAt(0), value.WeightAt(0)),
            ResolveSlot(value.PathAt(1), value.WeightAt(1)),
            ResolveSlot(value.PathAt(2), value.WeightAt(2)),
            ResolveSlot(value.PathAt(3), value.WeightAt(3)));
    }

    /// <summary>
    ///     The binding of <paramref name="blend" /> when a frame has no library: every named slot is Missing, so an
    ///     unread name never reaches the GPU; empty slots stay Empty. A null blend is the identity binding.
    /// </summary>
    internal static Fallout4LutBinding ResolveWithoutLibrary(Fallout4LutBlend? blend)
    {
        if (blend is not { } value)
        {
            return Fallout4LutBinding.Identity;
        }

        return new Fallout4LutBinding(
            MissingSlot(value.PathAt(0), value.WeightAt(0)),
            MissingSlot(value.PathAt(1), value.WeightAt(1)),
            MissingSlot(value.PathAt(2), value.WeightAt(2)),
            MissingSlot(value.PathAt(3), value.WeightAt(3)));
    }

    private static Fallout4LutSlot MissingSlot(string? name, float weight)
    {
        return string.IsNullOrEmpty(name)
            ? Fallout4LutSlot.Empty(weight)
            : new Fallout4LutSlot(TexturePrefix + name, weight, null, Fallout4LutStatus.Missing, "no color-table library");
    }

    private Fallout4LutSlot ResolveSlot(string? name, float weight)
    {
        if (string.IsNullOrEmpty(name))
        {
            return Fallout4LutSlot.Empty(weight);
        }

        var path = TexturePrefix + name;
        var key = NifTexturePathUtility.Normalize(path);
        Entry entry;
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out entry))
            {
                entry = Load(path);
                _entries.Add(key, entry);
            }
        }

        return new Fallout4LutSlot(path, weight, entry.Table, entry.Status, entry.Reason);
    }

    private Entry Load(string path)
    {
        var bytes = _readRaw(path);
        if (bytes is null)
        {
            return new Entry(null, Fallout4LutStatus.Missing, "no file");
        }

        var result = Fallout4ColorLookupTable.TryFromDds(bytes);
        return result.Table is { } table
            ? new Entry(table, Fallout4LutStatus.Loaded, null)
            : new Entry(null, Fallout4LutStatus.Refused, result.Refusal);
    }

    private readonly record struct Entry(Fallout4ColorLookupTable? Table, Fallout4LutStatus Status, string? Reason);
}
