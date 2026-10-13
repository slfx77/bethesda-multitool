using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>Where a level's static vertex alpha (<see cref="BosLevelAmbient.Alpha" />) comes from.</summary>
internal enum BosLevelAmbientSource
{
    /// <summary>The level record's <c>+0xD3</c>, which the level start copies into the level object.</summary>
    Record,

    /// <summary>A start-up script's <c>setGlobalAmbient</c> call that overwrites it (<see cref="BosLevelAmbient.Scripts" />).</summary>
    StartScript
}

/// <summary>The four bytes a <c>setGlobalAmbient</c> call writes (R, G, B, A; 0x80 = 1.0).</summary>
/// <param name="Red">R.</param>
/// <param name="Green">G.</param>
/// <param name="Blue">B.</param>
/// <param name="Alpha">A, the static vertex alpha.</param>
internal readonly record struct BosLevelAmbientColor(byte Red, byte Green, byte Blue, byte Alpha);

/// <summary>
///     One retail level whose start-up scripts write the global ambient, or would under a condition a first visit does
///     not meet, with where the call is (see <see cref="BosLevelAmbient" />'s remarks for the reads and the address
///     convention).
/// </summary>
/// <param name="LongName">The level's long name: the level record's key is its name hash (spec 1.5).</param>
/// <param name="RecordAlpha">The <c>+0xD3</c> byte the retail level record holds (the same on both consoles).</param>
/// <param name="Value">The R, G, B and A the call writes, at the point of the start-up the static state takes.</param>
/// <param name="Applied">
///     True when the first-visit static state takes <paramref name="Value" />; false when a condition a first visit does
///     not meet gates the call, or when the write is dead (a <c>preStart</c> write, which the record copy that follows it
///     overwrites). The value is then only the stated alternative.
/// </param>
/// <param name="Calls">The script functions, from the level's <c>start</c> (or <c>preStart</c>) to the call.</param>
/// <param name="Condition">What the call waits for or is gated by, read, and which point the static state takes.</param>
/// <param name="Sites">The call's AMX code site(s) (PS2; the Xbox's are the same unless stated) and related writes.</param>
internal sealed record BosLevelAmbientScript(
    string LongName,
    byte RecordAlpha,
    BosLevelAmbientColor Value,
    bool Applied,
    string Calls,
    string Condition,
    string Sites)
{
    /// <summary>The level record key the entry applies to: the name hash of <see cref="LongName" />.</summary>
    public uint Key => BosNameHash.Compute(LongName);

    /// <summary>The provenance in one line: calls, condition and sites.</summary>
    public string Evidence => Calls + "; " + Condition + "; " + Sites;
}

