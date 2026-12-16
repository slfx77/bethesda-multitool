using System.Globalization;
using BethesdaMultitool.Core.Formats.VanBuren;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>Says what a marker of a Van Buren map stands for.</summary>
internal static class VanBurenWorldInspection
{
    /// <summary>The map as the viewer takes it.</summary>
    /// <param name="entry">The level's entry.</param>
    /// <param name="map">The map.</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, VanBurenWorldMapResult map)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(map);
        var document = map.Document;
        var elements = new MaterializedMarkerTargets(document.Domain, document.Layers);
        var markers = document.Layers.SelectMany(static layer => layer.Markers)
            .ToDictionary(static marker => marker.Id);
        return new WorldMapPresentation(entry, document)
        {
            Elements = elements,
            Describe = target => elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker)
                ? DescribeMarker(map, marker)
                : throw new ArgumentException("The occurrence is not a marker of this Van Buren map.", nameof(target))
        };
    }

    /// <summary>A marker's card.</summary>
    /// <param name="map">The map.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The card.</returns>
    public static MapInspectionDetails DescribeMarker(VanBurenWorldMapResult map, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(map);
        var properties = new List<KeyValuePair<string, string>>(12);
        Add(properties, "Category", VanBurenWorldLegend.Legend.Categories[marker.CategoryIndex].Label);
        if (map.Level.Map is { } file && VanBurenWorldLegend.TryDecode(marker.Id, out var family, out var index))
        {
            AddPlacement(properties, map.Level, file, family, index);
        }

        Add(properties, "Map position", Number(marker.Position.X) + ", " + Number(marker.Position.Y));
        Add(properties, "Element ID", "0x" + marker.Id.ToString("X16", CultureInfo.InvariantCulture));
        return new MapInspectionDetails(marker.Label, properties);
    }

    private static void AddPlacement(List<KeyValuePair<string, string>> properties, VanBurenWorldLevel level,
        VanBurenMapFile file, int family, int index)
    {
        switch (family)
        {
            case VanBurenWorldLegend.EntityFamily:
                var entity = file.Entities[index];
                Add(properties, "Name", level.EntityNames[index]);
                Add(properties, "Template", entity.Template);
                Add(properties, "Instance", entity.InstanceName);
                Add(properties, "Position (x, height, z)", Vector(entity.Position));
                Add(properties, "Rotation (degrees)", Vector(Degrees(entity.Rotation)));
                break;
            case VanBurenWorldLegend.EntryPointFamily:
                Add(properties, "Position (x, height, z)", Vector(file.EntryPoints[index].Position));
                Add(properties, "Stored value", file.EntryPoints[index].Value.ToString(CultureInfo.InvariantCulture));
                break;
            case VanBurenWorldLegend.NoteFamily:
                Add(properties, "Icon", file.Notes[index].Icon);
                Add(properties, "Position (x, height, z)", Vector(file.Notes[index].Position));
                Add(properties, "Stored value", file.Notes[index].Value.ToString(CultureInfo.InvariantCulture));
                break;
            case VanBurenWorldLegend.TriggerFamily:
                AddTrigger(properties, file.Triggers[index]);
                break;
            case VanBurenWorldLegend.EffectFamily:
                Add(properties, "Effects", string.Join(", ", file.Effects[index].Effects));
                Add(properties, "Position (x, height, z)", Vector(file.Effects[index].Position));
                break;
            case VanBurenWorldLegend.SoundFamily:
                Add(properties, "Sound file", file.Sounds[index].File);
                Add(properties, "Position (x, height, z)", Vector(file.Sounds[index].Position));
                break;
            case VanBurenWorldLegend.PathFamily:
                Add(properties, "Points", file.Paths[index].Points.Count.ToString(CultureInfo.InvariantCulture));
                break;
            case VanBurenWorldLegend.NavPointFamily:
                Add(properties, "Position (x, height, z)", Vector(file.NavPoints[index].Position));
                Add(properties, "Links to", string.Join(", ", file.NavPoints[index].Links
                    .Where(static link => link >= 0)
                    .Select(static link => (link + 1).ToString(CultureInfo.InvariantCulture))));
                break;
        }
    }

    private static void AddTrigger(List<KeyValuePair<string, string>> properties, VanBurenMapTrigger trigger)
    {
        Add(properties, trigger.Detail.Tag switch
        {
            "ESTR" => "Script",
            "ETTR" => "Leads to",
            _ => "Name"
        }, trigger.Detail.Name);
        Add(properties, "Kind", trigger.Kind.ToString(CultureInfo.InvariantCulture) + " (" + trigger.Detail.Tag + ")");
        Add(properties, "Corners", trigger.Points.Count.ToString(CultureInfo.InvariantCulture));
    }

    private static void Add(List<KeyValuePair<string, string>> properties, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            properties.Add(new KeyValuePair<string, string>(name, value));
        }
    }

    private static VanBurenVector3 Degrees(VanBurenVector3 radians)
    {
        return new VanBurenVector3(float.RadiansToDegrees(radians.X), float.RadiansToDegrees(radians.Y),
            float.RadiansToDegrees(radians.Z));
    }

    private static string Vector(VanBurenVector3 value)
    {
        return Number(value.X) + ", " + Number(value.Y) + ", " + Number(value.Z);
    }

    private static string Number(double value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
