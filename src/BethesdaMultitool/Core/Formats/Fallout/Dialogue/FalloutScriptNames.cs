using System.Text;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The names a script's values take from the game's OWN files, never from us (DESIGN-F12 section 3, R11): stat n
///     is <c>TEXT\ENGLISH\GAME\STAT.MSG</c> number 100 + n (104 Intelligence, 134 Gender) and skill n is
///     <c>SKILL.MSG</c> number 100 + n; Gender's 0 and 1 read as <c>EDITOR.MSG</c> 645 and 646 ("Male", "Female": the
///     ORDER is ours, section 9); game globals are <c>DATA\VAULT13.GAM</c>'s declarations by order (38
///     <c>GIZMO_DEAD</c>); a map variable is named from <c>MAPS\&lt;map&gt;.GAM</c> only when every map that places the
///     script declares that index with one name. Locals and script variables have no names in the files.
/// </summary>
internal sealed class FalloutScriptNames
{
    /// <summary>Where the stat names live.</summary>
    public const string StatPath = @"TEXT\ENGLISH\GAME\STAT.MSG";

    /// <summary>Where the skill names live.</summary>
    public const string SkillPath = @"TEXT\ENGLISH\GAME\SKILL.MSG";

    /// <summary>Where the editor's words live (645 Male, 646 Female).</summary>
    public const string EditorPath = @"TEXT\ENGLISH\GAME\EDITOR.MSG";

    /// <summary>The game globals' declarations.</summary>
    public const string GlobalsPath = @"DATA\VAULT13.GAM";

    /// <summary>A stat's or a skill's name is message 100 + its number.</summary>
    public const int NameBase = 100;

    /// <summary>The Gender stat's number.</summary>
    public const int GenderStat = 34;

    /// <summary>The message of <c>EDITOR.MSG</c> that names Gender 0; Gender 1 is the next.</summary>
    internal const int MaleMessage = 645;

    private const int FemaleMessage = 646;

    private readonly Func<string, byte[]?> _read;
    private readonly Dictionary<string, IReadOnlyList<string>> _mapVariables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    private FalloutScriptNames(
        Func<string, byte[]?> read, FalloutMessageFile? stats, FalloutMessageFile? skills, string? male, string? female,
        IReadOnlyList<string> globals)
    {
        _read = read;
        Stats = stats;
        Skills = skills;
        Male = male;
        Female = female;
        Globals = globals;
    }

    /// <summary>No files: values keep their numbers ("stat 4", "global variable 38").</summary>
    public static FalloutScriptNames None { get; } = new(static _ => null, null, null, null, null, []);

    /// <summary><c>STAT.MSG</c>, or null.</summary>
    public FalloutMessageFile? Stats { get; }

    /// <summary><c>SKILL.MSG</c>, or null.</summary>
    public FalloutMessageFile? Skills { get; }

    /// <summary><c>EDITOR.MSG</c> 645, the word for Gender 0, or null.</summary>
    public string? Male { get; }

    /// <summary><c>EDITOR.MSG</c> 646, the word for Gender 1, or null.</summary>
    public string? Female { get; }

    /// <summary>The game globals' names in declaration order.</summary>
    public IReadOnlyList<string> Globals { get; }

    /// <summary>Reads the names through a mount's reader (a data-relative path in, the bytes or null out).</summary>
    /// <param name="read">The reader; it is kept to read a map's <c>.GAM</c> on first use.</param>
    /// <returns>The names.</returns>
    public static FalloutScriptNames Read(Func<string, byte[]?> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var editor = Messages(read, EditorPath);
        return new FalloutScriptNames(read, Messages(read, StatPath), Messages(read, SkillPath),
            editor?.Find(MaleMessage), editor?.Find(FemaleMessage), Variables(read, GlobalsPath));
    }

    /// <summary>A stat's name, or null when <c>STAT.MSG</c> has none for it.</summary>
    /// <param name="stat">The stat's number.</param>
    /// <returns>The name, or null.</returns>
    public string? StatName(int stat)
    {
        return Stats?.Find(NameBase + stat);
    }

    /// <summary>A skill's name, or null when <c>SKILL.MSG</c> has none for it.</summary>
    /// <param name="skill">The skill's number.</param>
    /// <returns>The name, or null.</returns>
    public string? SkillName(int skill)
    {
        return Skills?.Find(NameBase + skill);
    }

    /// <summary>A game global's name by its declaration order, or null.</summary>
    /// <param name="index">The global's number.</param>
    /// <returns>The name, or null.</returns>
    public string? GlobalName(int index)
    {
        return index >= 0 && index < Globals.Count ? Globals[index] : null;
    }

    /// <summary>
    ///     A map variable's name: the name every map of <paramref name="maps" /> declares at that index, or null when
    ///     there is no map, a map does not declare it, or two maps name it differently. Safe from several threads at
    ///     once (the Dialogue view reads its scripts in parallel): each map's <c>.GAM</c> is read once, under a lock.
    /// </summary>
    /// <param name="index">The variable's number.</param>
    /// <param name="maps">The maps that place the script (their stems).</param>
    /// <returns>The name, or null.</returns>
    public string? MapVariableName(int index, IReadOnlyList<string> maps)
    {
        ArgumentNullException.ThrowIfNull(maps);
        string? name = null;
        foreach (var map in maps)
        {
            IReadOnlyList<string>? declared;
            lock (_gate)
            {
                if (!_mapVariables.TryGetValue(map, out declared))
                {
                    declared = Variables(_read, @"MAPS\" + map + ".GAM");
                    _mapVariables[map] = declared;
                }
            }

            if (index < 0 || index >= declared.Count || (name is not null && name != declared[index]))
            {
                return null;
            }

            name = declared[index];
        }

        return name;
    }

    private static FalloutMessageFile? Messages(Func<string, byte[]?> read, string path)
    {
        var bytes = read(path);
        return bytes is null ? null : FalloutMessageFile.Parse(bytes, path);
    }

    private static List<string> Variables(Func<string, byte[]?> read, string path)
    {
        var bytes = read(path);
        return bytes is null
            ? []
            : [.. FalloutGameVariables.Parse(Encoding.Latin1.GetString(bytes), path).Variables.Select(v => v.Name)];
    }
}
