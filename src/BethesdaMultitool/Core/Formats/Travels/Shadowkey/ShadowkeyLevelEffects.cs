using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>What became of one Level.CreateEffect call of a level script's Init.</summary>
internal enum ShadowkeyEffectCallStatus
{
    /// <summary>
    ///     Unconditional, receiver Level, ten decimal integer literals (or sums or differences of them): the call is placed
    ///     with known values.
    /// </summary>
    Read,

    /// <summary>Inside a conditional block: not placed (the view is the zone at load and no condition is evaluated).</summary>
    Conditional,

    /// <summary>Fewer than ten arguments: what <c>6r51.app</c> does with them is not read.</summary>
    TooFewArguments,

    /// <summary>
    ///     One of the first ten arguments is not a decimal integer literal or a sum or difference of them (what the
    ///     reader folds): its value is not known.
    /// </summary>
    NotLiteral
}

/// <summary>
///     One Level.CreateEffect call of a level script's Init, as written (claim C9 of the billboard reading:
///     Level.CreateEffect(first, last, mode, x, y, z, rate, life, kx, ky)). The values are cast as the game stores them:
///     first, last, x, y, rate, life, kx and ky as 32-bit values, mode and z as signed 16-bit values; a value that is not
///     known is 0.
/// </summary>
/// <param name="Ordinal">Its index among the Init's Level.CreateEffect calls, in source order, from 0.</param>
/// <param name="Line">The 1-based line of the call.</param>
/// <param name="Text">The call as written (<see cref="ShadowkeySimkinCall.Describe" />).</param>
/// <param name="Status">What became of the call.</param>
/// <param name="Problem">The sentence of a status other than <see cref="ShadowkeyEffectCallStatus.Read" />, or null.</param>
/// <param name="First">The first frame, a <c>global.spr</c> slot.</param>
/// <param name="Last">The last frame.</param>
/// <param name="Mode">The blend mode (16 bits, signed).</param>
/// <param name="X">The x in zone units (256 a tile).</param>
/// <param name="Y">The row coordinate in zone units, not flipped.</param>
/// <param name="Z">The height in zone units (stored as 16 bits, read signed).</param>
/// <param name="Rate">The rate; the frame step is rate x 15.</param>
/// <param name="Life">The life; the lifetime is life x 15, and 0 makes the effect immortal.</param>
/// <param name="FactorX">The width factor kx.</param>
/// <param name="FactorY">The height factor ky.</param>
/// <param name="HasFrames">Arguments 0 and 1 (first, last) exist and are decimal integer literals (or sums of them).</param>
/// <param name="HasPlace">
///     Arguments 3 and 4 (x, y) exist and are decimal integer literals (or sums of them): the call has a map position.
/// </param>
/// <param name="ExtraArguments">The arguments after the tenth, which the method does not take.</param>
internal sealed record ShadowkeyEffectCall(
    int Ordinal,
    int Line,
    string Text,
    ShadowkeyEffectCallStatus Status,
    string? Problem,
    int First,
    int Last,
    short Mode,
    int X,
    int Y,
    short Z,
    int Rate,
    int Life,
    int FactorX,
    int FactorY,
    bool HasFrames,
    bool HasPlace,
    int ExtraArguments)
{
    /// <summary>
    ///     Whether all ten arguments exist and are decimal integer literals (or sums or differences of them), so every
    ///     value above is the call's own; false when one is missing or not such a literal (it is then 0 above), whatever
    ///     the status.
    /// </summary>
    public bool HasAllValues { get; init; } = true;
}

