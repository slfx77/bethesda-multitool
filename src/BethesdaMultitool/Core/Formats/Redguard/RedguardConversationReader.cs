using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>Reads the conversation menus in the scripts of every object of the registered maps.</summary>
internal static class RedguardConversationReader
{
    internal static string? DataRootOf(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        (GameProfile Profile, string Root)? install =
            Directory.Exists(path) && ClassicGameLocator.DetectFromDirectory(path) is { } profile
                ? (profile, path) : ClassicGameLocator.DetectRootForFile(path);
        return install is { Profile.Game: BethesdaGame.Redguard } hit ? hit.Root : null;
    }

    internal static IReadOnlyList<RedguardTalkMenu> Read(string path, out string emptyStatusKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = DataRootOf(path);
        // A missing registry or selected text database can prevent normal install detection.
        if (root is null && Directory.Exists(path) &&
            HostPath.TryResolveExisting(path, @"soup386\SOUP386.DEF") is not null)
            root = path;
        if (root is null)
        {
            emptyStatusKey = "Dialogue_Redguard_NoInstall";
            return [];
        }
        var database = HostPath.TryResolveExisting(root, RedguardSystemIni.TextDatabaseName(root));
        var definitions = HostPath.TryResolveExisting(root, @"soup386\SOUP386.DEF");
        var maps = HostPath.TryResolveExisting(root, "maps");
        if (database is null)
        {
            emptyStatusKey = "Dialogue_Redguard_NoRtx";
            return [];
        }
        if (definitions is null)
        {
            emptyStatusKey = "Dialogue_Redguard_NoDef";
            return [];
        }
        if (maps is null || !Directory.Exists(maps))
        {
            emptyStatusKey = "Dialogue_Redguard_NoMaps";
            return [];
        }
        using var rtx = RedguardRtxFile.Open(database);
        var names = RedguardScriptNames.Parse(File.ReadAllText(definitions, Encoding.Latin1), ReadItemNames(root, rtx));
        if (!RedguardTalkScript.SupportsFunctions(names))
        {
            emptyStatusKey = "Dialogue_Redguard_UnsupportedDef";
            return [];
        }

        var registry = HostPath.TryResolveExisting(root, RedguardWorldIni.FileName);
        if (registry is null)
        {
            emptyStatusKey = "Dialogue_Redguard_NoWorldRegistry";
            return [];
        }
        var registered = RedguardWorldIni.Parse(File.ReadAllText(registry, Encoding.Latin1)).Worlds
            .Where(world => world.MapPath is not null)
            .Select(world => EnginePath.FileName(world.MapPath!)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var menus = new List<RedguardTalkMenu>();
        foreach (var file in HostPath.EnumerateFiles(maps, "*.RGM").Order(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!registered.Contains(Path.GetFileName(file)))
                continue;
            var name = Path.GetFileNameWithoutExtension(file);
            var map = RedguardRgmFile.Parse(File.ReadAllBytes(file), name);
            foreach (var actor in map.Objects)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var source = new RedguardTalkSource(name, actor.Label, rtx.Find, names.Items,
                    called => LabelOf(map, called));
                var recordId = RedguardMapRecordSource.ObjectFormId(name, actor.Index);
                menus.AddRange(ReadScript(map, actor, names, source, cancellationToken)
                    .Select(menu => menu with { ActorRecordId = recordId }));
            }
        }
        emptyStatusKey = "Dialogue_Redguard_NoMenus";
        return menus;
    }

    // A script that does not read is named on its object's record too, so one of them never hides the others here.
    private static List<RedguardTalkMenu> ReadScript(RedguardRgmFile map, RedguardRgmObject actor,
        RedguardScriptNames names, RedguardTalkSource source, CancellationToken cancellationToken)
    {
        try
        {
            var script = RedguardScriptReader.Read(map.ScriptOf(actor).Span, actor.StringReferences, names);
            return RedguardTalkScript.Read(source, script, actor.ScriptStart, cancellationToken);
        }
        catch (InvalidDataException error)
        {
            Logger.Instance.Warn("[Dialogue] Redguard {0}/{1}: {2}", source.Map, source.Actor, error.Message);
            return [];
        }
    }

    // A script names another object by its label or by its alias ("tough_one"), in any case.
    private static string LabelOf(RedguardRgmFile map, string called)
    {
        return map.Objects.FirstOrDefault(other =>
            other.Label.Equals(called, StringComparison.OrdinalIgnoreCase) ||
            other.ScriptName.Equals(called, StringComparison.OrdinalIgnoreCase))?.Label ?? called;
    }

    /// <summary>The display name of every item that has one, by the number in ITEM.INI that scripts use.</summary>
    internal static Dictionary<int, string> ReadItemNames(string root, RedguardRtxFile database)
    {
        var names = new Dictionary<int, string>();
        if (HostPath.TryResolveExisting(root, "ITEM.INI") is not { } file)
            return names;
        var inItems = false;
        foreach (var raw in File.ReadLines(file, Encoding.Latin1))
        {
            var line = raw.Split(';', 2)[0].Trim();
            if (line.StartsWith('['))
            {
                inItems = line.Equals("[items]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inItems) continue;
            var match = RedguardWorldIni.IndexedKey().Match(line);
            if (match.Success && match.Groups[1].Value.Equals("name", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
                database.Find(match.Groups[3].Value) is { Text.Length: > 0 } entry)
                names[id] = entry.Text;
        }
        return names;
    }
}
