using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.JavaClass;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Travels;

/// <summary>A class file of the install that did not read, and why (a diagnostic: users see only the path).</summary>
/// <param name="Path">The class file's path as the install lists it.</param>
/// <param name="Reason">Why it did not read.</param>
internal sealed record TravelsClassRefusal(string Path, string Reason);

/// <summary>What the search for the map-name list found.</summary>
/// <param name="ClassPath">The class file whose initializer stores the one list, or null.</param>
/// <param name="Names">The list in index order (entry k names map id k + 1), or empty.</param>
/// <param name="Refusal">Why no names were taken, in plain words, or null when they were.</param>
/// <param name="UnreadableClasses">Every class file that did not read, in path order.</param>
internal sealed record TravelsMapNameLiteralResult(
    string? ClassPath,
    ImmutableArray<string> Names,
    string? Refusal,
    ImmutableArray<TravelsClassRefusal> UnreadableClasses);

/// <summary>
///     Finds Dawnstar's map names in its MIDlet's class files, as DATA: among every <c>.class</c> file of the mounted
///     install (the JAR, or the directory it was unpacked into), the string array literals with exactly the expected
///     number of entries that a class initializer stores into a static <c>String[]</c> field of its own class
///     (<see cref="JavaStringArrayLiterals" />). Exactly one: its entries are the names, entry k for map id k + 1, as the
///     game's only accessor indexes it (javap, retail <c>i.class</c>: the map's id byte minus one). None or several: no
///     names, and a reason in plain words.
///     <para>
///         <b>By shape, never by name.</b> The classes and fields are obfuscated (<c>i</c>, <c>n</c>) and differ per
///         build, so neither is looked for; nor is the first entry's text. Class files are BIG-endian.
///     </para>
///     <para>
///         <b>Exactly one among the classes that read.</b> A class that does not read (a placeholder, a foreign or
///         damaged file, one over 1 MiB) is listed in <see cref="TravelsMapNameLiteralResult.UnreadableClasses" /> and set
///         aside, and one list among the others is still taken; on retail every class reads.
///     </para>
///     <para>
///         <b>Never throws on data.</b> An install whose files cannot be listed (an I/O or access error) is a refusal.
///         Bounded: at most <see cref="MaximumEntries" /> listed files, <see cref="MaximumClassFiles" /> class files and
///         <see cref="JavaClassFile.MaximumClassBytes" /> bytes each, read one at a time (one class file's bytes are held
///         at once, beside the candidates found so far). Only cancellation throws.
///     </para>
///     <para>
///         <b>Clean room.</b> The rule is written from the class-file format and checked against javap listings used as
///         a behavior oracle; no code of the game runs or is transliterated.
///     </para>
/// </summary>
internal static class TravelsMapNameLiteral
{
    /// <summary>The most files the install may list before its classes are not searched.</summary>
    public const int MaximumEntries = 10_000;

    /// <summary>The most class files searched.</summary>
    public const int MaximumClassFiles = 2_000;

    /// <summary>Why no class was searched when the listing holds more than <see cref="MaximumEntries" /> files.</summary>
    public const string TooManyEntriesReason =
        "the install lists more than 10,000 files, so its classes were not searched";

    /// <summary>Why no class was searched when the install holds more than <see cref="MaximumClassFiles" /> class files.</summary>
    public const string TooManyClassesReason =
        "the install holds more than 2,000 class files, so they were not searched";

    /// <summary>Why no class was searched when the install's files could not be listed.</summary>
    public const string UnlistedReason =
        "the install's files could not be listed, so its classes were not searched";

    /// <summary>The reason a class file that the install could not hand over is listed with.</summary>
    public const string UnreadReason = "not readable, or larger than 1 MiB";

