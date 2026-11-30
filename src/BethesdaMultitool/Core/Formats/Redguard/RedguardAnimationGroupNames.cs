using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     The names of Redguard's animation groups, read from the install's script definitions
///     (<c>soup386\SOUP386.DEF</c>, 43,347 bytes, byte-identical in the 1998-11-25 demo and the Steam build).
///     <para>
///         <b>Layout</b> (Read from the file). Between a line <c>auto</c> and a line <c>endauto</c> each entry is the
///         first word of a line, after a <c>;</c> comment is cut: a bare name takes the next number, counting from 0; a
///         <c>name = other</c> line names the number an earlier name in the same block holds and takes none of its own.
///         The animation block is the one that defines <see cref="CountName" />, the number of groups (169 in retail);
///         <c>anim_panic</c> is 0, <c>anim_draw_sword</c> 91, <c>anim_sheath_sword</c> 129, <c>anim_talk1</c> 153.
///     </para>
///     <para>
///         <b>RAGR group ids are these numbers</b> (Inferred from the data, 2026-11-30, every RGM of the Steam build;
///         <c>TestOutput/foundation-actors-20261130/portrait-defects/scripts/rg_groups.py</c>): every group id the actors
///         use has a name (ISLAND: 154 distinct ids, the highest 168, one below the count, which a numbering that let
///         <c>first_land_group</c> take no number could not hold), every group id is at most RG.EXE's 0xB1, and the
///         names fit the actors: the guards, thugs, pirates and Cyrus own <c>anim_draw_sword</c> and the fight groups,
///         COYLE walks, turns and talks, the bull and the seagulls own only <c>anim_panic</c> and misc groups. RG.EXE's
///         own use of the numbers (the scripts' <c>PlayAnimation</c> argument) is not traced.
///     </para>
/// </summary>
internal sealed class RedguardAnimationGroupNames
{
    /// <summary>The definitions file, relative to the data root that holds WORLD.INI.</summary>
    public const string RelativePath = "soup386/SOUP386.DEF";

    /// <summary>The block entry whose number is the group count; it names no group.</summary>
    public const string CountName = "number_anim_groups";

    /// <summary>The prefix every group name the scripts play carries.</summary>
    public const string GroupPrefix = "anim_";

    /// <summary>The most bytes read from the definitions file (retail: 43,347).</summary>
    public const int MaximumFileBytes = 1 << 20;

    /// <summary>The highest group id RG.EXE accepts (<see cref="RedguardRgmAnimations.MaximumGroupId" />).</summary>
    public const int MaximumGroupId = RedguardRgmAnimations.MaximumGroupId;

    private readonly string?[] _names;
    private readonly Dictionary<string, ushort> _ids;

    private RedguardAnimationGroupNames(string?[] names, Dictionary<string, ushort> ids)
    {
        _names = names;
        _ids = ids;
    }

    /// <summary>Groups the block numbers: <see cref="CountName" />'s value.</summary>
    public int Count => _names.Length;

    /// <summary>
    ///     The name shown for a group id: the first name in the block that starts with <see cref="GroupPrefix" /> and
    ///     holds the number (59 is <c>anim_fall_run</c>, 65 <c>anim_land</c>, not <c>first_land_group</c>), else the
    ///     first name that holds it.
    /// </summary>
    public bool TryGetName(int id, [NotNullWhen(true)] out string? name)
    {
        name = id >= 0 && id < _names.Length ? _names[id] : null;
        return name is not null;
    }

