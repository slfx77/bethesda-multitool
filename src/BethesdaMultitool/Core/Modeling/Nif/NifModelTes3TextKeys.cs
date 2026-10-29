using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Tes3;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>The Morrowind text-key rows and diagnostics of one read (<see cref="NifModelTes3TextKeys" />).</summary>
/// <param name="NativeRows">One or more <see cref="NifModelTes3TextKeys.Kind" /> rows per readable NiTextKeyExtraData.</param>
/// <param name="Diagnostics">The order and bad-note diagnostics, in block order.</param>
internal sealed record NifModelTes3TextKeyResult(
    IReadOnlyList<SceneNativeState> NativeRows,
    IReadOnlyList<SceneDiagnostic> Diagnostics)
{
    /// <summary>No row and no diagnostic (every key but 4.0.0.2, and a 4.0.0.2 file without text keys).</summary>
    public static NifModelTes3TextKeyResult Empty { get; } = new([], []);
}

/// <summary>
///     Types the NiTextKeyExtraData blocks of a NetImmerse 4.0.0.2 file (Morrowind) as Morrowind.exe's text-key parser
///     reads them (<see cref="Tes3AnimationGroups" />; MW-K8 rule R6): one native row per block with every note's
///     verdict, the frames each group stored and the order warnings, plus one Information diagnostic per order warning
///     and one per block that holds bad notes, each quoting the engine's warning text. A block whose notes pass 1,024,
///     or the row's character budget, is split over several rows of the same block (part, partCount and firstNote
///     on each; the counts on each; the groups and warnings on part 0), so no note is dropped (77 of the 351 retail
///     blocks hold more than 64 notes, the largest 841, under the 1,024 one part holds).
/// </summary>
/// <remarks>
///     Typing only: no clip, window or start phase follows from it (which group a placed reference plays is Open,
///     K8-6b), and which models the game hands to the parser (its caller 0x4edc8a) is not traced: retail head models'
///     "Talk: Start", "Talk: Stop", "Blink: Start" and "Blink: Stop" notes (167 of each, all 668 retail bad notes) name
///     no group and would be bad notes there, which suggests another path reads them (Inferred). The block's coverage stays NativeOnly ("text keys outside a clip",
///     <see cref="NifModelAnimationCoverage" />). A <c>.kf</c> stream is declined at this key
///     (<see cref="NifModelProbe.MorrowindKfReason" />), so the actors' animation keys there are not read. Called by
///     <see cref="NifModelReader" /> after the animation stage.
/// </remarks>
internal static class NifModelTes3TextKeys
{
    /// <summary>The native-state kind of the per-block rows.</summary>
    public const string Kind = "bmt.nif.tes3-text-keys";

    /// <summary>The payload version of <see cref="Kind" /> rows.</summary>
    public const int PayloadVersion = 1;

    /// <summary>Diagnostic code for one order warning the engine would raise.</summary>
    public const string OrderDiagnostic = "bmt.nif.tes3-text-key-order";

    /// <summary>Diagnostic code for a block holding notes the engine reports as bad.</summary>
    public const string BadNoteDiagnostic = "bmt.nif.tes3-text-key-bad-note";

    /// <summary>The rule each row states.</summary>
    public const string Rule =
        "Morrowind.exe 0x4c30f0: notes split at LF; 'Sound:' and 'SoundGen:' notes (ignored before a group key); " +
        "'<Group>:' over the 150 groups (0x78a970), then '<Group>: <Key>' over the group's own key list (0x78b300, " +
        "names table[kind + 8 key] at 0x78abc8), ASCII case folded prefixes, first match; frames " +
        "ROUND(float32(time x 15)), the product stored to a float before fistp (Read, 0x4c34a6..0x4c34b2; round " +
        "half to even, Assumed); order warnings for kinds 0 and 1 only (Read)";

    /// <summary>Expanded notes admitted across a model, bounded by the document's native-state element budget.</summary>
    internal const int MaximumExpandedNotes = ModelDocument.MaximumNativeStates;