/// <summary>
///     A level's static global ambient: the level record's <c>+0xD0..+0xD3</c> (R, G, B, A; 0x80 = 1.0) and the ambient
///     the world draws with at the start of play: the vertex alpha Af, which is the record's <c>+0xD3</c> unless the
///     level's own start-up script overwrites it (<see cref="Scripts" />), and the start-up vertex color, reported only.
/// </summary>
/// <remarks>
///     <para>
///         ⚑ Read (<see cref="EngineEvidence" />): the level start runs the script's <c>preStart</c>, copies the
///         record's four bytes into the level object and then queues the level script's <c>start</c>; the native
///         <c>setGlobalAmbient</c> overwrites them. Af is the alpha byte; every world vertex carries Af plus the point
///         lights' alpha times their attenuation (the ambient slot's alpha is always written as 0), clamped to 255
///         (V-ALPHA, read and emulated; V-LIGHT re-derived the vertex formula, alpha without the record's
///         <c>+0xC0</c> term).
///     </para>
///     <para>
///         ⚑ The static scene is a FIRST visit, single player, once its start-up scripts have settled (V-LIGHT verifier
///         2026-10-13, TestOutput/bos-vlight-verify-20261012, out/start_state.json and out/amx_start_listings.txt; the
///         V-ALPHA verifier's out/amxamb.txt). <c>start</c> is re-run each tick until it returns -1, getTimer is the
///         entry's run counter from 0 and getv on an unset variable is 0 (V-LIGHT, read). The table holds every level
///         whose start-up writes the ambient: eleven applied (DOCKS_1, DOCKS_2, DOCKS_3 and MILL_2 change A to 0x80; the
///         other seven write A unchanged and only move the vertex color), three gated by a condition a first visit does
///         not meet (CRATER_1, CRATER_2, VTWAREHOUSE_1) and two dead <c>preStart</c> writes (CARB_1a, CARB_6). Where a
///         start-up value is reached only after a delay the steady in-play value is taken: MILL_2 at its timer 10,
///         MILL_BOSS after its intro cutscene, and CARB_5's ambient RAMP at its end (A is 0x80 at every point of it).
///     </para>
///     <para>
///         ⚑ Reconciled (S10 scratch/scripts/reconcile_vlight.py, out/reconcile_vlight.txt): the table's static state
///         equals V-LIGHT's first-visit B on all 54 PS2 and 53 Xbox levels but CARB_5, whose B V-LIGHT leaves at the
///         record (128, 128, 128, 0x80) with the ramp stated beside it, where the table takes the ramp's end (126, 126,
///         126, 0x80); A is equal there too, so Af is V-LIGHT's start A on every level, and no Af changed from the
///         V-ALPHA rule. The records' <c>+0xD0..+0xD3</c> are identical on both consoles, and so are the table levels'
///         scripts but DOCKS_1's, which makes the same calls 28 bytes later.
///     </para>
///     <para>
///         ⚠ AMX code offsets: a SITE is the <c>SYSREQ.C</c> operand cell of the <c>setGlobalAmbient</c> call, as the
///         V-ALPHA verifier's amxamb.txt lists it; every other offset is an instruction's opcode as V-LIGHT's
///         amx_start_listings.txt prints it (an operand sits 4 bytes after its opcode).
///     </para>
///     <para>
///         ⚠ Identity is the level record's KEY (the name hash of the long name, the value the engine finds the record
///         by), never the directory code or a path. A matching key whose record holds another <c>+0xD3</c> than the
///         verified retail record still takes an applied entry's A, and <see cref="RecordMatchesScript" /> reports it.
///     </para>
/// </remarks>
internal sealed class BosLevelAmbient
{
    /// <summary>Offset of R in the level record; G, B and A follow.</summary>
    public const int ColorOffset = 0xD0;

    /// <summary>Offset of A, the static vertex alpha.</summary>
    public const int AlphaOffset = 0xD3;

    /// <summary>The GS unit (0x80 = 1.0) the four bytes are scaled by.</summary>
    public const byte Unit = 0x80;

    /// <summary>The engine reads behind the rule.</summary>
    public const string EngineEvidence =
        "SLUS_205.39 (read): the level start 0x001719A8 runs the script's preStart at once (0x00171A98), copies the level " +
        "record's +0xD0..+0xD3 into the level object's +0x134 (0x00171B6C) and then queues start (0x00171B7C via " +
        "0x001966B8; a save load queues load instead and restores +0x134 from the save); the AMX native setGlobalAmbient " +
        "(0x00123BC8, native table entry 0x001DC244) packs R | G << 8 | B << 16 | A << 24 into +0x134, its only other " +
        "writer; 0x0016ED00 writes +0x134 into VU1 qword 1020 every frame, and VU1 programs 70 and 72 add the point " +
        "lights' color times their attenuation and store the sum, clamped to 255, as RGBAQ (V-ALPHA 2026-10-12, " +
        "investigator and independent verifier; emulated). The script runner 0x001964A0 re-runs a queued start each " +
        "tick until it returns -1 (V-LIGHT verifier 2026-10-13, read). Xbox: world.xvu takes c[15] = +0x134 bytes / 256 " +
        "(0x0007533B, read); the Xbox level start and native are Assumed to match the PS2's";

