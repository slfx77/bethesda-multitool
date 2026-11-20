"""Generates the two opcode tables of the Fallout (1997) and Fallout 2 (1998) script reader as C# data:
src/BethesdaMultitool/Core/Formats/Fallout/Scripts/Fallout1ScriptOpcodes.cs and Fallout2ScriptOpcodes.cs.

    python -I -B tools/scripts/gen_fallout_opcodes.py [<opcode table json> [<output directory>]] [--check]

Run from the repository root, both arguments default to the files in the repository: the json beside this script and
the reader's directory. With --check the files are compared with what is on disk and nothing is written.

THREE SOURCES, each stated where it is used:
1. tools/scripts/fallout_opcode_table.json, beside this script: the investigator's table (F12-INT/re/opcode_table.json,
   copied unchanged), 340 rows, one per registered value 0x8000..0x8155 without 807D and 807E, with both executables'
   names, name sources, stack effects and their basis. It is DATA derived from the two executables (FALLOUTW.___ of the
   1997 CD, FALLOUT2.___ of the 1998 CD) by our own readers; a name whose source is a documentation page says so.
2. HANDLERS below: each engine's table of standard handler procedure names (REPORT.md part 6: FALLOUTW 0x507658, 24
   slots; FALLOUT2 0x51c588, 28 slots), read from each executable by the investigator.
3. VM_EFFECTS and HAND_EFFECTS below: the interpreter's own entries the investigator left without a number, filled from
   the independent verifier's walk of the handlers (F12-INT/verify/out/effects_compare.txt, "mine"), and its
   corrections (VERIFY.md V4) applied BY HAND; nothing else is changed. Procedure 0's shared body (VERIFY.md V1) is a
   matter of the file reader, not of these tables.

Evidence (FalloutOpcodeEvidence): a name or effect read in both executables is BothExecutables; one read for one game
only (the seven values bound to different functions, a value read in one executable and applied to the other) is
OneExecutable; a name or effect resting on the documentation pages the investigator lists is DocumentationPage; a
label of ours is Ours. The generator asserts 340 rows per game, the same value set in both, and exactly 7 values whose
row differs between the games: 80B2, 80CF, 80E1, 80E2, 80E5, 80E6 and 8109.
"""
import json
import sys
from pathlib import Path

GAME_BOUND = {0x80B2, 0x80CF, 0x80E1, 0x80E2, 0x80E5, 0x80E6, 0x8109}

# The interpreter's own entries the investigator left without a number ("vm"): the data-stack effect the verifier's
# walk of the handler reads (F12-INT/verify/out/effects_compare.txt, "mine"). Call (8005), pop_to_base (802A) and
# while (8030) stay without one: the instruction defines its own effect.
VM_EFFECTS = {
    0x8001: (0, 1), 0x8004: (1, 0), 0x800C: (0, 1), 0x800D: (1, 0), 0x800E: (0, 0), 0x8010: (0, 0),
    0x8011: (0, 0), 0x8018: (2, 2), 0x8019: (0, 0), 0x801A: (1, 0), 0x801B: (1, 2), 0x801C: (0, 0),
    0x801D: (0, 0), 0x8020: (3, 0), 0x8021: (3, 0), 0x8022: (3, 0), 0x8023: (3, 0), 0x8024: (4, 0),
    0x8025: (4, 1), 0x8026: (4, 1), 0x8029: (0, 0), 0x802B: (1, 0), 0x802F: (2, 0), 0x8031: (2, 0),
    0x8032: (1, 1),
}
VM_WITHOUT_EFFECT = {0x8005, 0x802A, 0x8030}

# VERIFY.md V4, applied by hand: (game or None for both) -> (effect or None, evidence, note).
NO_EFFECT_NOTE = ("No effect stated: the two readers read this handler differently ({0}); no script of the six "
                  "builds uses it.")
