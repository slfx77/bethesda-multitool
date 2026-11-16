using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>The script layers of one level map and the inspection facts of their markers.</summary>
/// <param name="Layers">One layer per script that loads the level and places something when it starts.</param>
/// <param name="Facts">Every script marker's inspection properties, by element identity.</param>
internal sealed record OblivionMobileWorldScriptLayerSet(
    IReadOnlyList<MapLayer> Layers,
    IReadOnlyDictionary<ulong, IReadOnlyList<KeyValuePair<string, string>>> Facts);

/// <summary>
///     The layers that show, on an Oblivion mobile level map, what each script that loads the level places when it starts
///     (<see cref="OblivionMobileLevelStart" />): actors, trigger regions and exits, pickups and the respawn point.
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers.</b> One plain checklist layer per script of the level's <c>LoadedBy</c> whose start places something,
///         in that order, after the map builder's own layers; no exclusive group (Shared would head a group "Background"
///         and offer no choice of none). A level placed by one script opens with its layer shown; a level several scripts
///         load opens with none shown (the owner's rulings of 2026-11-13 and 2026-11-15). Each layer's checkbox shows or
///         hides it; nothing is stored.
///     </para>
///     <para>
///         <b>Markers and shapes.</b> A region is a filled polygon (a complete rectangle) or one diamond per cell, with
///         a marker at its middle; a pickup stands at its cell's center; the respawn point and every actor at the engine's
///         projection of their world position (<see cref="OblivionMobileWorldFrame.FromWorld" />). No actor sprite is
///         drawn: the sprite frame and where it sits on the point are not read. Identities are family 3
///         (<see cref="OblivionMobileWorldLegend.Placement" />).
///     </para>
///     <para>
///         <b>Texts.</b> The base table (<c>lang_0.txt</c>, else <c>lang_0.dat</c>, else <c>lang.dat</c>), then the overlay
///         the script's own LOADLANG selects, else the one overlay every script that loads it selects; <c>lang.dat</c> is
///         one table looked up by record position. Each marker's facts name the tables used.
///     </para>
/// </remarks>
internal static class OblivionMobileWorldScriptLayers
{
    /// <summary>The prefix of every script layer's identity; the script's lower-case stem follows.</summary>
    public const string LayerIdPrefix = "oblivion-mobile.script-start.";

    /// <summary>The script that defines the actor templates and the item tables.</summary>
    public const string StartupScript = "startup.scr";

    /// <summary>The most script layers of one level: Shared's layer limit less the map builder's six.</summary>
    public const int MaximumScripts = MapLimits.MaximumLayers - 6;

    private const string TriggeredBy =
        "the player only: when the enter label under its footprint changes value, the game runs the old leave label " +
        "and the new enter label (stepping between cells with the same enter label runs neither); the action label " +
        "runs on the action key when the value found differs from the one before the press";

    private const string Reading =
        "BMT's walk of the script from label 1 through the labels it CALLs, in order (scripts have no jumps or " +
        "conditions); not game art";

    /// <summary>Script markers: 7-DIP dots, labeled above 1 DIP a pixel, hit before every other marker.</summary>
    public static MapMarkerStyle Style { get; } = new()
    {
        Diameter = 7,
        HitRadius = 10,
        MinimumHitRadius = 8,
        LabelMinimumScale = 1,
        HitPriority = 3
    };

