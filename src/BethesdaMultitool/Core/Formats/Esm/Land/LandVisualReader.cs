using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Subrecords;
using BethesdaMultitool.Core.Resources;

namespace BethesdaMultitool.Core.Formats.Esm.Land;

/// <summary>
///     Reads a plugin's LAND visual data again when a viewer asks for it, and holds the cells read last: a terrain tile
///     takes colors, normals and layers one after the other, and its neighbors' layers too.
/// </summary>
internal sealed class LandVisualReader
{
    // About five rows of the Commonwealth, some 10 MB, so that a pass over the map reads each record once.
    private const int RecentRecords = 1024;

    private readonly Lock _gate = new();
    private readonly PluginRecordSource _plugin;
    private readonly LruCache<long, LandVisualData> _recent =
        new("LandVisualRecords", ResourceCategory.CpuCache, RecentRecords);

    private LandVisualReader(PluginRecordSource plugin) => _plugin = plugin;

    /// <summary>
    ///     Drops what the scan parsed of every LAND and has it read on demand. The cells hold the same instances, so this
    ///     comes after the parse.
    /// </summary>
    internal static void Release(IReadOnlyList<ExtractedLandRecord> lands, PluginRecordSource plugin)
    {
        var reader = new LandVisualReader(plugin);
        foreach (var land in lands)
        {
            var header = land.Header;
            land.VisualData?.ReadOnDemand(() => reader.Read(header));
        }
    }

    private LandVisualData Read(DetectedMainRecord land)
    {
        lock (_gate)
        {
            if (_recent.TryGet(land.Offset, out var recent))
            {
                return recent;
            }
        }

        var data = _plugin.Read(land);
        var visual = LandSubrecordParser.Parse(data, data.Length, land.IsBigEndian, land.Offset).VisualData ??
                     throw new InvalidDataException($"LAND 0x{land.FormId:X8} no longer holds its visual data.");
        lock (_gate)
        {
            _recent.Set(land.Offset, visual);
        }

        return visual;
    }
}