HAND_EFFECTS = {
    (0x802E, None): (None, None, NO_EFFECT_NOTE.format("0,0 against a count then that many values")),
    (0x807F, None): (None, None, NO_EFFECT_NOTE.format("1,0 against pairs popped in a loop")),
    (0x808C, None): (None, None, NO_EFFECT_NOTE.format("0,0 against 1,0")),
    (0x8091, None): (None, None, NO_EFFECT_NOTE.format("0,0 against a path that only reports an error")),
    (0x8086, None): ((5, 0), "BothExecutables",
                     "Effect 5,0 read by the verifier in the handler; the first reading had it from a page only."),
    (0x80CF, 2): ((5, 1), "OneExecutable", "Effect 5,1 read by hand in FALLOUT2 (a counter kept in a stack slot)."),
    (0x801E, None): ((0, 0), "BothExecutables", "Pops one value of the return stack, none of the data stack."),
}

# The names the two readers read differently from the handler's own message (effects_compare.txt, "NAME differs").
NAME_NOTES = {
    0x80B8: "show_script_messages", 0x80CD: "animate_stand_reverse_obj", 0x80D7: "obj", 0x80F1: "add_timer_event",
    0x8154: "show_script_messages", 0x8155: "attacking",
}
NAME_NOTES_FO2 = {0x810B: "preferences"}

CONTROL = {0x8004: "Jump", 0x802F: "If", 0x8030: "While", 0x8005: "Call", 0x801C: "Return", 0x801D: "Return",
           0x8020: "Return", 0x8021: "Return", 0x8022: "Return", 0x8023: "Return", 0x8024: "Return",
           0x8025: "Return", 0x8026: "Return", 0x800E: "Exit", 0x8010: "Exit", 0x8011: "Exit"}

# Each engine's table of handler procedure names (REPORT.md part 6: FALLOUTW 0x507658, 24 slots; FALLOUT2 0x51c588,
# 28 slots); the slots the engine marks unused are "none_x_bad" there and are kept as stored.
HANDLERS = {
    1: ["no_p_proc", "start", "spatial_p_proc", "desc_p_proc", "pickup_p_proc", "drop_p_proc", "use_p_proc",
        "use_obj_on_p_proc", "use_skill_on_p_proc", "none_x_bad", "none_x_bad", "talk_p_proc", "critter_p_proc",
        "combat_p_proc", "damage_p_proc", "map_enter_p_proc", "map_exit_p_proc", "create_p_proc", "destroy_p_proc",
        "none_x_bad", "none_x_bad", "look_at_p_proc", "timed_event_p_proc", "map_update_p_proc"],
    2: ["no_p_proc", "start", "spatial_p_proc", "description_p_proc", "pickup_p_proc", "drop_p_proc", "use_p_proc",
        "use_obj_on_p_proc", "use_skill_on_p_proc", "none_x_bad", "none_x_bad", "talk_p_proc", "critter_p_proc",
        "combat_p_proc", "damage_p_proc", "map_enter_p_proc", "map_exit_p_proc", "create_p_proc", "destroy_p_proc",
        "none_x_bad", "none_x_bad", "look_at_p_proc", "timed_event_p_proc", "map_update_p_proc", "push_p_proc",
        "is_dropping_p_proc", "combat_is_starting_p_proc", "combat_is_over_p_proc"],
}

GAMES = {
    1: ("Fallout1ScriptOpcodes", "Fallout1", "Fallout (FALLOUTW.EXE 1997)", "FALLOUTW 0x507658", "fo1"),
    2: ("Fallout2ScriptOpcodes", "Fallout2", "Fallout 2 (FALLOUT2.EXE 1998)", "FALLOUT2 0x51c588", "fo2"),
}


def clean_name(name):
    cut = name.find(" (")
    return name[:cut] if cut > 0 else name


def name_evidence(source, value):
    if source == "exe string":
        return "OneExecutable" if value in GAME_BOUND else "BothExecutables"
    if source.startswith("doc"):
        return "DocumentationPage"
    if source == "own label":
        return "Ours"
    raise SystemExit("unknown name source %r" % source)


