using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     A Daggerfall quest: its text half (<c>.QRC</c>) and its compiled half (<c>.QBN</c>), which
///     share a base name in ARENA2.
///     <para>
///         The <c>.QRC</c> is a TEXT.RSC image — same u16 header length, same (id, offset) table
///         with a terminator entry, same token grammar — so it is parsed by
///         <see cref="DaggerfallTextFile" />. Measured on retail (2026-09-03): all 229 QRC files
///         parse that way, every terminator's offset equals the file length, and message ids run
///         1,000-2,999 (quest-local, unlike TEXT.RSC's 0-9,999).
///     </para>
///     <para>
///         The <c>.QBN</c> is the compiled quest program, decoded by <see cref="DaggerfallQbnFile" /> (read from FALL.EXE
///         and independently verified, 2026-10-13); its bytes also stay available raw (<see cref="Compiled" />,
///         <see cref="CompiledHeader" />). The game pairs the halves by the quest's own 8-character name ("%s.qrc", 1.07
///         0x3E737..0x3E770): 227 of the 232 retail QBNs find a QRC that way, and the other 5 get
///         <see cref="DaggerfallQbnDiagnosticKind.TextMissing" />. P0B1XL08's text is most likely P0B10L08.QRC, which the
///         game never attaches; <see cref="DaggerfallQuestPairing" /> reports it as a probable sibling only.
///     </para>
/// </summary>
internal sealed class DaggerfallQuestFile
{
    /// <summary>Header words surfaced from a QBN (the fixed part before any decoded section).</summary>
    public const int QbnHeaderWords = 32;

    private DaggerfallQuestFile()
    {
    }

    /// <summary>Base name shared by the two halves (e.g. <c>S0000002</c>).</summary>
    public required string Name { get; init; }

    /// <summary>The parsed text half, or null when the install has no <c>.QRC</c> for this quest.</summary>
    public required DaggerfallTextFile? Text { get; init; }

    /// <summary>Bytes of the compiled half, or empty when the install has no <c>.QBN</c>.</summary>
    public required ReadOnlyMemory<byte> Compiled { get; init; }

    /// <summary>The first <see cref="QbnHeaderWords" /> little-endian words of the QBN, as stored.</summary>
    public required IReadOnlyList<ushort> CompiledHeader { get; init; }

    /// <summary>The decoded retail-layout program, when present.</summary>
    public required DaggerfallQbnFile? Program { get; init; }

    /// <summary>The decoded 56-byte-header demo program, when present.</summary>
    public DaggerfallQbn1995Program? Program1995 { get; init; }

    /// <summary>Why the QBN did not decode, or null.</summary>
    public required string? ProgramError { get; init; }

    /// <summary>The program's diagnostics, then the quest's own: unreadable program, missing text, messages and macros.</summary>
    public required IReadOnlyList<DaggerfallQbnDiagnostic> Diagnostics { get; init; }

    /// <summary>Message ids in the text half, in table order.</summary>
    public IEnumerable<int> MessageIds => Text?.Records.Select(r => r.Id) ?? [];

    /// <summary>
    ///     Loads one quest by base name from a data root. The QBN is decoded with
    ///     <paramref name="opcodes" />, or with the data root's COUNT.DAT (else the baked 1.07 table) when null.
    /// </summary>
    public static DaggerfallQuestFile Load(string dataRoot, string name, DaggerfallQbnOpcodes? opcodes = null)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(name);