    /// <summary>Characters retained while parsing all model text keys, bounded by one native payload's text budget.</summary>
    internal const int MaximumRetainedTextCharacters = SceneNativeState.MaximumPayloadCharacters;

    private const string TextKeysType = "NiTextKeyExtraData";

    /// <summary>The longest note text a row quotes (longer notes are cut, the cut recorded).</summary>
    private const int MaximumNoteCharacters = 256;

    /// <summary>The bad notes a diagnostic quotes.</summary>
    private const int QuotedBadNotes = 3;

    /// <summary>The most notes one row part holds (a block with more is split over several parts).</summary>
    private const int MaximumNotesPerRow = 1024;

    /// <summary>Characters a part keeps free below the row budget for its part fields and brackets.</summary>
    private const int RowCharacterReserve = 1024;

    /// <summary>Reads every NiTextKeyExtraData of a 4.0.0.2 file; <see cref="NifModelTes3TextKeyResult.Empty" /> otherwise.</summary>
    /// <param name="state">The read state.</param>
    /// <param name="cancellationToken">Observed during key conversion, parsing, summaries and row construction.</param>
    /// <exception cref="NotSupportedException">The model exceeds the explicit text-key expansion budgets.</exception>
    public static NifModelTes3TextKeyResult Read(NifModelReadState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        var info = state.Info;
        if (!NifModelProbe.IsMorrowindKey(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian) ||
            !info.Blocks.Any(static block => block.TypeName == TextKeysType))
        {
            return NifModelTes3TextKeyResult.Empty;
        }

        var bytes = MemoryMarshal.TryGetArray(state.File, out var segment) && segment.Array is { } array &&
                    segment.Offset == 0 && segment.Count == array.Length
            ? array
            : state.File.ToArray();
        var modelName = state.Item.Reference.Path;
        var rows = new List<SceneNativeState>();
        var diagnostics = new List<SceneDiagnostic>();
        var remainingNotes = MaximumExpandedNotes;
        var remainingCharacters = MaximumRetainedTextCharacters;
        for (var i = 0; i < info.Blocks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (info.Blocks[i].TypeName != TextKeysType ||
                !NifTextKeyReader.TryReadView(bytes, info, info.Blocks[i], out var view))
            {
                continue;
            }

            var inputs = new Tes3TextKeyInput[view.Keys.Length];
            for (var k = 0; k < inputs.Length; k++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                inputs[k] = new Tes3TextKeyInput(BitConverter.UInt32BitsToSingle(view.Keys[k].TimeBits),
                    view.Keys[k].InlineLabel);
            }

            Tes3TextKeyParse parse;
            try
            {
                parse = Tes3AnimationGroups.Parse(inputs, cancellationToken, remainingNotes, remainingCharacters);
            }
            catch (NotSupportedException exception)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"Morrowind text keys exceed the model admission limits ({MaximumExpandedNotes} expanded notes, " +
                    $"{MaximumRetainedTextCharacters} retained text characters): {exception.Message}"), exception);
            }

            remainingNotes -= parse.Notes.Count;
            remainingCharacters -= parse.RetainedTextCharacters;
            rows.AddRange(Rows(state, i, view, parse, modelName, cancellationToken));
            foreach (var warning in parse.Warnings)
            {
                cancellationToken.ThrowIfCancellationRequested();
                diagnostics.Add(new SceneDiagnostic(OrderDiagnostic, DocumentText.Raw(string.Create(
                        CultureInfo.InvariantCulture,
                        $"block {i}: {Tes3AnimationGroups.OrderWarningText(warning, modelName)}")),
                    SceneDiagnosticSeverity.Information));
            }

            var bad = parse.Notes.Where(static note => note.Kind == Tes3TextNoteKind.BadNote).ToList();
            if (bad.Count > 0)
            {
                var quoted = string.Join(" ", bad.Take(QuotedBadNotes)
                    .Select(note => QuotedBadNote(note, modelName)));
                diagnostics.Add(new SceneDiagnostic(BadNoteDiagnostic, DocumentText.Raw(string.Create(
                        CultureInfo.InvariantCulture,
                        $"block {i}: {bad.Count} note(s) Morrowind.exe's text-key parser would report as bad " +
                        $"(which models the game hands it is not traced): {quoted}" +
                        $"{(bad.Count > QuotedBadNotes ? " ..." : "")}")),
                    SceneDiagnosticSeverity.Information));
            }
        }

        return rows.Count == 0 && diagnostics.Count == 0
            ? NifModelTes3TextKeyResult.Empty
            : new NifModelTes3TextKeyResult(rows.AsReadOnly(), diagnostics.AsReadOnly());
    }

    /// <summary>Serializes every admitted note into bounded row parts, with group facts on the first part.</summary>
    /// <param name="state">Borrowed document state supplying source ownership and block locations.</param>
    /// <param name="blockIndex">Index of the text-key block being represented.</param>
    /// <param name="view">Decoded block view supplying the stored key count and exact-consumption fact.</param>
    /// <param name="parse">Complete parser result already admitted against the model-wide note and text budgets.</param>
    /// <param name="modelName">Source name included in engine-style order warnings.</param>
    /// <param name="cancellationToken">Observed while building groups, warnings, the summary, entries and row parts.</param>
    /// <returns>Owned native-state rows preserving all admitted notes in order and disclosing text truncation.</returns>
    /// <exception cref="OperationCanceledException">Cancellation is observed during row construction.</exception>
    /// <remarks>Counts the summary once. Work and transient JSON storage scale with admitted notes and serialized text;
    /// returned payload strings scale with their total serialized size. Existing per-row limits remain in force.</remarks>
    private static List<SceneNativeState> Rows(NifModelReadState state, int blockIndex,
        NifTextKeyExtraDataView view, Tes3TextKeyParse parse, string modelName, CancellationToken cancellationToken)
    {
        var groups = new JsonArray();
        foreach (var group in parse.Groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            groups.Add((JsonNode)new JsonObject
            {
                ["group"] = group.Group,
                ["name"] = Tes3AnimationGroups.GroupName(group.Group),
                ["kind"] = Tes3AnimationGroups.Kind(group.Group),
                ["frames"] = new JsonArray(group.Frames.Select(static frame => (JsonNode?)JsonValue.Create(frame))
                    .ToArray())
            });
        }

        var warnings = new JsonArray();
        foreach (var warning in parse.Warnings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            warnings.Add((JsonNode)new JsonObject
            {
                ["group"] = warning.Group,
                ["problem"] = warning.Problem.ToString(),
                ["message"] = Tes3AnimationGroups.OrderWarningText(warning, modelName)
            });
        }

        // Every note is kept: a block's notes are split over parts of at most MaximumNotesPerRow notes, a part
        // closing early when its payload would pass the row's character budget. Part 0 also carries the groups and
        // the warnings (bounded by the 150 groups), so its budget starts from their length.
        var budget = SceneNativeState.MaximumPayloadCharacters - RowCharacterReserve;
        var parts = new List<(int FirstNote, List<JsonObject> Notes)>();
        var notes = new List<JsonObject>();
        var firstNote = 0;
        // Summarize once per block; each part clones only this fixed-size header, never rescans all notes.
        var header = Header(blockIndex, view, parse, cancellationToken);
        var headerCharacters = header.ToJsonString().Length;
        var characters = headerCharacters + groups.ToJsonString().Length + warnings.ToJsonString().Length;
        for (var n = 0; n < parse.Notes.Count; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = Entry(parse.Notes[n]);
            var length = entry.ToJsonString().Length + 1;
            if (notes.Count > 0 && (notes.Count == MaximumNotesPerRow || characters + length > budget))
            {
                parts.Add((firstNote, notes));
                notes = [];
                firstNote = n;
                characters = headerCharacters;
            }

            notes.Add(entry);
            characters += length;
        }

        parts.Add((firstNote, notes));
        var block = state.Blocks[blockIndex];
        var owner = state.Item.Reference;
        var rows = new List<SceneNativeState>(parts.Count);
        for (var part = 0; part < parts.Count; part++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var payload = header.DeepClone().AsObject();
            payload["part"] = part;
            payload["partCount"] = parts.Count;
            payload["firstNote"] = parts[part].FirstNote;
            payload["notes"] = new JsonArray(parts[part].Notes.Select(static item => (JsonNode?)item).ToArray());
            if (part == 0)
            {
                payload["groups"] = groups;
                payload["warnings"] = warnings;
            }

            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Document), Kind, PayloadVersion,
                payload.ToJsonString(), new SceneSourceLocation(owner.SourceId, NifModelCoverage.Identity(blockIndex),
                    block.Offset, block.Size, owner)));
        }

        return rows;
    }

    /// <summary>Counts every note once and builds the fixed-size header shared by the block's row parts.</summary>
    private static JsonObject Header(int blockIndex, NifTextKeyExtraDataView view, Tes3TextKeyParse parse,
        CancellationToken cancellationToken)
    {
        var counts = new int[5];
        foreach (var note in parse.Notes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            counts[(int)note.Kind]++;
        }

        return new JsonObject
        {
            ["block"] = blockIndex,
            ["rule"] = Rule,
            ["keyCount"] = view.Keys.Length,
            ["consumedExactly"] = view.ConsumedExactly,
            ["noteCount"] = parse.Notes.Count,
            ["counts"] = new JsonObject
            {
                ["groupKeys"] = counts[(int)Tes3TextNoteKind.GroupKey],
                ["badNotes"] = counts[(int)Tes3TextNoteKind.BadNote],
                ["sounds"] = counts[(int)Tes3TextNoteKind.Sound],
                ["soundGens"] = counts[(int)Tes3TextNoteKind.SoundGen],
                ["ignoredSounds"] = counts[(int)Tes3TextNoteKind.IgnoredSound]
            }
        };
    }

    /// <summary>Bounds diagnostic quotations like native entries and discloses the original text length.</summary>
    private static string QuotedBadNote(Tes3TextKey note, string modelName)
    {
        if (note.Text.Length <= MaximumNoteCharacters)
        {
            return Tes3AnimationGroups.BadNoteText(note, modelName);
        }

        var quoted = Tes3AnimationGroups.BadNoteText(note with { Text = note.Text[..MaximumNoteCharacters] }, modelName);
        return string.Create(CultureInfo.InvariantCulture,
            $"{quoted} [note text truncated; original length {note.Text.Length}]");
    }

    /// <summary>
    ///     One note's entry; its text and its sound id are cut at <see cref="MaximumNoteCharacters" />, the cut
    ///     recorded.
    /// </summary>
    private static JsonObject Entry(Tes3TextKey note)
    {
        var text = note.Text.Length > MaximumNoteCharacters ? note.Text[..MaximumNoteCharacters] : note.Text;
        var entry = new JsonObject
        {
            ["key"] = note.KeyIndex,
            ["time"] = NifModelNativeValues.Float(note.Time),
            ["text"] = text,
            ["kind"] = note.Kind.ToString(),
            ["frame"] = note.Frame
        };
        if (text.Length != note.Text.Length)
        {
            entry["textLength"] = note.Text.Length;
        }

        if (note.Group >= 0)
        {
            entry["group"] = note.Group;
            entry["groupName"] = Tes3AnimationGroups.GroupName(note.Group);
        }

        if (note.Key >= 0)
        {
            entry["keyIndex"] = note.Key;
            entry["keyName"] = Tes3AnimationGroups.KeyName(Tes3AnimationGroups.Kind(note.Group), note.Key);
        }

        if (note.SoundName is { } sound)
        {
            entry["sound"] = sound.Length > MaximumNoteCharacters ? sound[..MaximumNoteCharacters] : sound;
            if (sound.Length > MaximumNoteCharacters)
            {
                entry["soundLength"] = sound.Length;
            }
        }

        return entry;
    }
}