def effect_evidence(basis, value):
    if basis in ("exe-unique", "exe-maxpush", "exe-partial", "exe-partial+doc"):
        return "OneExecutable" if value in GAME_BOUND else "BothExecutables"
    if basis == "other-exe":
        return "OneExecutable"
    if basis == "doc-only":
        return "DocumentationPage"
    if basis == "vm":
        return "BothExecutables"
    raise SystemExit("basis %r of 0x%04X has no evidence" % (basis, value))


def rows_for(table, game):
    prefix = "fo%d" % game
    rows = []
    for entry in table:
        value = int(entry["opcode"], 16)
        name = clean_name(entry[prefix + "_name"])
        evidence = name_evidence(entry[prefix + "_name_source"], value)
        effect = entry[prefix + "_effect"]
        basis = entry[prefix + "_basis"]
        notes = []
        if value in VM_EFFECTS:
            effect = VM_EFFECTS[value]
            effect_ev = "BothExecutables"
        elif value in VM_WITHOUT_EFFECT:
            effect, effect_ev = None, None
        elif basis == "none":
            effect, effect_ev = None, None
        else:
            effect_ev = effect_evidence(basis, value)
        hand = HAND_EFFECTS.get((value, game)) or HAND_EFFECTS.get((value, None))
        if hand is not None:
            effect, effect_ev, note = hand
            notes.append(note)
        if basis == "other-exe" and hand is None:
            notes.append("Effect read in the other game's executable; the handlers are the same.")
        other = NAME_NOTES.get(value) or (NAME_NOTES_FO2.get(value) if game == 2 else None)
        if other:
            notes.append("The second reading of the handler's message names it %s." % other)
        if value in GAME_BOUND:
            notes.append("This value is bound to another function in the other game.")
        if effect is None and value not in VM_WITHOUT_EFFECT and hand is None:
            raise SystemExit("0x%04X has no effect and no hand rule" % value)
        rows.append((value, name, evidence, effect, effect_ev, CONTROL.get(value, "None"), " ".join(notes) or None))
    return rows


def literal(text):
    if text is None:
        return "null"
    assert '"' not in text and "\\" not in text, text
    return '"' + text + '"'


