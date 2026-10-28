using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     What a placement script's <c>Init</c> sets before the zone's first tick, read from its literal calls alone
///     (docs/formats/shadowkey-6r51-script-state-20261028.md section 2, R2 to R9).
/// </summary>
/// <remarks>
///     <para>
///         InitLevel calls every entity's <c>Init</c> once, in entity-list order, after every entity exists and the saved
///         state is restored, then the level script's (0x10026B9C..0x10026CB4), so Init's literal calls are the zone-load
///         state. The receiver-less calls of the Init method are taken in source order and the LAST unconditional literal of
///         each setter wins (R2's store order): <c>SetSkin(n)</c> stores (byte)n, the drawer's 0-based skin, unchecked
///         (entity case 46, 0x1006374C); <c>SetScale(n)</c> REPLACES the scale InitLevel seeded from the row (case 45,
///         0x100636E0, a 16-bit store); <c>SetModel(n)</c> selects slot (s16)n of the zone's model table (case 35,
///         0x100687E8); <c>SetName(id)</c> stores a 0-based StringTable id (case 20, 0x10068408; a string argument is
///         refused, "You must pass in an ID# now"); <c>PlayAnimation(n)</c> sets the frame to sequence n's start (case 47,
///         0x100637B8); <c>ShowEntity(false)</c> sets the hide bit the entity draw skips (case 14 passes !b to vtable +0x58,
///         0x100A2148, bit 0 of +0x60; the draw 0x10065008 returns when it is set: the draw skip read in the staging run,
///         one reader, not independently verified).
///     </para>
///     <para>
///         Stated: a conditional call is not run (noted); a non-literal SetScale (<c>SetScale(Random(206, 306))</c>, 35
///         retail) keeps the row's scale (<see cref="ScaleExpression" />); <c>PlayAnimationOffset</c> only arms a delay
///         (subclass case 5, 0x10065E90), so it shows nothing before the first tick; <c>SetIdleAnimation</c>,
///         <c>SetMob</c> and <c>SetAttachedWeapon</c> are named in <see cref="Notes" />, not applied.
///     </para>
/// </remarks>
/// <param name="Skin">The last unconditional SetSkin literal as a byte, or null.</param>
/// <param name="Scale">The last unconditional SetScale literal as s16, or null (also when a later one is not a literal).</param>
/// <param name="ScaleExpression">The text of a last SetScale that is not a literal, or null.</param>
/// <param name="Model">The last unconditional SetModel literal as s16, or null.</param>
/// <param name="NameId">The last unconditional SetName integer as u16, or null.</param>
/// <param name="NameRefusal">The game's refusal when the last SetName passes a string, or null.</param>
/// <param name="PlayAnimation">The last unconditional PlayAnimation sequence, or null.</param>
/// <param name="Hidden">Whether the last unconditional ShowEntity literal is false.</param>
/// <param name="Notes">The calls read but not applied, and the calls skipped, with their lines.</param>
internal sealed record ShadowkeyInitState(
    byte? Skin,
    short? Scale,
    string? ScaleExpression,
    short? Model,
    ushort? NameId,
    string? NameRefusal,
    int? PlayAnimation,
    bool Hidden,
    IReadOnlyList<string> Notes)
{
    /// <summary>The refusal SetName gives a string argument (0x100626C8..0x100626DC).</summary>
    public const string StringNameRefusal = "SetName() refuses a string: You must pass in an ID# now";

    /// <summary>The method InitLevel calls.</summary>
    public const string InitMethod = "Init";

    /// <summary>The setters the state reads.</summary>
    private static readonly HashSet<string> Setters = new(
        ["SetSkin", "SetScale", "SetModel", "SetName", "PlayAnimation", "ShowEntity"], StringComparer.Ordinal);

    /// <summary>The calls named but not applied.</summary>
    private static readonly HashSet<string> Recorded = new(
        ["PlayAnimationOffset", "SetIdleAnimation", "SetMob", "SetAttachedWeapon"], StringComparer.Ordinal);

    /// <summary>The state of a script with no Init method.</summary>
    public static ShadowkeyInitState None { get; } = new(null, null, null, null, null, null, null, false, []);

    /// <summary>Whether any setter is set.</summary>
    public bool SetsAnything => Skin is not null || Scale is not null || ScaleExpression is not null || Model is not null ||
                                NameId is not null || NameRefusal is not null || PlayAnimation is not null || Hidden;

    /// <summary>Reads the Init method of a parsed script (see the type remarks).</summary>
    /// <param name="script">The script.</param>
    /// <returns>The state; <see cref="None" /> plus a note when the script has no Init.</returns>
    public static ShadowkeyInitState FromScript(ShadowkeySimkinScript script)
    {
        ArgumentNullException.ThrowIfNull(script);
        if (script.Method(InitMethod) is not { } init)
        {
            return None with { Notes = ["the script has no Init member"] };
        }

        var culture = CultureInfo.InvariantCulture;
        byte? skin = null;
        short? scale = null;
        string? scaleExpression = null;
        short? model = null;
        ushort? nameId = null;
        string? nameRefusal = null;
        int? play = null;
        var hidden = false;
        var notes = new List<string>();
        foreach (var call in init.Calls.Where(static call => call.Receiver.Length == 0))
        {
            var setter = Setters.Contains(call.Method);
            if (!setter && !Recorded.Contains(call.Method))
            {
                continue;
            }

            if (call.IsConditional)
            {
                notes.Add(string.Create(culture, $"{call.Describe()} at line {call.Line} is conditional; not run"));
                continue;
            }

            if (!setter)
            {
                notes.Add(string.Create(culture, $"{call.Describe()} at line {call.Line}: read, not applied"));
                continue;
            }

            if (call.Arguments.Count == 0)
            {
                notes.Add(string.Create(culture, $"{call.Describe()} at line {call.Line} passes no argument; not run"));
                continue;
            }

            var argument = call.Arguments[0];
            var integer = argument.Kind == ShadowkeySimkinArgumentKind.Integer;
            switch (call.Method)
            {
                case "SetSkin" when integer:
                    skin = unchecked((byte)argument.Value);
                    break;
                case "SetScale" when integer:
                    scale = unchecked((short)argument.Value);
                    scaleExpression = null;
                    break;
                case "SetScale" when argument.Kind == ShadowkeySimkinArgumentKind.Expression:
                    scale = null;
                    scaleExpression = argument.Text;
                    break;
                case "SetModel" when integer:
                    model = unchecked((short)argument.Value);
                    break;
                case "SetName" when integer:
                    nameId = unchecked((ushort)argument.Value);
                    nameRefusal = null;
                    break;
                case "SetName" when argument.Kind == ShadowkeySimkinArgumentKind.String:
                    nameRefusal = StringNameRefusal;
                    break;
                case "PlayAnimation" when integer:
                    play = unchecked((int)argument.Value);
                    break;
                case "ShowEntity" when argument.Kind is ShadowkeySimkinArgumentKind.Boolean
                    or ShadowkeySimkinArgumentKind.Integer:
                    hidden = argument.Value == 0;
                    break;
                default:
                    notes.Add(string.Create(culture,
                        $"{call.Describe()} at line {call.Line}: the argument is not a literal; not run"));
                    break;
            }
        }

        return new ShadowkeyInitState(skin, scale, scaleExpression, model, nameId, nameRefusal, play, hidden,
            notes.AsReadOnly());
    }
}