    private static readonly BosLevelAmbientScript[] KnownScripts =
    [
        new("DOCKS_1", 0x64, new BosLevelAmbientColor(90, 90, 130, Unit), true,
            "DCKS_1: start queues initWorld (its name pushed at 0x0A270; Xbox 0x0A28C), which calls setGlobalAmbient(R, " +
            "G, B, 0x80) with R, G, B the variables preStart stores as 90, 90, 130 (PS2 STOR at 0x0A6D8, 0x0A6F4, " +
            "0x0A710)",
            "unconditional: initWorld writes once its own state counter reaches 5 (getScriptState at 0x0A048)",
            "site 0x0A10C (Xbox 0x0A128); event_Lightning1 flashes (250, 250, 250, 0x80) and restores it (0x0B628, " +
            "0x0B698, 0x0B724)"),
        new("DOCKS_2", 0x64, new BosLevelAmbientColor(90, 90, 130, Unit), true,
            "DCKS_2: start calls setGlobalAmbient(90, 90, 130, 0x80)",
            "unconditional, on start's first run",
            "site 0x0487C; lightningStrike flashes (250, 250, 250, 0x80) and restores it (0x0A558, 0x0A5C8, 0x0A654)"),
        new("DOCKS_3", 0x64, new BosLevelAmbientColor(90, 90, 130, Unit), true,
            "DCKS_3: start (and load) call setGlobalAmbient(90, 90, 130, 0x80)",
            "unconditional, at start's run counter 10 (getTimer, EQ.C at 0x1D00C)",
            "site 0x1D25C, load 0x1D5B8; lightningStrike flashes (250, 250, 250, 0x80) and restores it (0x18CD4, " +
            "0x18D88, 0x18E58)"),
        new("DOCKS_BOSS", 0x80, new BosLevelAmbientColor(90, 90, 130, Unit), true,
            "DCKS_B: start (and load) call setGlobalAmbient(90, 90, 130, 0x80)",
            "unconditional, at start's run counter 5 (getTimer, EQ.C at 0x09AC8); A as the record's",
            "site 0x09C98, load 0x0A1E4; lightningStrike flashes (250, 250, 250, 0x80) and restores it (0x0800C, " +
            "0x080C0, 0x08190)"),
        new("MILL_2", 0x6E, new BosLevelAmbientColor(80, 90, 74, Unit), true,
            "MILL_2: start and load queue call_START (its name pushed at 0x0ABE8, load 0x0B014), which calls " +
            "setGlobalAmbient(80, 90, 74, 0x80)",
            "at call_START's run counter 10 (getTimer, EQ.C at 0x0AC54): the steady in-play value is taken, the " +
            "record's 0x6E holding only until then",
            "site 0x0ADD4"),
        new("MILL_BOSS", 0x6E, new BosLevelAmbientColor(85, 95, 100, 0x6E), true,
            "MILL_B: start plays the intro scene_mov1f.cut with the post-script cutscenePost (playCutscenePost at " +
            "0x0AD28), which queues makeLight (callScript at 0x0B944), which calls setGlobalAmbient(85, 95, 100, 0x6E)",
            "start plays the cutscene at its run counter 10 (getTimer, EQ.C at 0x0ACA4), unconditionally; makeLight " +
            "writes at its run counter 120 (EQ.C at 0x0BB00): the post-cutscene steady in-play value is taken, the " +
            "record's (60, 70, 75) holding only during the intro; A as the record's",
            "site 0x0BB74; resetLight writes the same value (0x0C7EC); lightning, event_Lightning1 and event_Lightning2 " +
            "flash it (0x0CA20 to 0x0D2B4)"),
        new("BRIDGE_2", 0x80, new BosLevelAmbientColor(180, 140, 120, Unit), true,
            "BRDG_2: start calls setGlobalAmbient(180, 140, 120, 0x80)",
            "unconditional, on start's first run; A as the record's",
            "site 0x04588"),
        new("RUINS_2", 0x80, new BosLevelAmbientColor(85, 85, 85, Unit), true,
            "RINS_2: start calls setGlobalAmbient(85, 85, 85, 0x80)",
            "unconditional, at start's run counter 10 (getTimer, EQ.C at 0x0413C); A as the record's",
            "site 0x041D4; a save load writes (50, 10, 10, 0x80) instead (0x04518), and so does the theBigHitAgain " +
            "event (0x05E24)"),
        new("VTWAREHOUSE_BOSS", 0x80, new BosLevelAmbientColor(95, 95, 102, Unit), true,
            "VTWR_B: start calls setGlobalAmbient(R, G, B, A) from its data cells: R, G, B = cells 4780, 4784, 4788 plus " +
            "cell 4796 (25 + 70, 25 + 70, 32 + 70), A = cell 4792 (128), as the data segment stores them on both " +
            "consoles (S10 reconcile_vlight.py)",
            "unconditional; A as the record's",
            "site 0x0E8B4"),
        new("RESIDENCE_3", 0x64, new BosLevelAmbientColor(30, 30, 40, 0x64), true,
            "RESD_3: start calls setGlobalAmbient(30, 30, 40, 0x64) and setWorldSpotLight(\"world_light_MILL_3\") when " +
            "getv(\"edison\") is 0, setGlobalAmbient(128, 128, 128, 0x64) when it is 1",
            "a first visit reads edison as 0 (unset; only RESD_3's Power sets it), so the first branch is taken " +
            "(JNEQ at 0x0907C); A as the record's either way",
            "site 0x090BC, the edison == 1 branch 0x09170; Power ramps it to (128, 128, 128, 0x80) in nine writes " +
            "(0x0B2D4 to 0x0B6EC), an event"),
        new("CARB_5", 0x80, new BosLevelAmbientColor(126, 126, 126, Unit), true,
            "CRB_5: start calls initLights (callScript at 0x0BB48) while getv(\"ali_stepcount\") is 0 (0x0BAF0); " +
            "initLights sets the ambient variables to 750,000, 500,000, 450,000 and queues ali_mainLoop, which every 362 " +
            "script ticks adds 10,600, 15,600, 16,600 (ali_addv) and calls ali_setLights: setGlobalAmbient(R / 10,000, " +
            "G / 10,000, B / 10,000, 128), A the constant at 0x0B110",
            "a RAMP: ali_mainLoop steps while ali_stepcount is below 50 (JSGRTR at 0x0B830), 49 steps, from (76, 51, 46) " +
            "at the first step (tick ~2) to (126, 126, 126) at the last, 17,376 ticks later; the ramp's END is taken as " +
            "the steady in-play state (the record's (128, 128, 128) holds only until the first step); A is 0x80 at " +
            "every step and on the record, so Af is the same at every point of the ramp",
            "site 0x0B158; setOldLights (75, 50, 45, 0x80) and setNewLights (128, 128, 128, 0x80) are not on the " +
            "start-up path (0x0B5F0, 0x0B710)"),
        new("CRATER_1", 0x80, new BosLevelAmbientColor(60, 50, 45, Unit), false,
            "CRTR_1: start calls setGlobalAmbient(60, 50, 45, 0x80)",
            "only when getv(\"quest_crater_mayor\") is 3 (EQ.C at 0x0ACD8), which CRTR_B's bossDead sets; preStart " +
            "sets it to 1 when it is below 1, so a first visit keeps the record",
            "site 0x0AD20"),
        new("CRATER_2", 0x64, new BosLevelAmbientColor(30, 30, 45, Unit), false,
            "CRTR_2: start calls setGlobalAmbient(30, 30, 45, 0x80) and kills light1 to light12",
            "only when getv(\"quest_crater_mayor\") is 3 (EQ.C at 0x04390), which a first visit does not meet: the " +
            "record's 0x64 stays and 0x80 is the alternative",
            "site 0x043D8"),
        new("VTWAREHOUSE_1", 0x80, new BosLevelAmbientColor(95, 95, 102, Unit), false,
            "VTWR_1: start calls setGlobalAmbient(R, G, B, A) from the same data cells as VTWAREHOUSE_BOSS (25 + 70, " +
            "25 + 70, 32 + 70, 128)",
            "only when getv(\"VTW2Power\") is 2 (EQ.C at 0x041A8), which only VTWR_2's turnOnPower sets: a first visit " +
            "keeps the record",
            "site 0x04220"),
        new("CARB_1a", 0x80, new BosLevelAmbientColor(100, 90, 75, Unit), false,
            "CRB_1a: preStart calls setGlobalAmbient(100, 90, 75, 0x80)",
            "dead: preStart runs before the level start copies the record into +0x134 (0x00171A98 before 0x00171B6C), " +
            "which overwrites it",
            "site 0x0ABE8"),
        new("CARB_6", 0x80, new BosLevelAmbientColor(75, 70, 45, Unit), false,
            "CRB_6: preStart calls setGlobalAmbient(75, 70, 45, 0x80)",
            "dead, as CARB_1a's",
            "site 0x04290; event_Sunny1, event_Lightning1 and lightning write it later (0x04D24 to 0x05434), events")
    ];

