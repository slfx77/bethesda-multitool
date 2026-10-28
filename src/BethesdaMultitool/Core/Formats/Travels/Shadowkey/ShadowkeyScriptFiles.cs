using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     Which <c>.ent</c> script fields 6r51.app loads as a script, and the one rule every BMT path uses to find the file a
///     field names (docs/formats/shadowkey-6r51-script-state-20261028.md section 2).
/// </summary>
/// <remarks>
///     <para>
///         InitLevel loads a created row's script only when the field's character two before its end is <c>'.'</c>
///         (0x10026054..0x1002606C), from "%s\%s", the application directory and the field (0x10026070): 2,443 of the 8,216
///         retail rows with an entity id above 1 load one (508 files); 5,768 fail the rule and 5 name the absent
///         <c>teleporter.s</c>. The Symbian file server folds the path's case and separator (Inferred: the field's case
///         differs from the file's on 1,647 of the loaded rows, so the device's lookup cannot be case-sensitive).
///     </para>
///     <para>
///         The index (<see cref="Index{T}" />) keys every file below the application directory whose relative path passes the
///         same rule by <see cref="Normalize" />; two spellings of one key keep the ordinal-first path, as
///         <c>ShadowkeyWorldInstall.Open</c> keeps a top-level name, and the later one is named in a note. The zone reader
///         and the world source both resolve through it.
///     </para>
/// </remarks>
internal static class ShadowkeyScriptFiles
{
    /// <summary>The note of a field that passes the rule while no file below the application directory has its name.</summary>
    public const string AbsentNote =
        "the field passes the script rule (its character two before the end is '.') but no file below the application " +
        "directory has its name, so InitLevel loads nothing (retail: teleporter.s, 5 placements)";

    /// <summary>
    ///     Whether InitLevel loads the field as a script: at least two characters and <c>field[^2] == '.'</c>
    ///     (0x10026054..0x1002606C). <c>monsters\Goblin.s</c> loads; <c>door</c> and <c>goblin.txt</c> do not.
    /// </summary>
    /// <param name="field">The script field, cut at its first NUL.</param>
    /// <returns>True when the game loads it.</returns>
    public static bool LoadsScript(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Length >= 2 && field[^2] == '.';
    }

    /// <summary>
    ///     The key of a field or of a path below the application directory: <c>/</c> as <c>\</c>, ASCII letters folded to
    ///     lower case (<c>MONSTERS/Goblin.S</c> is <c>monsters\goblin.s</c>).
    /// </summary>
    /// <param name="field">The field or relative path.</param>
    /// <returns>The key.</returns>
    public static string Normalize(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        var builder = new StringBuilder(field.Length);
        foreach (var c in field)
        {
            builder.Append(c switch
            {
                '/' => '\\',
                >= 'A' and <= 'Z' => (char)(c + ('a' - 'A')),
                _ => c
            });
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Indexes the script files among <paramref name="entries" /> (paths relative to the application directory, either
    ///     separator) by <see cref="Normalize" />, the ordinal-first path of a key kept (see the type remarks).
    /// </summary>
    /// <typeparam name="T">The value kept per file (a full path, an asset entry).</typeparam>
    /// <param name="entries">The relative paths and their values.</param>
    /// <param name="shadowed">One note per later spelling of a kept key.</param>
    /// <returns>The index.</returns>
    public static Dictionary<string, T> Index<T>(IEnumerable<(string RelativePath, T Value)> entries,
        out IReadOnlyList<string> shadowed)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var index = new Dictionary<string, T>(StringComparer.Ordinal);
        var kept = new Dictionary<string, string>(StringComparer.Ordinal);
        var notes = new List<string>();
        foreach (var (path, value) in entries.Where(static entry => LoadsScript(entry.RelativePath))
                     .OrderBy(static entry => entry.RelativePath, StringComparer.Ordinal))
        {
            var key = Normalize(path);
            if (kept.TryGetValue(key, out var first))
            {
                notes.Add("'" + path + "' is another spelling of '" + first + "'; the ordinal-first is kept");
                continue;
            }

            kept.Add(key, path);
            index.Add(key, value);
        }

        shadowed = notes.AsReadOnly();
        return index;
    }
}