def render(game, rows):
    cls, enum, label, handler_source, _ = GAMES[game]
    other = "Fallout2ScriptOpcodes" if game == 1 else "Fallout1ScriptOpcodes"
    out = []
    w = out.append
    w("using BethesdaMultitool.Core.Games;")
    w("using E = BethesdaMultitool.Core.Formats.Fallout.Scripts.FalloutOpcodeEvidence;")
    w("using K = BethesdaMultitool.Core.Formats.Fallout.Scripts.FalloutScriptControlKind;")
    w("")
    w("namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;")
    w("")
    w("/// <summary>")
    w("///     GENERATED by <c>tools/scripts/gen_fallout_opcodes.py</c> from the investigator's")
    w("///     <c>F12-INT/re/opcode_table.json</c> with the verifier's corrections (VERIFY.md V4) applied by hand in the")
    w("///     generator; do not edit by hand. The opcode table of %s: its 340 registered values" % label)
    w("///     (0x8000 to 0x8155 without 0x807D and 0x807E), each with its name, its data-stack effect, the evidence of")
    w("///     each and its control kind. Never used for the other game: <see cref=\"%s\" /> holds that one," % other)
    w("///     and 7 values (0x80B2, 0x80CF, 0x80E1, 0x80E2, 0x80E5, 0x80E6, 0x8109) name other functions there.")
    w("/// </summary>")
    w("internal static class %s" % cls)
    w("{")
    w("    private static readonly FalloutScriptOpcode[] Rows =")
    w("    [")
    for value, name, ev, effect, effect_ev, control, note in rows:
        pops = "null" if effect is None else str(effect[0])
        pushes = "null" if effect is None else str(effect[1])
        eff_ev = "null" if effect_ev is None else "E." + effect_ev
        head = "        new(0x%04X, %s, E.%s, %s, %s, %s, K.%s," % (value, literal(name), ev, pops, pushes, eff_ev,
                                                                  control)
        tail = literal(note) + "),"
        if len(head) + 1 + len(tail) <= 120:
            w(head + " " + tail)
        else:
            w(head)
            if len(tail) + 12 <= 120:
                w("            " + tail)
            else:
                words = note.split(" ")
                lines, line = [], ""
                for word in words:
                    candidate = (line + " " + word) if line else word
                    if len(candidate) + 16 > 116:
                        lines.append(line)
                        line = word
                    else:
                        line = candidate
                lines.append(line)
                for i, piece in enumerate(lines):
                    text = piece + (" " if i < len(lines) - 1 else "")
                    prefix = "            " if i == 0 else "            + "
                    suffix = ")," if i == len(lines) - 1 else ""
                    w(prefix + '"' + text + '"' + suffix)
    w("    ];")
    w("")
    w("    /// <summary>The engine's own table of handler procedure names, %s, in slot order.</summary>"
      % handler_source)
    w("    private static readonly string[] HandlerNames =")
    w("    [")
    names = HANDLERS[game]
    line = "        "
    for name in names:
        piece = '"%s", ' % name
        if len(line) + len(piece) > 119:
            out.append(line.rstrip())
            line = "        "
        line += piece
    out.append(line.rstrip().rstrip(","))
    w("    ];")
    w("")
    w("    /// <summary>The table, built once.</summary>")
    w("    public static FalloutScriptOpcodeTable Table { get; } =")
    w("        new(BethesdaGame.%s, \"%s\", Rows, HandlerNames, \"%s, %d slots\");" % (
        enum, label, handler_source, len(HANDLERS[game])))
    w("}")
    return "\r\n".join(out) + "\r\n"


def main():
    args = [a for a in sys.argv[1:] if a != "--check"]
    check = "--check" in sys.argv[1:]
    here = Path(__file__).resolve().parent
    defaults = [str(here / "fallout_opcode_table.json"),
                str(here.parent.parent / "src" / "BethesdaMultitool" / "Core" / "Formats" / "Fallout" / "Scripts")]
    if len(args) > 2:
        raise SystemExit(__doc__)
    args = args + defaults[len(args):]
    table = json.loads(Path(args[0]).read_text(encoding="utf-8"))
    assert len(table) == 340, len(table)
    values = [int(e["opcode"], 16) for e in table]
    expected = [v for v in range(0x8000, 0x8156) if v not in (0x807D, 0x807E)]
    assert sorted(values) == expected, "the value set is not 0x8000..0x8155 without 807D and 807E"
    rows = {game: rows_for(table, game) for game in (1, 2)}
    for game in (1, 2):
        assert len(rows[game]) == 340
        assert len({r[0] for r in rows[game]}) == 340
    differ = sorted(a[0] for a, b in zip(rows[1], rows[2]) if (a[1], a[3]) != (b[1], b[3]))
    assert set(differ) == GAME_BOUND, ["%04X" % v for v in differ]
    out_dir = Path(args[1])
    status = 0
    for game in (1, 2):
        path = out_dir / (GAMES[game][0] + ".cs")
        text = render(game, rows[game])
        for number, text_line in enumerate(text.split("\r\n"), 1):
            assert len(text_line) <= 120, (path.name, number, len(text_line))
        if check:
            same = path.exists() and path.read_bytes() == text.encode("utf-8")
            print("%s %s" % ("same   " if same else "DIFFERS", path))
            status |= 0 if same else 1
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(text.encode("utf-8"))
            print("wrote %s (%d rows)" % (path, len(rows[game])))
    print("values per table: 340 and 340; differing values: %s" % " ".join("%04X" % v for v in differ))
    raise SystemExit(status)


if __name__ == "__main__":
    main()
