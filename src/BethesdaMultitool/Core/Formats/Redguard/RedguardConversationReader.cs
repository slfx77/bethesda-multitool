using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Redguard;

internal sealed record RedguardTalkMenu(string Map, string Actor, int Offset, IReadOnlyList<RedguardTalkChoice> Choices)
{
    internal uint? ActorRecordId { get; init; }
}

internal sealed record RedguardTalkChoice(int Answer, string Tag, string Text, uint RecordId, string? Condition,
    IReadOnlyList<RedguardTalkLine> Lines)
{
    public int? NextMenuOffset { get; init; }
    public bool ReplyComplete { get; init; }
}

internal sealed record RedguardTalkLine(string Tag, string Text, uint RecordId, bool Voiced, bool Player, int Offset);

/// <summary>Resolves each world object's literal conversation text keys in the selected RTX.</summary>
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
        var declarations = File.ReadAllLines(definitions, Encoding.Latin1);
        if (!RedguardTalkScript.SupportsFunctions(declarations))
        {
            emptyStatusKey = "Dialogue_Redguard_UnsupportedDef";
            return [];
        }

        var flags = RedguardTalkScript.ReadFlagNames(declarations);
        var registry = HostPath.TryResolveExisting(root, RedguardWorldIni.FileName);
        if (registry is null)
        {
            emptyStatusKey = "Dialogue_Redguard_NoWorldRegistry";
            return [];
        }
        var registered = RedguardWorldIni.Parse(File.ReadAllText(registry, Encoding.Latin1)).Worlds
            .Where(world => world.MapPath is not null)
            .Select(world => EnginePath.FileName(world.MapPath!)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var rtx = RedguardRtxFile.Open(database);
        var itemNames = ReadItemNames(root, rtx);
        var menus = new List<RedguardTalkMenu>();
        foreach (var file in HostPath.EnumerateFiles(maps, "*.RGM").Order(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!registered.Contains(Path.GetFileName(file)))
                continue;
            var bytes = File.ReadAllBytes(file);
            var name = Path.GetFileNameWithoutExtension(file);
            var map = RedguardRgmFile.Parse(bytes, name);
            var scripts = map.Chunks.FirstOrDefault(chunk => chunk.Tag == "RASC");
            foreach (var actor in map.Objects)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (actor.ScriptOffset < 0 || actor.ScriptLength <= 0 ||
                    actor.ScriptOffset > scripts.Length - actor.ScriptLength)
                    continue;
                var script = bytes.AsSpan(scripts.Offset + actor.ScriptOffset, actor.ScriptLength);
                var recordId = RedguardMapRecordSource.ObjectFormId(name, actor.Index);
                var found = RedguardTalkScript.Read(name, actor.Label, script, rtx.Find, flags, itemNames,
                    cancellationToken);
                menus.AddRange(found.Select(menu => menu with { ActorRecordId = recordId }));
            }
        }
        emptyStatusKey = "Dialogue_Redguard_NoMenus";
        return menus;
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