        // Retail names mix case (a lower-case .qbn beside an upper-case .QRC); resolve them as the game does,
        // ignoring case on a case-sensitive host. A directory cannot match: both names carry an extension.
        var textPath = HostPath.TryResolveExisting(dataRoot, name + ".QRC");
        var compiledPath = HostPath.TryResolveExisting(dataRoot, name + ".QBN");
        return Create(
            name,
            textPath is not null && File.Exists(textPath) ? File.ReadAllBytes(textPath) : null,
            compiledPath is not null && File.Exists(compiledPath) ? File.ReadAllBytes(compiledPath) : null,
            opcodes ?? DaggerfallQbnOpcodes.ForDataRoot(dataRoot));
    }

    /// <summary>
    ///     Builds a quest from the bytes of its two halves (either may be absent). The QBN is decoded with
    ///     <paramref name="opcodes" />, or the baked 1.07 table when null.
    /// </summary>
    public static DaggerfallQuestFile Create(string name, byte[]? textBytes, byte[]? compiledBytes,
        DaggerfallQbnOpcodes? opcodes = null)
    {
        ArgumentNullException.ThrowIfNull(name);

        var header = new ushort[QbnHeaderWords];
        if (compiledBytes is not null)
        {
            for (var i = 0; i < QbnHeaderWords && (i + 1) * 2 <= compiledBytes.Length; i++)
            {
                header[i] = BinaryPrimitives.ReadUInt16LittleEndian(compiledBytes.AsSpan(i * 2));
            }
        }

        var upper = name.ToUpperInvariant();
        DaggerfallQbn1995Program? demo = null;
        DaggerfallQbnFile? program = null;
        string? error = null;
        if (compiledBytes is not null)
        {
            // A refusal leaves the program null and says why; the raw bytes stay on the quest either way.
            if (!DaggerfallQbnFile.TryParse(compiledBytes, upper + ".QBN", opcodes ?? DaggerfallQbnOpcodes.ForBuild(),
                    out program, out error) && DaggerfallQbn1995Program.HasHeaderOffset(compiledBytes))
            {
                _ = DaggerfallQbnFile.TryParse1995(compiledBytes, out demo, out error);
            }
        }

        var text = textBytes is null ? null : DaggerfallTextFile.Parse(textBytes,
            demo is not null || (compiledBytes is null && DaggerfallTextFile.HasFinalMessage(textBytes)));
        return new DaggerfallQuestFile
        {
            Name = upper,
            Text = text,
            Compiled = compiledBytes ?? ReadOnlyMemory<byte>.Empty,
            CompiledHeader = header,
            Program = program,
            Program1995 = demo,
            ProgramError = error,
            Diagnostics = Check(upper, text, compiledBytes is not null, program, demo, error)
        };
    }

    /// <summary>Decimal-key references in the paired text of a 1995 program, in directory order.</summary>
    public IEnumerable<(int MessageId, DaggerfallQbn1995Macro Macro)> Macros1995() =>
        DaggerfallQbn1995Macro.Read(Program1995 is null ? null : Text);

    /// <summary>Every retail symbol macro in the text half, by message, in table order.</summary>
    public IEnumerable<(int MessageId, DaggerfallQrcMacro Macro)> Macros()
    {
        foreach (var record in Text?.Records ?? [])
        {
            foreach (var macro in DaggerfallQrcMacroScanner.Scan(record.Raw.Span))
            {
                yield return (record.Id, macro);
            }
        }
    }

    /// <summary>
    ///     Every quest in a data root, by base name: any file with a <c>.QRC</c> or <c>.QBN</c>
    ///     extension contributes, so a quest with only one half still appears.
    /// </summary>
    public static IReadOnlyList<string> EnumerateNames(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);

        if (!Directory.Exists(dataRoot))
        {
            return [];
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(dataRoot))
        {
            var extension = Path.GetExtension(path);
            if (extension.Equals(".QRC", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".QBN", StringComparison.OrdinalIgnoreCase))
            {
                names.Add(Path.GetFileNameWithoutExtension(path).ToUpperInvariant());
            }
        }

        return [.. names.Order(StringComparer.Ordinal)];
    }

    private static List<DaggerfallQbnDiagnostic> Check(string name, DaggerfallTextFile? text, bool hasCompiled,
        DaggerfallQbnFile? program, DaggerfallQbn1995Program? demo, string? error)
    {
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<DaggerfallQbnDiagnostic>();
        if (program is not null)
        {
            diagnostics.AddRange(program.Diagnostics);
        }
        else if (demo is not null)
        {
            Check1995(demo, text, diagnostics);
        }
        else if (hasCompiled)
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.ProgramUnreadable,
                error ?? name + ".QBN does not decode"));
        }

        if (hasCompiled && text is null)
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.TextMissing,
                string.Create(culture,
                    $"no {name}.QRC: the game builds the text file's name from the quest's own name, so it finds no text for this quest")));
        }

        if (program is null || text is null)
        {
            return diagnostics;
        }

        foreach (var reference in program.MessageReferences)
        {
            if (text.FindById(reference.MessageId) is null)
            {
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.MessageMissing,
                    string.Create(culture,
                        $"message {reference.MessageId} ({reference.Source} of record {reference.RecordIndex}) is not in {name}.QRC")));
            }
        }

        foreach (var record in text.Records)
        {
            foreach (var macro in DaggerfallQrcMacroScanner.Scan(record.Raw.Span))
            {
                if (program.FindByHash(macro.Hash).Count == 0)
                {
                    diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.MacroUnresolved,
                        string.Create(culture,
                            $"message {record.Id}: macro '{macro.Name}' ({macro.Form}, hash 0x{macro.Hash:X}) names no item, place, NPC, foe or clock")));
                }
            }
        }

        return diagnostics;
    }

    private static void Check1995(DaggerfallQbn1995Program program, DaggerfallTextFile? text,
        List<DaggerfallQbnDiagnostic> diagnostics)
    {
        var culture = CultureInfo.InvariantCulture;
        if (!program.TrailingBytes.IsEmpty)
        {
            diagnostics.Add(new(DaggerfallQbnDiagnosticKind.TrailingBytes,
                string.Create(culture, $"{program.TrailingBytes.Length} byte(s) after the counted sections")));
        }

        for (var i = 0; i < program.Actions.Count; i++)
        {
            var action = program.Actions[i];
            if (!action.HasDispatchCase)
            {
                diagnostics.Add(new(DaggerfallQbnDiagnosticKind.OpcodeOutsideTable,
                    string.Create(culture, $"action {i}: opcode {action.Opcode} has no case in the 1995 dispatcher")));
            }
            if (action.StoredOperandCount is < 0 or > 5)
            {
                diagnostics.Add(new(DaggerfallQbnDiagnosticKind.OperandCountOutOfRange,
                    string.Create(culture, $"action {i}: stored operand count {action.StoredOperandCount} is outside 0..5")));
            }
            if (text is null)
            {
                continue;
            }
            foreach (var message in action.LiveMessages)
            {
                if (!message.IsEngineText && text.FindById(message.Id) is null)
                {
                    diagnostics.Add(new(DaggerfallQbnDiagnosticKind.MessageMissing,
                        string.Create(culture, $"action {i}: message {message.Id} is missing from the paired QRC")));
                }
            }
        }

        if (text is null)
        {
            return;
        }
        foreach (var topic in program.Topics)
        {
            if (topic.QrcTitleId is { } title && text.FindById(title) is null)
            {
                diagnostics.Add(new(DaggerfallQbnDiagnosticKind.MessageMissing,
                    string.Create(culture, $"topic {topic.Index}: title {title} is missing from the paired QRC")));
            }
        }
        foreach (var (messageId, macro) in DaggerfallQbn1995Macro.Read(text))
        {
            if (program.FindMacroRecord(macro.Section, macro.Key) is null)
            {
                diagnostics.Add(new(DaggerfallQbnDiagnosticKind.MacroUnresolved,
                    string.Create(culture, $"message {messageId}: {macro.Token} names no record in section {macro.Section}")));
            }
        }
    }
}