    /// <summary>Builds the script layers of a level (see the type remarks).</summary>
    /// <param name="level">The level, which shows a map.</param>
    /// <param name="install">The install the scripts and text tables are read from.</param>
    /// <param name="cancellationToken">Cancels between files and between scripts.</param>
    /// <returns>The layers and their facts.</returns>
    /// <exception cref="ArgumentException">The level shows no map.</exception>
    public static OblivionMobileWorldScriptLayerSet Build(OblivionMobileWorldLevel level,
        OblivionMobileWorldInstall install, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(install);
        if (level.Map is not { } map)
        {
            throw new ArgumentException("The level shows no map: " + level.Refusal, nameof(level));
        }

        var scripts = new List<OblivionMobileScript>();
        var byName = new Dictionary<string, OblivionMobileScript>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in install.Names(OblivionMobileWorldCatalogBuilder.ScriptExtension))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (TryReadScript(install, name) is { } script && byName.TryAdd(script.Name, script))
            {
                scripts.Add(script);
            }
        }

        var texts = new TextTables(install);
        var startup = byName.GetValueOrDefault(StartupScript);
        var starts = new List<(int Ordinal, OblivionMobileLevelStart Start, TextChoice Text)>();
        for (var ordinal = 0; ordinal < level.LoadedBy.Count && ordinal <= byte.MaxValue; ordinal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (starts.Count >= MaximumScripts)
            {
                break;
            }

            if (!byName.TryGetValue(level.LoadedBy[ordinal], out var script))
            {
                continue;
            }

            var text = texts.For(script, scripts);
            var start = OblivionMobileLevelStart.Read(script, level.FileName, map.Width, map.Height, startup,
                text.Lookup);
            if (start.PlacesAnything)
            {
                starts.Add((ordinal, start, text));
            }
        }

        var layers = new List<MapLayer>(starts.Count);
        var facts = new Dictionary<ulong, IReadOnlyList<KeyValuePair<string, string>>>();
        foreach (var (ordinal, start, text) in starts)
        {
            layers.Add(Layer(ordinal, start, text.Fact, starts.Count == 1, facts));
        }

        return new OblivionMobileWorldScriptLayerSet(layers, facts);
    }

    /// <summary>
    ///     A script layer's label: short, because it is the text of the layer's checkbox. Whose reading the layer is
    ///     stands in every marker's "Reading" fact.
    /// </summary>
    /// <param name="start">The script's start.</param>
    /// <returns>The label.</returns>
    public static string LayerLabel(OblivionMobileLevelStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        return start.End switch
        {
            OblivionMobileStartEnd.Return => start.ScriptName + " at level start",
            OblivionMobileStartEnd.LoadScript => start.ScriptName + " at level start (loads " + start.EndDetail + ")",
            _ => start.ScriptName + " at level start (walk stopped)"
        };
    }

    /// <summary>One script's layer; its markers' facts go into <paramref name="facts" />.</summary>
    private static MapLayer Layer(int ordinal, OblivionMobileLevelStart start, string texts, bool visible,
        Dictionary<ulong, IReadOnlyList<KeyValuePair<string, string>>> facts)
    {
        var culture = CultureInfo.InvariantCulture;
        var shapes = new List<MapShape>();
        var markers = new List<MapMarker>();
        foreach (var region in start.Regions)
        {
            var category = region.ExitScript is null
                ? OblivionMobileWorldLegend.ScriptRegion
                : OblivionMobileWorldLegend.ScriptExit;
            var color = OblivionMobileWorldLegend.Legend.Categories[category].Color;
            var fill = new Vector4(color.X, color.Y, color.Z, 0.2f);
            if (region.Complete)
            {
                shapes.Add(new MapShape(MapShapeKind.Polygon,
                [
                    OblivionMobileWorldFrame.FromCell(region.FirstFrom, region.SecondFrom),
                    OblivionMobileWorldFrame.FromCell(region.FirstTo + 1, region.SecondFrom),
                    OblivionMobileWorldFrame.FromCell(region.FirstTo + 1, region.SecondTo + 1),
                    OblivionMobileWorldFrame.FromCell(region.FirstFrom, region.SecondTo + 1)
                ], color, fill, 1.5f));
            }
            else
            {
                foreach (var (i, j) in region.Cells)
                {
                    shapes.Add(new MapShape(MapShapeKind.Polygon, OblivionMobileWorldFrame.Diamond(i, j), color, fill,
                        1.5f));
                }
            }

            var id = OblivionMobileWorldLegend.Placement(ordinal, category, 0, region.Source.Offset);
            var center = OblivionMobileWorldFrame.FromCell(
                (region.Cells.Min(static cell => cell.I) + region.Cells.Max(static cell => cell.I) + 1) / 2.0,
                (region.Cells.Min(static cell => cell.J) + region.Cells.Max(static cell => cell.J) + 1) / 2.0);
            markers.Add(new MapMarker(id, center, RegionLabel(region), category));
            facts[id] = RegionFacts(start, region, texts);
        }

        foreach (var pickup in start.Pickups)
        {
            var id = OblivionMobileWorldLegend.Placement(ordinal, OblivionMobileWorldLegend.ScriptPickup,
                pickup.Occurrence, pickup.Source.Offset);
            markers.Add(new MapMarker(id, OblivionMobileWorldFrame.CellCenter(pickup.I, pickup.J), pickup.Gives,
                OblivionMobileWorldLegend.ScriptPickup));
            var properties = new List<KeyValuePair<string, string>>
            {
                Property("Gives", pickup.Gives),
                Property("Item row", string.Create(culture, $"{pickup.Item} of {start.ScriptName}'s kind-6 table")),
                Property("Cell (column i, row j)", string.Create(culture, $"{pickup.I}, {pickup.J}")),
                Property("Collected", string.Create(culture,
                    $"with the action key within 350 world units (the game's octagonal distance) of the cell's corner " +
                    $"({pickup.I * OblivionMobileWorldFrame.WorldUnitsPerCell}, " +
                    $"{pickup.J * OblivionMobileWorldFrame.WorldUnitsPerCell}), when a player value the game tests " +
                    $"is above 1000 (what it counts is not read yet)"))
            };
            AddCommon(properties, start, pickup.Source, texts);
            facts[id] = properties;
        }

        if (start.Respawn is { } respawn)
        {
            var id = OblivionMobileWorldLegend.Placement(ordinal, OblivionMobileWorldLegend.ScriptRespawn, 0,
                respawn.Source.Offset);
            markers.Add(new MapMarker(id, OblivionMobileWorldFrame.FromWorld(respawn.X, respawn.Y), "Respawn point",
                OblivionMobileWorldLegend.ScriptRespawn));
            var properties = new List<KeyValuePair<string, string>>
            {
                Property("World position", WorldPosition(respawn.X, respawn.Y)),
                Property("Used when", "the player dies and chooses Continue (DESPAWN of slot 0)")
            };
            AddCommon(properties, start, respawn.Source, texts);
            facts[id] = properties;
        }

        foreach (var actor in start.Actors)
        {
            var id = OblivionMobileWorldLegend.Placement(ordinal, OblivionMobileWorldLegend.ScriptActor, 0,
                actor.Spawn.Offset);
            markers.Add(new MapMarker(id, OblivionMobileWorldFrame.FromWorld(actor.X, actor.Y), ActorLabel(actor),
                OblivionMobileWorldLegend.ScriptActor));
            facts[id] = ActorFacts(start, actor, texts);
        }

        var layerId = LayerIdPrefix + Path.GetFileNameWithoutExtension(start.ScriptName).ToLowerInvariant();
        return new MapLayer(layerId, LayerLabel(start), [], shapes, visible)
        {
            Markers = markers,
            MarkerStyle = Style
        };
    }

    private static string RegionLabel(OblivionMobileStartRegion region)
    {
        if (region.ExitScript is { } exit)
        {
            return "Exit to " + exit;
        }

        return region.Enter.FirstMessage ?? string.Create(CultureInfo.InvariantCulture,
            $"Labels {region.Enter.Label}, {region.Leave.Label}, {region.Action.Label}");
    }

    private static string ActorLabel(OblivionMobileStartActor actor)
    {
        if (actor.Slot == 0)
        {
            return "Player";
        }

        if (actor.Name.Text is { } name)
        {
            return name;
        }

        return actor.SpriteSet is { } spriteSet
            ? Path.GetFileNameWithoutExtension(OblivionMobileAtlasPairing.FileNameOf(spriteSet))
            : string.Create(CultureInfo.InvariantCulture, $"Slot {actor.Slot}");
    }

    private static List<KeyValuePair<string, string>> ActorFacts(OblivionMobileLevelStart start,
        OblivionMobileStartActor actor, string texts)
    {
        var culture = CultureInfo.InvariantCulture;
        var properties = new List<KeyValuePair<string, string>>
        {
            Property("Slot", actor.Slot == 0 ? "0 (the player)" : actor.Slot.ToString(culture)),
            Property("Name", actor.Name.Kind switch
            {
                OblivionMobileOperandKind.LangId when actor.Name.Text is { } text =>
                    string.Create(culture, $"{text} (lang {actor.Name.Value})"),
                OblivionMobileOperandKind.LangId =>
                    string.Create(culture, $"lang {actor.Name.Value} (no text table in force carries it)"),
                OblivionMobileOperandKind.InlineText => actor.Name.Text + " (inline)",
                _ => "none"
            }),
            Property("Template", actor.TemplateSource switch
            {
                OblivionMobileTemplateSource.ThisScript => string.Create(culture,
                    $"{actor.Template}: sprite set {actor.SpriteSet} " +
                    $"(actor template {actor.Template} of {start.ScriptName})"),
                OblivionMobileTemplateSource.Startup => string.Create(culture,
                    $"{actor.Template}: sprite set {actor.SpriteSet} " +
                    $"(actor template {actor.Template} of {StartupScript})"),
                _ => string.Create(culture,
                    $"{actor.Template}: no script read defines actor template {actor.Template}")
            }),
            Property("World position", WorldPosition(actor.X, actor.Y))
        };
        if (actor.Slot == 0)
        {
            properties.Add(Property("Player", "slot 0 re-places the player that already exists; its name and template " +
                                              "apply only when none exists yet (a new game)"));
        }

        if (actor.Moved is { } moved)
        {
            properties.Add(Property("Moved by",
                string.Create(culture, $"{moved.Mnemonic} in label {moved.Label} at byte {moved.Offset}")));
        }

        if (actor.WalkTarget is { } target)
        {
            properties.Add(Property("Walk target at start", string.Create(culture,
                $"{target.X}, {target.Y} (cell {target.X >> 7}, {target.Y >> 7}) from {target.Source.Mnemonic} in " +
                $"label {target.Source.Label} at byte {target.Source.Offset}; the dot marks where the actor was " +
                $"placed, not where this walk ends")));
        }

        if (actor.DeathLabel is { } death)
        {
            properties.Add(Property("On death", LacksLabel(death)
                ? death.Text
                : string.Create(culture, $"{death.Label}: {death.Text}")));
        }

        properties.Add(Property("Drawn as",
            "a dot at the position; the sprite frame the game shows and how it sits on the point are not read yet"));
        AddCommon(properties, start, actor.Spawn, texts);
        return properties;
    }

    private static List<KeyValuePair<string, string>> RegionFacts(OblivionMobileLevelStart start,
        OblivionMobileStartRegion region, string texts)
    {
        var culture = CultureInfo.InvariantCulture;
        var span = (region.FirstTo - region.FirstFrom + 1) * (region.SecondTo - region.SecondFrom + 1);
        var bounds = string.Create(culture,
            $"{region.FirstFrom}, {region.SecondFrom} to {region.FirstTo}, {region.SecondTo}");
        string cells;
        if (region.Complete)
        {
            cells = region.Cells.Count == 1
                ? bounds + " (1 cell)"
                : string.Create(culture, $"{bounds} ({region.Cells.Count} cells)");
        }
        else
        {
            var list = string.Join("; ", region.Cells.Select(cell => string.Create(culture, $"{cell.I}, {cell.J}")));
            cells = string.Create(culture, $"{region.Cells.Count} of the {span} cells of {bounds}: {list}");
        }

        var properties = new List<KeyValuePair<string, string>>
        {
            Property("Cells (column i, row j)", cells),
            Property("Enter label", LabelFact(region.Enter, LabelRole.Enter)),
            Property("Leave label", LabelFact(region.Leave, LabelRole.Leave)),
            Property("Action label", LabelFact(region.Action, LabelRole.Action))
        };
        if (region.ExitScript is { } exit)
        {
            var role = "action";
            if (region.Enter.LoadsScript is not null)
            {
                role = "enter";
            }
            else if (region.Leave.LoadsScript is not null)
            {
                role = "leave";
            }

            properties.Add(Property("Exit", exit + " (from the " + role + " label)"));
        }

        properties.Add(Property("Triggered by", TriggeredBy));
        AddCommon(properties, start, region.Source, texts);
        return properties;
    }

    /// <summary>A region's label fact (enter, leave or action) with the values that run no label.</summary>
    private static string LabelFact(OblivionMobileLabelSummary summary, LabelRole role)
    {
        var culture = CultureInfo.InvariantCulture;
        var label = summary.Label;
        if (label is 0 or 255)
        {
            return "none";
        }

        if (label == 254)
        {
            return role switch
            {
                LabelRole.Enter => "254: shows Leave Area (lang 24); runs no label",
                LabelRole.Leave => "254: runs no label (the key step clears the message line)",
                _ => "none"
            };
        }

        if (role == LabelRole.Action && label >= 128)
        {
            return string.Create(culture, $"{label}: never runs (the action key only takes values 0 to 127)");
        }

        return LacksLabel(summary) ? summary.Text : string.Create(culture, $"{label}: {summary.Text}");
    }

    /// <summary>Whether a summary is the one a missing label gets.</summary>
    private static bool LacksLabel(OblivionMobileLabelSummary summary)
    {
        return summary.LoadsScript is null && summary.FirstMessage is null &&
               summary.Text == string.Create(CultureInfo.InvariantCulture,
                   $"label {summary.Label} is not in the script");
    }

    /// <summary>The facts every script marker ends with (see the type remarks).</summary>
    private static void AddCommon(List<KeyValuePair<string, string>> properties, OblivionMobileLevelStart start,
        OblivionMobileStartSource source, string texts)
    {
        var culture = CultureInfo.InvariantCulture;
        properties.Add(Property("Read from", string.Create(culture,
            $"{start.ScriptName}, label {source.Label} at byte {source.Offset} ({source.Mnemonic})")));
        properties.Add(Property("When", source.AfterPlayable
            ? "after STATE0: the level is already playable, so a player event can run first"
            : "before the level becomes playable"));
        properties.Add(Property("Start ends", start.End switch
        {
            OblivionMobileStartEnd.Return => "at label 1's RET",
            OblivionMobileStartEnd.LoadScript => "LOADSCR of " + start.EndDetail + ": that script replaces this one",
            _ => "stopped: " + start.EndDetail
        }));
        properties.Add(Property("Not drawn at start", start.NotDrawn.Count == 0
            ? "nothing"
            : string.Join(", ", start.NotDrawn.Select(
                entry => string.Create(culture, $"{entry.Key} {entry.Value}")))));
        properties.Add(Property("Texts from", texts));
        properties.Add(Property("Reading", Reading));
    }

    private static string WorldPosition(int x, int y)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{x}, {y} (cell {x >> 7}, {y >> 7}; 128 units a cell)");
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>Reads a script, or returns null when it does not read (as the catalog builder does).</summary>
    private static OblivionMobileScript? TryReadScript(OblivionMobileWorldInstall install, string name)
    {
        if (install.Read(name) is not { } bytes)
        {
            return null;
        }

        try
        {
            return OblivionMobileScript.Parse(bytes, name);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Which of a region's three labels a fact is about.</summary>
    private enum LabelRole
    {
        Enter,
        Leave,
        Action
    }

    /// <summary>The text lookup of one script and the fact that names its tables.</summary>
    private sealed record TextChoice(Func<int, string?> Lookup, string Fact);

    /// <summary>The install's text tables, each read once (rule T2).</summary>
    private sealed class TextTables
    {
        private readonly OblivionMobileLang? _base;
        private readonly string? _extension;
        private readonly OblivionMobileWorldInstall _install;
        private readonly Dictionary<int, OblivionMobileLang?> _overlays = new();

        public TextTables(OblivionMobileWorldInstall install)
        {
            _install = install;
            if (install.Contains("lang_0.txt"))
            {
                _extension = ".txt";
                _base = Read("lang_0.txt");
            }
            else if (install.Contains("lang_0.dat"))
            {
                _extension = ".dat";
                _base = Read("lang_0.dat");
            }
            else if (install.Contains(OblivionMobileLang.SingleTableFileName))
            {
                _base = Read(OblivionMobileLang.SingleTableFileName);
            }
        }

        public TextChoice For(OblivionMobileScript script, IReadOnlyList<OblivionMobileScript> scripts)
        {
            if (_base is not { } table)
            {
                return new TextChoice(static _ => null, "no text table reads");
            }

            if (table.LookupByPosition || _extension is null)
            {
                return new TextChoice(table.Find, table.Name + " (one table, by record position)");
            }

            string selected;
            int index;
            if (script.OverlayIndex is { } own && own > 0)
            {
                index = own;
                selected = "(selected by this script's LOADLANG)";
            }
            else
            {
                var self = OblivionMobileAtlasPairing.FileNameOf(script.Name);
                var loaders = scripts.Where(candidate => candidate.LoadedScripts.Any(loaded =>
                    OblivionMobileAtlasPairing.FileNameOf(loaded).Equals(self, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                if (loaders.Count == 0 || !loaders.All(static loader => loader.OverlayIndex > 0) ||
                    loaders.Select(static loader => loader.OverlayIndex).Distinct().Count() != 1)
                {
                    return new TextChoice(table.Find, table.Name + " only (no overlay known for this script)");
                }

                index = loaders[0].OverlayIndex.GetValueOrDefault();
                selected = "(selected by the scripts that load this one: " +
                           string.Join(", ", loaders.Select(static loader => loader.Name)) + ")";
            }

            if (Overlay(index) is not { } overlay)
            {
                return new TextChoice(table.Find,
                    string.Create(CultureInfo.InvariantCulture, $"{table.Name}, then lang_{index} (does not read)"));
            }

            return new TextChoice(id => table.Find(id) ?? overlay.Find(id),
                table.Name + ", then " + overlay.Name + " " + selected);
        }

        private OblivionMobileLang? Overlay(int index)
        {
            if (!_overlays.TryGetValue(index, out var overlay))
            {
                overlay = Read(string.Create(CultureInfo.InvariantCulture, $"lang_{index}{_extension}"));
                _overlays.Add(index, overlay);
            }

            return overlay;
        }

        /// <summary>A table, or null when it is absent or does not read.</summary>
        private OblivionMobileLang? Read(string name)
        {
            if (_install.Read(name) is not { } bytes)
            {
                return null;
            }

            try
            {
                return _extension == ".txt"
                    ? OblivionMobileLang.Parse(bytes, name)
                    : OblivionMobileLang.ParseBinary(bytes, name);
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }
    }
}
