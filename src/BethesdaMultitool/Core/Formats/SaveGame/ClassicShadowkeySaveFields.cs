using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Worlds.Shadowkey;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>Read-only Shadowkey save details for the existing save report and Explore inspector.</summary>
internal static class ClassicShadowkeySaveFields
{
    private static readonly string[] QuestNames =
    [
        "saved_Guild", "saved_NA_Crystal", "saved_Business", "saved_Birgidda", "saved_Skelos", "saved_Rescue1",
        "saved_Rescue2", "saved_Rescue3", "saved_Rescue4", "saved_Heather", "saved_Dstar_Pass", "saved_GoAway",
        "saved_Goblin", "saved_StarTooth", "saved_Makor", "saved_SkelosDead", "saved_KethStatus", "saved_EndGame"
    ];

    internal static IEnumerable<string> EnumeratePaths(string root) => Directory.Exists(root)
        ? Directory.EnumerateFiles(root).Where(ShadowkeySaveArchive.IsSave)
        : [];

    internal static ClassicSaveDetails? TryRead(string path, string? installRoot)
    {
        if (!ShadowkeySaveArchive.HasSaveExtension(path) || !File.Exists(path)) return null;

        using var input = File.OpenRead(path);
        IReadOnlyList<ShadowkeySaveMember> members;
        try
        {
            members = ShadowkeySaveArchive.ReadDirectory(input);
        }
        catch (InvalidDataException)
        {
            // The .sav extension is shared by other programs. A Shadowkey directory must validate before claiming it.
            return null;
        }

        var fullPath = Path.GetFullPath(path);
        var templates = LoadTemplates(installRoot ?? Path.GetDirectoryName(fullPath)!);
        var fields = new List<ClassicSaveField>
        {
            new("Save", "Container", "Shadowkey BigFile"),
            new("Save", "Archive members", Number(members.Count))
        };
        foreach (var member in members)
        {
            fields.Add(new("Archive members", member.Name, $"{Number(member.Length)} bytes", IsSourceName: true));
        }

        var character = members.Single(member =>
            member.Name.Equals(ShadowkeySaveArchive.CharacterMember, StringComparison.OrdinalIgnoreCase));
        AddPlayer(fields, ReadMember(input, character), templates);
        foreach (var zone in members.Where(member => member != character))
        {
            AddLevel(fields, zone.Name, ReadMember(input, zone), templates);
        }

        return new ClassicSaveDetails(BethesdaGame.Shadowkey, fullPath, fields);
    }

    private static ShadowkeyEntityTable? LoadTemplates(string root)
    {
        var install = ClassicGameLocator.DetectDirectoryRoot(root);
        if (install is { Profile.Game: BethesdaGame.Shadowkey }) root = install.Value.Root;
        if (!Directory.Exists(root) || HostPath.TryResolveExisting(root, "entities.txt") is not { } path ||
            !File.Exists(path)) return null;

        return ShadowkeyTextTables.ParseEntities(File.ReadAllBytes(path), path);
    }

