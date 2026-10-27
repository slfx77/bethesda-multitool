namespace BethesdaMultitool.Core.Formats.FaceGen.Tri;

/// <summary>Selects the TRI morph that an engine facial channel drives, under an explicitly named policy.</summary>
/// <remarks>
///     <para>
///         Names compare the way the engine's constructor does (Shared docs/m5-lip-clock-binding.md:119-121): ASCII
///         case-insensitive and exact in length, over the morph label without its terminal NUL. Only ASCII letters
///         fold; every other character must match exactly. Morph labels are Latin-1 text, one character per source
///         byte, so comparing the text compares the bytes. Candidates come from both morph families in source order
///         (differential first), so a name present in both families is as ambiguous as any other duplicate.
///     </para>
///     <para>
///         <see cref="Fallout3NewVegasEeCompatibility" /> is the documented bug-compatible repair for the shipped
///         Fallout 3/New Vegas TRI files, which spell the engine's Eee channel as Ee (spec lines 130-139). It is a
///         naming choice, not proof that the engine aliases the two names. The document is never modified:
///         <see cref="TriDocument.ResolveMorph" /> stays exact, and the selected morph keeps its family and index.
///         Fallout head transform tracks use a separate motion path. Original Skyrim LE also resolves the three
///         head names through its TRI binding; the caller selects that source-specific policy.
///     </para>
/// </remarks>
public sealed class FaceGenMorphNamePolicy
{
    /// <summary>The engine phoneme channel the repair applies to.</summary>
    public const string CanonicalEeeChannel = "Eee";

    /// <summary>The raw spelling the shipped Fallout 3/New Vegas TRI files use for the Eee channel.</summary>
    public const string RawEeSpelling = "Ee";

    /// <summary>Creates one of the two named policies.</summary>
    private FaceGenMorphNamePolicy(string name, bool repairsEeSpelling)
    {
        Name = name;
        RepairsEeSpelling = repairsEeSpelling;
    }

    /// <summary>Matches only the engine channel's own spelling; the explicit policy for inspection.</summary>
    public static FaceGenMorphNamePolicy ExactSource { get; } = new("ExactSource", false);

    /// <summary>
    ///     Also maps the Eee channel to a single raw Ee morph when no canonical Eee exists. A unique canonical Eee
    ///     wins and every raw Ee candidate is reported as a conflict; several canonical candidates are ambiguous and
    ///     never fall back to Ee; several Ee candidates without a canonical one are ambiguous.
    /// </summary>
    public static FaceGenMorphNamePolicy Fallout3NewVegasEeCompatibility { get; } =
        new("Fallout3NewVegasEeCompatibility", true);

    /// <summary>The stable policy name, for reports.</summary>
    public string Name { get; }

    /// <summary>Whether the engine's Eee channel may bind a raw Ee morph.</summary>
    public bool RepairsEeSpelling { get; }

    /// <summary>Resolves one engine channel against every morph label in the document.</summary>
    /// <param name="document">The source TRI document; it is read, never changed.</param>
    /// <param name="engineChannel">A non-empty printable-ASCII engine channel name such as Aah or BlinkLeft.</param>
    /// <returns>A mapped, missing or ambiguous outcome that keeps every candidate visible.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The channel name is empty or not printable ASCII.</exception>
    public FaceGenMorphNameResolution Resolve(TriDocument document, string engineChannel)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(engineChannel);
        if (engineChannel.Length == 0 || !IsPrintableAscii(engineChannel))
        {
            throw new ArgumentException("An engine facial channel name must be non-empty printable ASCII.",
                nameof(engineChannel));
        }

        var canonical = FindCandidates(document, engineChannel);
        var compatibility = RepairsEeSpelling && NamesMatch(engineChannel, CanonicalEeeChannel)
            ? FindCandidates(document, RawEeSpelling)
            : Array.Empty<TriMorphReference>();
        if (canonical.Length == 1)
        {
            var reason = compatibility.Length == 0
                ? "One morph carries the channel name."
                : "The canonical Eee morph wins; every raw Ee morph is reported as a conflict.";
            return new FaceGenMorphNameResolution(engineChannel, this, FaceGenMorphNameStatus.Mapped, canonical[0],
                canonical, compatibility, reason);
        }

        if (canonical.Length > 1)
        {
            return new FaceGenMorphNameResolution(engineChannel, this, FaceGenMorphNameStatus.Ambiguous, null,
                canonical, compatibility, "Several morphs carry the channel name; none is selected and Ee is never a fallback.");
        }

        if (compatibility.Length == 1)
        {
            return new FaceGenMorphNameResolution(engineChannel, this, FaceGenMorphNameStatus.Mapped, compatibility[0],
                canonical, compatibility, "No canonical Eee exists; the single raw Ee morph is used by the documented repair.");
        }

        if (compatibility.Length > 1)
        {
            return new FaceGenMorphNameResolution(engineChannel, this, FaceGenMorphNameStatus.Ambiguous, null,
                canonical, compatibility, "No canonical Eee exists and several raw Ee morphs qualify; none is selected.");
        }

        return new FaceGenMorphNameResolution(engineChannel, this, FaceGenMorphNameStatus.Missing, null,
            canonical, compatibility, "No morph carries the channel name.");
    }

    /// <summary>Compares the way the engine does: exact length, ASCII letters folded, every other character exact.</summary>
    internal static bool NamesMatch(string label, string name)
    {
        if (label.Length != name.Length)
        {
            return false;
        }

        for (var index = 0; index < label.Length; index++)
        {
            if (FoldAscii(label[index]) != FoldAscii(name[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Collects matching morphs from both families in source order.</summary>
    private static TriMorphReference[] FindCandidates(TriDocument document, string name)
    {
        var result = new List<TriMorphReference>();
        for (var index = 0; index < document.DifferentialMorphs.Count; index++)
        {
            if (NamesMatch(document.DifferentialMorphs[index].Label.Text, name))
            {
                result.Add(new TriMorphReference(TriMorphKind.Differential, index));
            }
        }

        for (var index = 0; index < document.StatisticalMorphs.Count; index++)
        {
            if (NamesMatch(document.StatisticalMorphs[index].Label.Text, name))
            {
                result.Add(new TriMorphReference(TriMorphKind.Statistical, index));
            }
        }

        return result.ToArray();
    }

    /// <summary>Lower-cases A to Z only; every other character is returned unchanged.</summary>
    private static char FoldAscii(char value) => value is >= 'A' and <= 'Z' ? (char)(value + ('a' - 'A')) : value;

    /// <summary>Accepts the printable ASCII range, which also excludes NUL.</summary>
    private static bool IsPrintableAscii(string value)
    {
        foreach (var character in value)
        {
            if (character is < ' ' or > '~')
            {
                return false;
            }
        }

        return true;
    }
}