    /// <summary>The number a block name holds (ordinal, exact), bare or by alias.</summary>
    public bool TryGetId(string name, out ushort id)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _ids.TryGetValue(name, out id);
    }

    /// <summary>Reads the animation block from the definitions text.</summary>
    /// <param name="text">The whole SOUP386.DEF.</param>
    /// <returns>The names.</returns>
    /// <exception cref="InvalidDataException">
    ///     No block defines <see cref="CountName" />; an alias names no earlier entry of its block or a number; a name
    ///     repeats; the count is not the number of bare entries before it, or exceeds <see cref="MaximumGroupId" /> + 1.
    /// </exception>
    public static RedguardAnimationGroupNames Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        // Only the block that defines the count is read strictly; the file's other auto blocks are not this type's.
        var lines = FindCountBlock(text) ??
                    throw new InvalidDataException($"{RelativePath} has no auto block that defines {CountName}.");
        var culture = CultureInfo.InvariantCulture;
        var block = new List<(string Name, int Value)>();
        foreach (var (lineNumber, line) in lines)
        {
            var equals = line.IndexOf('=');
            var name = (equals < 0 ? line : line[..equals]).Trim();
            if (name.Length == 0 || name.Contains(' ', StringComparison.Ordinal) || name.Contains('\t', StringComparison.Ordinal))
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{RelativePath} line {lineNumber}: '{line}' is not one auto entry."));
            }

            if (block.Exists(entry => entry.Name == name))
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{RelativePath} line {lineNumber}: '{name}' is defined twice in one auto block."));
            }

            if (equals < 0)
            {
                block.Add((name, block.Count == 0 ? 0 : NextValue(block)));
                continue;
            }

            var target = line[(equals + 1)..].Trim();
            var earlier = block.FindIndex(entry => entry.Name == target);
            if (earlier < 0)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{RelativePath} line {lineNumber}: '{name}' aliases '{target}', which no earlier entry of its block defines."));
            }

            block.Add((name, block[earlier].Value));
        }

        return Build(block);
    }

    /// <summary>
    ///     The comment-free, non-empty lines (with their 1-based numbers) between the <c>auto</c> and <c>endauto</c> of
    ///     the first block in which some line's first word is <see cref="CountName" />, or null.
    /// </summary>
    private static List<(int Number, string Line)>? FindCountBlock(string text)
    {
        List<(int Number, string Line)>? block = null;
        var number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            var comment = raw.IndexOf(';');
            var line = (comment < 0 ? raw : raw[..comment]).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                block = [];
            }
            else if (line.Equals("endauto", StringComparison.OrdinalIgnoreCase))
            {
                if (block is not null && block.Exists(static entry =>
                        entry.Line.Split(['=', ' ', '\t'], 2)[0].Trim() == CountName))
                {
                    return block;
                }

                block = null;
            }
            else
            {
                block?.Add((number, line));
            }
        }

        return null;
    }

    /// <summary>
    ///     Reads <see cref="RelativePath" /> under the data root, or null with the reason when the file is absent, too
    ///     large or malformed (a caller then shows group numbers alone and frames no actor as a person).
    /// </summary>
    /// <param name="dataRoot">The Redguard data root (the folder that holds WORLD.INI).</param>
    /// <param name="reason">Why the names are null, or null.</param>
    /// <returns>The names, or null.</returns>
    public static RedguardAnimationGroupNames? Load(string dataRoot, out string? reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        var path = HostPath.TryResolveExisting(dataRoot, RelativePath);
        if (path is null)
        {
            reason = $"{RelativePath} is absent under {dataRoot}.";
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > MaximumFileBytes)
            {
                reason = string.Create(CultureInfo.InvariantCulture,
                    $"{RelativePath} is {stream.Length} bytes, over the {MaximumFileBytes}-byte limit.");
                return null;
            }

            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            reason = null;
            return Parse(Encoding.Latin1.GetString(bytes));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            reason = error.Message;
            return null;
        }
    }

    // A bare entry takes one more than the highest number a bare entry took before it (aliases take none).
    private static int NextValue(List<(string Name, int Value)> block) => block.Max(static entry => entry.Value) + 1;

    private static RedguardAnimationGroupNames Build(List<(string Name, int Value)> block)
    {
        var count = block.Find(static entry => entry.Name == CountName).Value;
        var groups = block.Where(static entry => entry.Name != CountName).ToList();
        var bare = groups.Select(static entry => entry.Value).Distinct().Count();
        if (count != bare || count > MaximumGroupId + 1)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{RelativePath}: {CountName} is {count}, but the block numbers {bare} groups (at most {MaximumGroupId + 1})."));
        }

        var names = new string?[count];
        foreach (var (name, value) in groups)
        {
            var current = names[value];
            if (current is null || !current.StartsWith(GroupPrefix, StringComparison.Ordinal) &&
                name.StartsWith(GroupPrefix, StringComparison.Ordinal))
            {
                names[value] = name;
            }
        }

        var ids = new Dictionary<string, ushort>(StringComparer.Ordinal);
        foreach (var (name, value) in block)
        {
            ids[name] = (ushort)value;
        }

        return new RedguardAnimationGroupNames(names, ids);
    }
}