    private static byte[] ReadMember(Stream input, ShadowkeySaveMember member)
    {
        input.Position = member.Offset;
        var bytes = new byte[member.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    private static void AddPlayer(List<ClassicSaveField> fields, byte[] data, ShadowkeyEntityTable? templates)
    {
        ShadowkeySavePlayer player;
        try
        {
            player = ShadowkeySaveState.ReadPlayer(data, templates);
        }
        catch (NotSupportedException error)
        {
            AddPlayerHeader(fields, ShadowkeySaveState.ReadPlayerHeader(data));
            fields.Add(new("Character", "Reader", error.Message));
            return;
        }

        AddPlayerHeader(fields, player.Header);
        fields.Add(new("Character", "Saved position", Position(player.Body)));
        AddVariables(fields, "Character script variables", player.Body.Variables);
        AddInventory(fields, "Inventory", player.Body.Inventory, player.Body.Contents);
        const int slotsPerBar = ShadowkeySaveState.EquipmentSlotsPerBar;
        for (var i = 0; i < player.QuickSlots.Count; i++)
        {
            var value = DescribeInventoryIndex(player.QuickSlots[i], player.Body.Inventory);
            fields.Add(new("Quick slots", $"Bar {Number(i / slotsPerBar + 1)}, slot {Number(i % slotsPerBar + 1)}", value));
        }

        fields.Add(new("Quick slots", "Equipped slot, bar 1", DescribeEquipped(player, player.EquippedFirst, 0)));
        fields.Add(new("Quick slots", "Equipped slot, bar 2", DescribeEquipped(player, player.EquippedSecond, slotsPerBar)));
        for (var i = 0; i < QuestNames.Length; i++)
        {
            fields.Add(new("Quest state", QuestNames[i], Number(player.Quests[i]), IsSourceName: true));
        }

        fields.Add(new("Character", "Referenced templates", string.Join(", ", player.ReferencedTemplates.Select(id => Number(id)))));
    }

    private static void AddPlayerHeader(List<ClassicSaveField> fields, ShadowkeySavePlayerHeader header)
    {
        fields.Add(new("Character", "Name", header.Name));
        fields.Add(new("Character", "Current zone", header.Level));
        fields.Add(new("Character", "Stored stats", string.Join(", ", header.Stats.Select(Number))));
    }

    private static void AddLevel(List<ClassicSaveField> fields, string name, byte[] data, ShadowkeyEntityTable? templates)
    {
        ShadowkeySaveLevel level;
        try
        {
            level = ShadowkeySaveState.ReadLevel(data, name, templates);
        }
        catch (NotSupportedException error)
        {
            AddLevelHeader(fields, name, ShadowkeySaveState.ReadLevelHeader(data, name));
            fields.Add(new(name, "Reader", error.Message));
            return;
        }

        AddLevelHeader(fields, name, level.Header);
        fields.Add(new(name, "Saved objects", Number(level.Objects.Count)));
        for (var i = 0; i < level.Objects.Count; i++)
        {
            var saved = level.Objects[i];
            var section = $"{name} object {Number(i + 1)}";
            fields.Add(new(name, $"Object {Number(i + 1)}", $"{DescribeObject(saved)} at {Position(saved.Body)}"));
            AddInventory(fields, section, saved.Body.Inventory, saved.Body.Contents);
            AddVariables(fields, section, saved.Body.Variables);
        }
    }

    private static void AddLevelHeader(List<ClassicSaveField> fields, string name, ShadowkeySaveLevelHeader header)
    {
        fields.Add(new(name, "Map size", $"{Number(header.Width)} × {Number(header.Height)}"));
        AddVariables(fields, name, header.Variables);
    }

    private static void AddInventory(List<ClassicSaveField> fields, string section,
        IReadOnlyList<ShadowkeySavedObject> inventory, IReadOnlyList<ShadowkeySavedContainerEntry> contents)
    {
        for (var i = 0; i < inventory.Count; i++)
        {
            var item = inventory[i];
            var name = $"Item {Number(i + 1)}";
            fields.Add(new(section, name, DescribeObject(item)));
            AddVariables(fields, $"{section} · {name}", item.Body.Variables);
            AddInventory(fields, $"{section} · {name}", item.Body.Inventory, item.Body.Contents);
        }

        // Listed as a load restores them: the load prepends each stored entry, so the last stored comes first.
        for (var i = 0; i < contents.Count; i++)
        {
            var item = contents[contents.Count - 1 - i];
            var extra = item.ExtraValue is { } value ? $", extra value {Number(value)}" : "";
            fields.Add(new(section, $"Container entry {Number(i + 1)}",
                $"Template {Number(item.TemplateId)}, stored value {Number(item.StoredValue)}{extra}"));
        }
    }

    private static void AddVariables(List<ClassicSaveField> fields, string section,
        IReadOnlyList<KeyValuePair<string, string>> variables)
    {
        foreach (var (name, value) in variables) fields.Add(new(section, name, value, IsSourceName: true));
    }

    private static string DescribeObject(ShadowkeySavedObject saved)
    {
        var name = string.IsNullOrWhiteSpace(saved.Body.Name) ? saved.Template.Name : saved.Body.Name;
        var kind = ShadowkeyWorldLegend.KindName(saved.Template.Kind);
        var label = kind is null ? $"kind {Number(saved.Template.Kind)}" : kind;
        var script = string.IsNullOrEmpty(saved.Body.Script) ? "" : $", script {saved.Body.Script}";
        return $"{name} ({label}, template {Number(saved.TemplateId)}{script})";
    }

    private static string Position(ShadowkeySavedBody body) => $"{Number(body.X)}, {Number(body.Y)}";

    private static string DescribeEquipped(ShadowkeySavePlayer player, short slot, int barStart)
    {
        if (slot == -1) return "None";
        if (slot < 0 || slot >= ShadowkeySaveState.EquipmentSlotsPerBar) return $"Stored slot index {Number(slot)}";

        var item = DescribeInventoryIndex(player.QuickSlots[barStart + slot], player.Body.Inventory);
        return $"Slot {Number(slot + 1)}: {item}";
    }

    private static string DescribeInventoryIndex(short index, IReadOnlyList<ShadowkeySavedObject> inventory)
    {
        if (index == -1) return "None";
        return index >= 0 && index < inventory.Count ? DescribeObject(inventory[index]) : $"Inventory index {Number(index)}";
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