    /// <summary>Searches a mounted install's class files.</summary>
    /// <param name="install">The mounted install.</param>
    /// <param name="expectedCount">The number of maps (<see cref="TravelsGeometryTable.RowCount" />).</param>
    /// <param name="cancellationToken">Checked between class files.</param>
    /// <returns>The names with their class file, or the refusal.</returns>
    /// <exception cref="OperationCanceledException">Canceled.</exception>
    public static TravelsMapNameLiteralResult Find(IGameFileSystem install, int expectedCount,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentOutOfRangeException.ThrowIfLessThan(expectedCount, 1);
        GameFileEnumerationPage page;
        try
        {
            page = install.EnumerateFilesBounded(null, MaximumEntries);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Refused(UnlistedReason, ImmutableArray<TravelsClassRefusal>.Empty);
        }

        if (page.IsTruncated)
        {
            return Refused(TooManyEntriesReason, ImmutableArray<TravelsClassRefusal>.Empty);
        }

        var paths = page.Entries.Select(static entry => entry.Path)
            .Where(static path => path.EndsWith(".class", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(static path => path, StringComparer.Ordinal)
            .ToList();
        if (paths.Count > MaximumClassFiles)
        {
            return Refused(TooManyClassesReason, ImmutableArray<TravelsClassRefusal>.Empty);
        }

        return Select(ReadClasses(install, paths, cancellationToken), expectedCount, cancellationToken);
    }

    /// <summary>
    ///     The selection over class files (see the type summary), each taken from <paramref name="classes" /> only when
    ///     the one before it has been parsed and walked.
    /// </summary>
    /// <param name="classes">Each class file's path and bytes (null: it could not be read), in path order.</param>
    /// <param name="expectedCount">The number of maps.</param>
    /// <param name="cancellationToken">Checked between class files.</param>
    /// <returns>The names with their class file, or the refusal.</returns>
    /// <exception cref="OperationCanceledException">Canceled.</exception>
    internal static TravelsMapNameLiteralResult Select(IEnumerable<(string Path, byte[]? Bytes)> classes,
        int expectedCount, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(classes);
        var unreadable = ImmutableArray.CreateBuilder<TravelsClassRefusal>();
        var candidates = new List<(string Path, JavaStringArrayLiteral Literal)>();
        foreach (var (path, bytes) in classes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (bytes is null)
            {
                unreadable.Add(new TravelsClassRefusal(path, UnreadReason));
                continue;
            }

            if (!JavaClassFile.TryParse(bytes, out var classFile, out var refusal) ||
                !JavaStringArrayLiterals.TryFind(classFile, out var literals, out refusal))
            {
                unreadable.Add(new TravelsClassRefusal(path, refusal));
                continue;
            }

            foreach (var literal in literals)
            {
                if (literal.Elements.Length == expectedCount && literal.IsKeptInOwnStringArrayField)
                {
                    candidates.Add((path, literal));
                }
            }
        }

        var notRead = unreadable.ToImmutable();
        if (candidates.Count > 1)
        {
            var holders = candidates.Select(static candidate => candidate.Path).Distinct(StringComparer.Ordinal)
                .ToList();
            return Refused(string.Create(CultureInfo.InvariantCulture,
                $"{candidates.Count} lists of {expectedCount} names are held by the MIDlet's classes, in " +
                $"{PathList(holders)}, " +
                $"so none was taken"), notRead);
        }

        if (candidates.Count == 0)
        {
            var reason = string.Create(CultureInfo.InvariantCulture,
                $"no class file of the MIDlet holds a list of {expectedCount} names");
            if (notRead.Length > 0)
            {
                var paths = notRead.Select(static refused => refused.Path).ToList();
                reason += "; " + PathList(paths) + (paths.Count == 1
                    ? " does not read as a class file"
                    : " do not read as class files");
            }

            return Refused(reason, notRead);
        }

        var (classPath, found) = candidates[0];
        for (var k = 0; k < found.Elements.Length; k++)
        {
            if (found.Elements[k].Any(char.IsControl))
            {
                return Refused(string.Create(CultureInfo.InvariantCulture,
                    $"the list of {expectedCount} names in {classPath} holds a control character in name {k + 1}"),
                    notRead);
            }
        }

        return new TravelsMapNameLiteralResult(classPath, found.Elements, null, notRead);
    }

    /// <summary>
    ///     Reads each class file in path order when <see cref="Select" /> asks for it, the token checked before each read,
    ///     so that one class file's bytes are held at a time.
    /// </summary>
    private static IEnumerable<(string Path, byte[]? Bytes)> ReadClasses(IGameFileSystem install, List<string> paths,
        CancellationToken cancellationToken)
    {
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return (path, install.TryReadAllBytesBounded(path, JavaClassFile.MaximumClassBytes)?.Data);
        }
    }

    private static TravelsMapNameLiteralResult Refused(string reason, ImmutableArray<TravelsClassRefusal> notRead)
    {
        return new TravelsMapNameLiteralResult(null, ImmutableArray<string>.Empty, reason, notRead);
    }

    /// <summary>One path; "A and B"; "A, B and C"; "A, B, C and N more".</summary>
    private static string PathList(List<string> paths)
    {
        return paths.Count switch
        {
            1 => paths[0],
            2 => paths[0] + " and " + paths[1],
            3 => paths[0] + ", " + paths[1] + " and " + paths[2],
            _ => string.Create(CultureInfo.InvariantCulture,
                $"{paths[0]}, {paths[1]}, {paths[2]} and {paths.Count - 3} more")
        };
    }
}