    private BosLevelAmbient(BosLevelAmbientColor record, BosLevelAmbientScript? script)
    {
        Red = record.Red;
        Green = record.Green;
        Blue = record.Blue;
        RecordAlpha = record.Alpha;
        Script = script;
        var start = script is { Applied: true } applied ? applied.Value : record;
        StartRed = start.Red;
        StartGreen = start.Green;
        StartBlue = start.Blue;
        Alpha = start.Alpha;
        Source = script is { Applied: true } ? BosLevelAmbientSource.StartScript : BosLevelAmbientSource.Record;
    }

    /// <summary>Every retail level whose start-up scripts write the global ambient (see the type remarks).</summary>
    public static IReadOnlyList<BosLevelAmbientScript> Scripts => KnownScripts;

    /// <summary>The record's R (<c>+0xD0</c>, 0x80 = 1.0).</summary>
    public byte Red { get; }

    /// <summary>The record's G (<c>+0xD1</c>).</summary>
    public byte Green { get; }

    /// <summary>The record's B (<c>+0xD2</c>).</summary>
    public byte Blue { get; }

    /// <summary>The record's A (<c>+0xD3</c>).</summary>
    public byte RecordAlpha { get; }

    /// <summary>The static state's R: an applied start-up script's, else the record's. Reported; the scene does not apply it.</summary>
    public byte StartRed { get; }

