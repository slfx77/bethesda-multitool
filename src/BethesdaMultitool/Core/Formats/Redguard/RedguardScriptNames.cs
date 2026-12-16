using System.Text;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     What the numbers in a Redguard script stand for, from the install's own files: the script definitions
///     (<c>soup386\SOUP386.DEF</c>), the items (<c>ITEM.INI</c>) and the text database.
///     <para>
///         A function's number is its place under <c>[functions]</c> counted from 1; a flag's and a reference's their
///         place under <c>[flags]</c> and <c>[refs]</c> counted from 0. All 366 functions and all 226 references are
///         the ones RG.EXE's own tables hold (0x3AB4B7, 0x3A9491). The numbers of object attributes, animation groups
///         and results come from the <c>auto</c> lists of <c>[equates]</c>: a bare name takes the next number, a
///         <c>name = other</c> line repeats an earlier one.
///     </para>
///     A number the files do not name is shown as a number, so a missing file costs names, never a script.
/// </summary>
internal sealed class RedguardScriptNames
{
    /// <summary>No names: every function, flag and attribute is shown by its number.</summary>
    public static RedguardScriptNames None { get; } = new();

    /// <summary>The functions; the first is number 1.</summary>
    public IReadOnlyList<string> Functions { get; init; } = [];

    /// <summary>The global flags; the first is number 0.</summary>
    public IReadOnlyList<string> Flags { get; init; } = [];

    /// <summary>The values of an object a script reads and writes as <c>object.name</c>.</summary>
    public IReadOnlyList<string> References { get; init; } = [];

    /// <summary>The attributes SetAttribute takes by number (<c>attr_...</c>).</summary>
    public IReadOnlyList<string> Attributes { get; init; } = [];

    /// <summary>The animation groups (<c>anim_...</c>).</summary>
    public IReadOnlyList<string> Groups { get; init; } = [];

    /// <summary>The results a task can end with (<c>err_...</c>).</summary>
    public IReadOnlyList<string> Results { get; init; } = [];

    /// <summary>The items' display names by item number.</summary>
    public IReadOnlyDictionary<int, string> Items { get; init; } = new Dictionary<int, string>();

    /// <summary>The text database's lines by their four characters.</summary>
    public IReadOnlyDictionary<string, string> Texts { get; init; } = new Dictionary<string, string>();

    /// <summary>Reads the names of the install at <paramref name="dataRoot" />, each file that is there.</summary>
    /// <param name="dataRoot">The folder that holds WORLD.INI.</param>
    /// <returns>The names.</returns>
    public static RedguardScriptNames Load(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        var items = new Dictionary<int, string>();
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        if (HostPath.TryResolveExisting(dataRoot, RedguardSystemIni.TextDatabaseName(dataRoot)) is { } database)
        {
            using var rtx = RedguardRtxFile.Open(database);
            items = RedguardConversationReader.ReadItemNames(dataRoot, rtx);
            foreach (var entry in rtx.Entries)
            {
                texts.TryAdd(entry.Tag, entry.Text);
            }
        }

        var definitions = HostPath.TryResolveExisting(dataRoot, RedguardAnimationGroupNames.RelativePath);
        return Parse(definitions is null ? string.Empty : File.ReadAllText(definitions, Encoding.Latin1), items, texts);
    }

    /// <summary>Reads the names from the definitions' text.</summary>
    /// <param name="definitions">The whole SOUP386.DEF.</param>
    /// <param name="items">The items' names, or null for none.</param>
    /// <param name="texts">The text database's lines, or null for none.</param>
    /// <returns>The names.</returns>
    public static RedguardScriptNames Parse(string definitions, IReadOnlyDictionary<int, string>? items = null,
        IReadOnlyDictionary<string, string>? texts = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        List<string> functions = [], flags = [], references = [];
        var lists = new List<List<(string Name, int Value)>>();
        List<(string Name, int Value)>? list = null;
        var section = string.Empty;
        foreach (var raw in definitions.Split('\n'))
        {
            var line = raw.Split(';', 2)[0].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line[0] == '[')
            {
                section = line.ToUpperInvariant();
                list = null;
                continue;
            }

            var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            switch (section)
            {
                case "[FUNCTIONS]" when words.Length > 1:
                    functions.Add(words[1]);
                    break;
                case "[FLAGS]" when words.Length > 1:
                    flags.Add(words[1]);
                    break;
                case "[REFS]":
                    references.Add(words[0]);
                    break;
                case "[EQUATES]" when line.Equals("auto", StringComparison.OrdinalIgnoreCase):
                    list = [];
                    lists.Add(list);
                    break;
                case "[EQUATES]" when line.Equals("endauto", StringComparison.OrdinalIgnoreCase):
                    list = null;
                    break;
                case "[EQUATES]" when list is not null:
                    AddEntry(list, line);
                    break;
            }
        }

        return new RedguardScriptNames
        {
            Functions = functions,
            Flags = flags,
            References = references,
            Attributes = NamesOf(lists, "attr_"),
            Groups = NamesOf(lists, RedguardAnimationGroupNames.GroupPrefix),
            Results = NamesOf(lists, "err_"),
            Items = items ?? new Dictionary<int, string>(),
            Texts = texts ?? new Dictionary<string, string>()
        };
    }

    // A bare name is one more than the highest number so far; "name = other" holds the number of the earlier name.
    private static void AddEntry(List<(string Name, int Value)> list, string line)
    {
        var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
        if (parts.Length == 1)
        {
            list.Add((parts[0], list.Count == 0 ? 0 : list.Max(static entry => entry.Value) + 1));
        }
        else if (list.FindIndex(entry => entry.Name == parts[1]) is >= 0 and var earlier)
        {
            list.Add((parts[0], list[earlier].Value));
        }
    }

    // The names of the list whose first entry has the prefix: for each number the first name with the prefix, else the
    // first that holds it (group 65 is anim_land, not first_land_group). The count at the end of a list names nothing.
    private static string[] NamesOf(List<List<(string Name, int Value)>> lists, string prefix)
    {
        var list = lists.Find(entries => entries.Count > 0 &&
                                         entries[0].Name.StartsWith(prefix, StringComparison.Ordinal));
        if (list is null)
        {
            return [];
        }

        return [.. list.Where(static entry => entry.Name != RedguardAnimationGroupNames.CountName)
            .GroupBy(static entry => entry.Value)
            .OrderBy(static group => group.Key)
            .Select(group => group.Select(static entry => entry.Name)
                .OrderBy(name => !name.StartsWith(prefix, StringComparison.Ordinal))
                .First())];
    }
}
