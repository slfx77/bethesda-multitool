using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>How a script asks for another zone.</summary>
internal enum ShadowkeyLoadKind
{
    /// <summary><c>LoadLevel(name)</c>.</summary>
    LoadLevel,

    /// <summary><c>ForceLoadLevel(name)</c>.</summary>
    ForceLoadLevel
}

/// <summary>
///     A <c>GetPlayer().SetCameraStart(x, y, feetZ, pitch, yaw, roll)</c> that follows a level load in the same block: the
///     pending arrival the next InitLevel copies into the camera instead of the zone's start row
///     (docs/formats/shadowkey-6r51-script-state-20261028.md section 3, R11, R13, R14).
/// </summary>
/// <param name="SourceScript">The script's path below the application directory, as the caller names it.</param>
/// <param name="Method">The method holding the call (<c>EnterZone</c>, <c>MenuQuit</c>, <c>Enter</c>).</param>
/// <param name="Line">The SetCameraStart's line.</param>
/// <param name="LoadLine">The load's line.</param>
/// <param name="Destination">The zone name the load passes, as written.</param>
/// <param name="Load">The load's kind.</param>
/// <param name="LoadReceiver">
///     The load's receiver as written: <c>Level</c> (Level case 23 / 22, Read: LoadLevel opens the LevelConfirm menu, Go
///     loads) or empty (a receiver-less call, whose dispatcher in a level script is not read; Inferred to load the same
///     way).
/// </param>
/// <param name="X">The feet x (raw 24.8, the camera's +0x94).</param>
/// <param name="Y">The feet y (+0x9C).</param>
/// <param name="Z">The FEET height, cast to s16 as InitLevel copies it (+0xA4); the eye is 650 above it.</param>
/// <param name="Pitch">The pitch (+0xA8), the fourth argument.</param>
/// <param name="Yaw">The yaw (+0xB6), the fifth argument, a binary angle 65,536 a turn.</param>
/// <param name="Roll">The roll (+0xB2), the sixth argument.</param>
/// <param name="GuardLabel">The label the enclosing <c>if( p = "label" )</c> tests, or null.</param>
/// <param name="GuardParameter">That parameter, or null.</param>
/// <param name="OuterGuards">The other enclosing conditions.</param>
internal sealed record ShadowkeyArrival(
    string SourceScript,
    string Method,
    int Line,
    int LoadLine,
    string Destination,
    ShadowkeyLoadKind Load,
    string LoadReceiver,
    int X,
    int Y,
    short Z,
    int Pitch,
    int Yaw,
    int Roll,
    string? GuardLabel,
    string? GuardParameter,
    IReadOnlyList<string> OuterGuards)
{
    /// <summary>The call that stores the pending arrival.</summary>
    public const string CameraStartMethod = "SetCameraStart";

    /// <summary>The receiver the arrivals call it on.</summary>
    public const string PlayerReceiver = "GetPlayer()";

    /// <summary>The yaw in radians, 2 pi Yaw / 65,536.</summary>
    public double YawRadians => Math.Tau * Yaw / 65_536.0;

    /// <summary>
    ///     The forward direction in raw (x, y): (sin a, cos a) (R13: against the return exit as the engine tests it, a
    ///     median 10.3 degrees over 46 arrivals; (-sin, -cos) 169.7, (cos, sin) 91.5, (sin, -cos) 80.9; premise Assumed: an
    ///     arrival faces away from the door it came through).
    /// </summary>
    public (double X, double Y) ForwardRaw => (Math.Sin(YawRadians), Math.Cos(YawRadians));

    /// <summary>
    ///     The 2D map heading, radians from map +X toward map +Y: a - pi/2 (the map point of raw (x, y) is (x, -y), so the
    ///     map direction of (sin a, cos a) is (sin a, -cos a)).
    /// </summary>
    public double MapHeading => YawRadians - Math.PI / 2;

    /// <summary>Whether the load is <c>Level.LoadLevel</c>, the one load whose LevelConfirm menu is read.</summary>
    public bool AsksToConfirm => Load == ShadowkeyLoadKind.LoadLevel &&
                                 string.Equals(LoadReceiver, "Level", StringComparison.Ordinal);

    /// <summary>
    ///     Every level load of a script with the arrival that follows it, if any: a <c>Level.LoadLevel</c>,
    ///     <c>LoadLevel</c> or <c>ForceLoadLevel</c> whose first argument is a string, paired with the first
    ///     <c>GetPlayer().SetCameraStart</c> after it in the same innermost block, before the block's next load (R14). A
    ///     SetCameraStart whose arguments do not all fold to integers is left out and named in <paramref name="notes" />.
    /// </summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="sourcePath">The script's path, carried by every load.</param>
    /// <param name="notes">The pairings left out.</param>
    /// <returns>The loads, in method then source order.</returns>
    public static IReadOnlyList<ShadowkeyLevelLoad> FindLoads(ShadowkeySimkinScript script, string sourcePath,
        out IReadOnlyList<string> notes)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(sourcePath);
        var culture = CultureInfo.InvariantCulture;
        var loads = new List<ShadowkeyLevelLoad>();
        var skipped = new List<string>();
        foreach (var method in script.Methods)
        {
            for (var i = 0; i < method.Calls.Count; i++)
            {
                var call = method.Calls[i];
                if (LoadKind(call) is not { } kind)
                {
                    continue;
                }

                var destination = call.Arguments[0].Text;
                ShadowkeyArrival? arrival = null;
                for (var j = i + 1; j < method.Calls.Count; j++)
                {
                    var later = method.Calls[j];
                    if (later.BlockId != call.BlockId)
                    {
                        continue;
                    }

                    if (LoadKind(later) is not null)
                    {
                        break;
                    }

                    if (!string.Equals(later.Method, CameraStartMethod, StringComparison.Ordinal) ||
                        !string.Equals(later.Receiver, PlayerReceiver, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (later.Arguments.Count != 6 ||
                        later.Arguments.Any(static argument => argument.Kind != ShadowkeySimkinArgumentKind.Integer))
                    {
                        skipped.Add(string.Create(culture,
                            $"{sourcePath}:{later.Line} {later.Describe()} does not pass six integer literals; left out"));
                        break;
                    }

                    var a = later.Arguments;
                    arrival = new ShadowkeyArrival(sourcePath, method.Name, later.Line, call.Line, destination, kind,
                        call.Receiver, unchecked((int)a[0].Value), unchecked((int)a[1].Value), unchecked((short)a[2].Value),
                        unchecked((int)a[3].Value), unchecked((int)a[4].Value), unchecked((int)a[5].Value),
                        call.GuardLabel, call.GuardParameter, call.OuterGuards);
                    break;
                }

                loads.Add(new ShadowkeyLevelLoad(sourcePath, method.Name, call.Line, destination, kind, call.Receiver,
                    call.GuardLabel, call.GuardParameter, call.OuterGuards, arrival));
            }
        }

        notes = skipped.AsReadOnly();
        return loads.AsReadOnly();
    }

    /// <summary>The arrivals of a script (<see cref="FindLoads" />, the loads that set one).</summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="sourcePath">The script's path.</param>
    /// <returns>The arrivals, in method then source order.</returns>
    public static IReadOnlyList<ShadowkeyArrival> Find(ShadowkeySimkinScript script, string sourcePath)
    {
        return FindLoads(script, sourcePath, out _).Select(static load => load.Arrival).OfType<ShadowkeyArrival>()
            .ToList().AsReadOnly();
    }

    /// <summary>A short description for the Inspection panel.</summary>
    public string Describe()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"feet ({X}, {Y}, {Z}), eye {Z + 650}, yaw {Yaw} ({Math.Round(Yaw * 360.0 / 65_536, 3)} degrees)");
    }

    private static ShadowkeyLoadKind? LoadKind(ShadowkeySimkinCall call)
    {
        if (call.Arguments.Count == 0 || call.Arguments[0].Kind != ShadowkeySimkinArgumentKind.String ||
            (call.Receiver.Length != 0 && !string.Equals(call.Receiver, "Level", StringComparison.Ordinal)))
        {
            return null;
        }

        return call.Method switch
        {
            "LoadLevel" => ShadowkeyLoadKind.LoadLevel,
            "ForceLoadLevel" => ShadowkeyLoadKind.ForceLoadLevel,
            _ => null
        };
    }
}

/// <summary>One level load of a script, with the arrival that follows it (<see cref="ShadowkeyArrival.FindLoads" />).</summary>
/// <param name="SourceScript">The script's path.</param>
/// <param name="Method">The method holding the load.</param>
/// <param name="Line">The load's line.</param>
/// <param name="Destination">The zone name the load passes, as written.</param>
/// <param name="Load">The load's kind.</param>
/// <param name="Receiver">The load's receiver (<c>Level</c> or empty).</param>
/// <param name="GuardLabel">The label the enclosing <c>if( p = "label" )</c> tests, or null.</param>
/// <param name="GuardParameter">That parameter, or null.</param>
/// <param name="OuterGuards">The other enclosing conditions.</param>
/// <param name="Arrival">The arrival the load sets, or null (the destination opens at its start row).</param>
internal sealed record ShadowkeyLevelLoad(
    string SourceScript,
    string Method,
    int Line,
    string Destination,
    ShadowkeyLoadKind Load,
    string Receiver,
    string? GuardLabel,
    string? GuardParameter,
    IReadOnlyList<string> OuterGuards,
    ShadowkeyArrival? Arrival);