    /// <summary>The static state's G (see <see cref="StartRed" />).</summary>
    public byte StartGreen { get; }

    /// <summary>The static state's B (see <see cref="StartRed" />).</summary>
    public byte StartBlue { get; }

    /// <summary>The static vertex alpha Af the world draws with: the static state's A (see the type remarks).</summary>
    public byte Alpha { get; }

    /// <summary>Where <see cref="Alpha" /> and the start color come from.</summary>
    public BosLevelAmbientSource Source { get; }

    /// <summary>The known script entry for this level (applied or not), or null.</summary>
    public BosLevelAmbientScript? Script { get; }

    /// <summary>True unless a script entry matched and the record's <c>+0xD3</c> differs from the verified record's.</summary>
    public bool RecordMatchesScript => Script is null || Script.RecordAlpha == RecordAlpha;

    /// <summary>The level's static ambient (see the type remarks).</summary>
    /// <param name="record">The level record.</param>
    /// <returns>The ambient.</returns>
    public static BosLevelAmbient Of(BosLevelRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var bytes = record.Fixed.Span;
        BosLevelAmbientScript? script = null;
        foreach (var candidate in KnownScripts)
        {
            if (candidate.Key == record.Key)
            {
                script = candidate;
                break;
            }
        }

        return new BosLevelAmbient(new BosLevelAmbientColor(bytes[ColorOffset], bytes[ColorOffset + 1],
            bytes[ColorOffset + 2], bytes[AlphaOffset]), script);
    }

    /// <summary>One line naming the value, its source and, for a known script, its evidence.</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var head = string.Create(culture,
            $"Af 0x{Alpha:X2} (record +0xD0..+0xD3 = {Red}, {Green}, {Blue}, 0x{RecordAlpha:X2}");
        if (Script is not { } script)
        {
            return head + "): the record's +0xD3, no start-up script of the level writes the ambient";
        }

        var value = script.Value;
        string text;
        if (script.Applied)
        {
            var effect = value.Alpha == RecordAlpha
                ? "writes the ambient and keeps the record's A"
                : "overrides the record";
            text = head + string.Create(culture,
                $"; start-up state {StartRed}, {StartGreen}, {StartBlue}, 0x{Alpha:X2}): {script.LongName}'s start-up " +
                $"script {effect}: {script.Evidence}");
        }
        else
        {
            text = head + string.Create(culture,
                $"): the record's +0xD3; {script.LongName}'s start-up script can write ({value.Red}, {value.Green}, " +
                $"{value.Blue}, 0x{value.Alpha:X2}) but a first visit does not take it: {script.Evidence}");
        }

        return RecordMatchesScript
            ? text
            : text + string.Create(culture,
                $" (the verified retail record holds 0x{script.RecordAlpha:X2}; this record differs)");
    }
}