/// <summary>
///     The effects a zone's level script creates in its Init, read from its literal calls alone
///     (docs/formats/reference/shadowkey.md, BILLBOARDS): InitLevel runs the level script's Init once after every entity
///     exists and before the first tick, so those calls are the only billboards a zone holds when it opens; no zone file
///     places one.
/// </summary>
/// <remarks>
///     <para>
///         Read: every call of the Init member whose method is <c>CreateEffect</c> (ordinal) and whose receiver is
///         <c>Level</c> (ordinal) becomes a <see cref="ShadowkeyEffectCall" />, conditional, short or non-literal ones
///         included with their status, up to <see cref="MaximumCalls" />. Named in <see cref="Notes" /> and never placed: a
///         CreateEffect call with another receiver (the empty one, a brace-less <c>if</c> or <c>else</c> the reader joins
///         to the receiver, another case), a method spelled like CreateEffect in another case (whether Simkin folds case
///         is not read), a call of one of <see cref="OtherCreators" /> (it needs the calling entity or exists only in
///         play), and the CreateEffect calls of other members (they run only in play). At most
///         <see cref="MaximumNotes" /> notes.
///     </para>
///     <para>
///         Retail (the tree's reader over the install): 13 calls, crypt1 8 and twilite 5, all in Init, unconditional,
///         receiver Level, ten integers; every one of the 21 level scripts parses and has an Init; the other five
///         creating methods occur in none of the retail install's 1,535 scripts (a text search of every file).
///     </para>
/// </remarks>
/// <param name="Script">The level script's spelling, or null when the install holds none.</param>
/// <param name="Unread">Why the script was not read (no script, not parsed), or null.</param>
/// <param name="NoInit">The script was parsed and has no Init member, so it runs nothing when the zone opens.</param>
/// <param name="Calls">The Init's Level.CreateEffect calls, in source order.</param>
/// <param name="Notes">What was named and not placed, at most <see cref="MaximumNotes" />.</param>
internal sealed record ShadowkeyLevelEffects(
    string? Script,
    string? Unread,
    bool NoInit,
    IReadOnlyList<ShadowkeyEffectCall> Calls,
    IReadOnlyList<string> Notes)
{
    /// <summary>The one label of the 2D layer, the legend category and the 3D layer set.</summary>
    public const string Label = "Effects at load";

    /// <summary>The receiver of a call that creates an effect at load.</summary>
    public const string Receiver = "Level";

    /// <summary>The method that creates an effect at load.</summary>
    public const string Method = "CreateEffect";

    /// <summary>The arguments Level.CreateEffect takes.</summary>
    public const int ArgumentCount = 10;

    /// <summary>The most calls read from one Init.</summary>
    public const int MaximumCalls = 1024;

    /// <summary>The most notes kept.</summary>
    public const int MaximumNotes = 16;

    /// <summary>The other script methods that create a billboard; none places one at load.</summary>
    public static IReadOnlyList<string> OtherCreators { get; } =
        ["CreateSprite", "DoFireExplosionEffect", "CreateProjectile", "AttachEffect", "SetSpriteAttach"];

    /// <summary>The effects of a zone whose install holds no level script.</summary>
    /// <param name="stem">The zone's stem.</param>
    /// <returns>No call, with the reason.</returns>
    public static ShadowkeyLevelEffects Absent(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return new ShadowkeyLevelEffects(null, "the install holds no level script " + stem + ".s", false, [], []);
    }

    /// <summary>Reads a level script's Init (see the type remarks).</summary>
    /// <param name="script">The parsed (or unparsed) level script.</param>
    /// <param name="sourcePath">The script's spelling, for the texts.</param>
    /// <returns>The effects.</returns>
    public static ShadowkeyLevelEffects FromScript(ShadowkeySimkinScript script, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(sourcePath);
        if (!script.IsParsed)
        {
            return new ShadowkeyLevelEffects(sourcePath,
                "the level script " + sourcePath + " yields no method (" + (script.Refusal ?? "not parsed") + ")", false,
                [], []);
        }

        var init = script.Method(ShadowkeyInitState.InitMethod);
        var calls = new List<ShadowkeyEffectCall>();
        var callNotes = new List<string>();
        var past = 0;
        if (init is not null)
        {
            foreach (var call in init.Calls)
            {
                if (string.Equals(call.Method, Method, StringComparison.Ordinal))
                {
                    if (!string.Equals(call.Receiver, Receiver, StringComparison.Ordinal))
                    {
                        callNotes.Add(string.Create(CultureInfo.InvariantCulture,
                            $"line {call.Line}: {call.Describe()} is not placed: its receiver is '{call.Receiver}', not " +
                            $"Level (a receiver-less CreateEffect's dispatcher in a level script is not read)"));
                    }
                    else if (calls.Count >= MaximumCalls)
                    {
                        past++;
                    }
                    else
                    {
                        calls.Add(Read(call, calls.Count));
                    }
                }
                else if (string.Equals(call.Method, Method, StringComparison.OrdinalIgnoreCase))
                {
                    callNotes.Add(string.Create(CultureInfo.InvariantCulture,
                        $"line {call.Line}: {call.Describe()} is not placed: the method is spelled '{call.Method}', not " +
                        $"CreateEffect (whether Simkin folds case is not read)"));
                }
                else if (OtherCreators.Contains(call.Method, StringComparer.Ordinal))
                {
                    callNotes.Add(string.Create(CultureInfo.InvariantCulture,
                        $"line {call.Line}: {call.Describe()} creates a billboard the view does not place (it needs " +
                        $"the calling entity or exists only in play)"));
                }
            }
        }

        var tail = new List<string>(2);
        if (past > 0)
        {
            tail.Add(string.Create(CultureInfo.InvariantCulture,
                $"{past} more Level.CreateEffect calls are past the reader's budget of 1,024"));
        }

        var outside = script.Methods.Where(method => !ReferenceEquals(method, init))
            .Sum(static method => method.Calls.Count(static call =>
                string.Equals(call.Method, Method, StringComparison.Ordinal)));
        if (outside > 0)
        {
            tail.Add(outside == 1
                ? "1 CreateEffect call outside Init runs only in play"
                : string.Create(CultureInfo.InvariantCulture, $"{outside} CreateEffect calls outside Init run only in play"));
        }

        return new ShadowkeyLevelEffects(sourcePath, null, init is null, calls.AsReadOnly(),
            BoundNotes(callNotes, tail).AsReadOnly());
    }

    /// <summary>
    ///     The notes, at most <see cref="MaximumNotes" />: the per-call notes of Init in source order, then the budget and
    ///     outside-Init notes; when the per-call notes do not fit, the last kept one says how many are named in no note.
    /// </summary>
    private static List<string> BoundNotes(List<string> callNotes, List<string> tail)
    {
        var room = MaximumNotes - tail.Count;
        var notes = new List<string>(MaximumNotes);
        if (callNotes.Count <= room)
        {
            notes.AddRange(callNotes);
        }
        else
        {
            notes.AddRange(callNotes.Take(room - 1));
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"and {callNotes.Count - (room - 1)} more calls of Init are named in no note"));
        }

        notes.AddRange(tail);
        return notes;
    }

    /// <summary>One Level.CreateEffect call with its status (the first that applies) and its values as stored.</summary>
    private static ShadowkeyEffectCall Read(ShadowkeySimkinCall call, int ordinal)
    {
        var arguments = call.Arguments;
        ShadowkeyEffectCallStatus status;
        string? problem = null;
        if (call.IsConditional)
        {
            status = ShadowkeyEffectCallStatus.Conditional;
            problem = "the call is inside a conditional block; it is not placed: the view is the zone at load and no " +
                      "condition is evaluated";
        }
        else if (arguments.Count < ArgumentCount)
        {
            status = ShadowkeyEffectCallStatus.TooFewArguments;
            problem = string.Create(CultureInfo.InvariantCulture,
                $"the call passes {arguments.Count} arguments; Level.CreateEffect takes ten (first, last, mode, x, y, " +
                $"z, rate, life, kx, ky) and what 6r51.app does with fewer is not read");
        }
        else
        {
            status = ShadowkeyEffectCallStatus.Read;
            for (var index = 0; index < ArgumentCount; index++)
            {
                if (!IsInteger(arguments, index))
                {
                    status = ShadowkeyEffectCallStatus.NotLiteral;
                    problem = string.Create(CultureInfo.InvariantCulture,
                        $"argument {index + 1} of ten ({arguments[index]}) is not a decimal integer literal or a sum or " +
                        $"difference of them; its value is not known");
                    break;
                }
            }
        }

        var known = arguments.Count >= ArgumentCount;
        for (var argument = 0; known && argument < ArgumentCount; argument++)
        {
            known = IsInteger(arguments, argument);
        }

        return new ShadowkeyEffectCall(
            ordinal,
            call.Line,
            call.Describe(),
            status,
            problem,
            unchecked((int)Value(arguments, 0)),
            unchecked((int)Value(arguments, 1)),
            unchecked((short)Value(arguments, 2)),
            unchecked((int)Value(arguments, 3)),
            unchecked((int)Value(arguments, 4)),
            unchecked((short)Value(arguments, 5)),
            unchecked((int)Value(arguments, 6)),
            unchecked((int)Value(arguments, 7)),
            unchecked((int)Value(arguments, 8)),
            unchecked((int)Value(arguments, 9)),
            IsInteger(arguments, 0) && IsInteger(arguments, 1),
            IsInteger(arguments, 3) && IsInteger(arguments, 4),
            Math.Max(0, arguments.Count - ArgumentCount))
        {
            HasAllValues = known
        };
    }

    /// <summary>
    ///     Whether argument <paramref name="index" /> exists and the reader folded it: a decimal integer literal, or a sum
    ///     or difference of them.
    /// </summary>
    private static bool IsInteger(IReadOnlyList<ShadowkeySimkinArgument> arguments, int index)
    {
        return index < arguments.Count && arguments[index].Kind == ShadowkeySimkinArgumentKind.Integer;
    }

    /// <summary>Argument <paramref name="index" />'s folded value, or 0 when it is missing or not folded.</summary>
    private static long Value(IReadOnlyList<ShadowkeySimkinArgument> arguments, int index)
    {
        return IsInteger(arguments, index) ? arguments[index].Value : 0;
    }
}
