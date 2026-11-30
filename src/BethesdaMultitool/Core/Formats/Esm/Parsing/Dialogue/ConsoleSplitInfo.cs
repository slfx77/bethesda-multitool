using System.Collections.Frozen;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;

/// <summary>What one stored INFO record is to the console split INFO rule (<see cref="ConsoleSplitInfo" />).</summary>
internal enum ConsoleSplitInfoHalf
{
    /// <summary>A whole INFO, stored as one record: every PC INFO, and every record that is neither half.</summary>
    Whole,

    /// <summary>A record holding no subrecord of the game's response group: the INFO without its responses.</summary>
    Base,

    /// <summary>A record that holds a NAM1 and no subrecord outside the game's response group: the responses.</summary>
    Response
}

/// <summary>
///     One stored INFO record of a schema load as the pairing rule sees it: its FormID, its file offset, which half it
///     is, its index in the parser's dialogue list (-1 for a record whose bytes could not be read) and its header.
/// </summary>
internal readonly record struct ConsoleSplitInfoCandidate(
    uint FormId, long Offset, ConsoleSplitInfoHalf Half, int InfoIndex, DetectedMainRecord Descriptor);

/// <summary>One console split INFO: its base half (the lower file offset) and its response half.</summary>
internal readonly record struct ConsoleSplitInfoPair(
    ConsoleSplitInfoCandidate Base, ConsoleSplitInfoCandidate Response);

/// <summary>
///     The Xbox 360 masters of Skyrim (2011-9-27) and Oblivion (2006-2-13) store most INFO records as TWO records with
///     one FormID. The first, in its topic's group, is the INFO without its responses (Skyrim: ENAM, CNAM, the
///     conditions, VMAD, the links, RNAM, ANAM; Oblivion: DATA, QSTI, the conditions, the links, the script source);
///     the second, outside every group (at the top level, or inside a TOFT block's data), holds the responses and
///     nothing else (Skyrim: TRDT and NAM1, and on some halves SNAM or LNAM; Oblivion: TRDT, NAM1, NAM2 and the
///     compiled script, SCHR, SCDA and SCRO). Measured on the retail masters by read-only scripts
///     (TestOutput/matrix-plan-20261116/SPLIT-INFO-SCHEMA/measure): Skyrim 59,507 INFO records over 31,465 FormIDs,
///     28,042 of them pairs (18,805 response halves in TOFT data, 9,237 at the top level) and 3,423 single; Oblivion
///     28,811 over 14,414, 14,397 pairs (6,005 and 8,392) and 17 single. No signature occurs in both halves of a pair,
///     a pair's first record in file order is always the base half, and no PC master stores two INFO records with one
///     FormID.
///     <para>
///         The rule is one for both games, each with its own response group (<see cref="ResponseSignatures" />): a
///         record is a response half when it holds a NAM1 and every subrecord is in the group, a base half when it
///         holds none, else whole (<see cref="Classify" />). A pair is a FormID with EXACTLY two INFO records in one
///         plugin, a base half and then, at a higher file offset, a response half (<see cref="FindPairs" />); anything
///         else stays as stored. A pair is read as one record: its typed INFO is the base half's with the response
///         half's lines and, for Oblivion, one result script, the response half's compiled part with the base half's
///         source (<see cref="Merge" />), its stored subrecords the two halves in the PC record's order
///         (<see cref="Splice" />), measured to give the PC master's order on every Skyrim pair and on every Oblivion
///         pair whose content matches the PC record.
///     </para>
///     <para>
///         Every Skyrim console INFO field reads big-endian like the rest of the record (no TRDT, NAM1, CTDA, ANAM or
///         ENAM field equals PC only read little-endian; every one that equals PC does so read big-endian, and 2,279
///         CTDA Parameter #2 values differ in content); no INFO field takes the fixed little-endian overlay. Both
///         halves of a Skyrim pair carry form version 40 and the same record flags; the Oblivion console master is
///         little-endian. Every other game has no response group and never pairs here: Fallout 3 and New Vegas merge
///         their own split INFO records on the typed path (DialogueConditionParser.MergeSplitInfoRecords), by FormID,
///         and name the records they merged in DialogueRecord.MergedRecordOffsets (every big-endian record but the
///         one at the merged INFO's Offset), which <see cref="MergedRecordOffsets" /> reads beside the schema path's
///         response headers, so the load-order selection view holds each of those INFO once too.
///     </para>
/// </summary>
internal static class ConsoleSplitInfo
{
    // xEdit's TES5 response group (wbINFO's Response struct). The console halves hold TRDT, NAM1, SNAM and LNAM: NAM2
    // and NAM3, the editor's notes, are not stored on the console.
    private static readonly FrozenSet<string> SkyrimResponseGroup =
        new[] { "TRDT", "NAM1", "NAM2", "NAM3", "SNAM", "LNAM" }.ToFrozenSet(StringComparer.Ordinal);

    // xEdit's TES4 response group and the compiled script the console stores beside it (SCRV is SCRO's alternative in
    // the same script slot). The script's source, SCTX, and an old header, SCHD, stay with the base half.
    private static readonly FrozenSet<string> OblivionResponseGroup =
        new[] { "TRDT", "NAM1", "NAM2", "SCHR", "SCDA", "SCRO", "SCRV" }.ToFrozenSet(StringComparer.Ordinal);

    // The first Skyrim base-half signature the responses precede in the PC record (xEdit's wbINFO order).
    private static readonly FrozenSet<string> SkyrimAfterResponses =
        new[] { "CTDA", "CIS1", "CIS2", "RNAM", "ANAM", "TWAT", "ONAM" }.ToFrozenSet(StringComparer.Ordinal);

    // The first Oblivion base-half signature the responses precede in the PC record (xEdit's TES4 wbINFO order).
    private static readonly FrozenSet<string> OblivionAfterResponses =
        new[] { "CTDA", "CTDT", "TCLT", "TCLF", "SCHR", "SCHD", "SCDA", "SCTX", "SCRO", "SCRV" }
            .ToFrozenSet(StringComparer.Ordinal);

    // Oblivion's script block, which ends the PC record: SCHR and SCDA, then SCHD and SCTX, then SCRO and SCRV.
    private static readonly FrozenSet<string> OblivionScript =
        new[] { "SCHR", "SCHD", "SCDA", "SCTX", "SCRO", "SCRV" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    ///     The game's response group: Skyrim's TRDT, NAM1, NAM2, NAM3, SNAM and LNAM; Oblivion's TRDT, NAM1, NAM2 and
    ///     the compiled script SCHR, SCDA, SCRO and SCRV. Null for every other game (the game value, never a family):
    ///     none of them has a split INFO the schema path pairs.
    /// </summary>
    internal static FrozenSet<string>? ResponseSignatures(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Skyrim => SkyrimResponseGroup,
            BethesdaGame.Oblivion => OblivionResponseGroup,
            _ => null
        };
    }

    /// <summary>
    ///     Which half a stored INFO record is: <see cref="ConsoleSplitInfoHalf.Response" /> when it holds a NAM1 and
    ///     every subrecord is in <paramref name="responseSignatures" />, <see cref="ConsoleSplitInfoHalf.Base" /> when
    ///     it holds none of them, else <see cref="ConsoleSplitInfoHalf.Whole" />. The two definitions exclude each
    ///     other, so no record is both halves.
    /// </summary>
    internal static ConsoleSplitInfoHalf Classify(FrozenSet<string> responseSignatures,
        IReadOnlyList<RawSubrecord> subrecords)
    {
        ArgumentNullException.ThrowIfNull(responseSignatures);
        ArgumentNullException.ThrowIfNull(subrecords);
        var inGroup = 0;
        var hasLine = false;
        foreach (var subrecord in subrecords)
        {
            if (!responseSignatures.Contains(subrecord.Signature))
            {
                continue;
            }

            inGroup++;
            hasLine |= subrecord.Signature == "NAM1";
        }

        if (inGroup == 0)
        {
            return ConsoleSplitInfoHalf.Base;
        }

        return hasLine && inGroup == subrecords.Count ? ConsoleSplitInfoHalf.Response : ConsoleSplitInfoHalf.Whole;
    }

    /// <summary>
    ///     The pairs among one plugin's INFO records (every INFO record of the plugin, a record that could not be read
    ///     as <see cref="ConsoleSplitInfoHalf.Whole" />): each FormID with exactly two records, a base half and a
    ///     response half at a higher file offset. One record, three or more, two of one half, a whole record or the
    ///     response half first give no pair. In the order of the base halves' offsets.
    /// </summary>
    internal static List<ConsoleSplitInfoPair> FindPairs(IReadOnlyList<ConsoleSplitInfoCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var byFormId = new Dictionary<uint, (ConsoleSplitInfoCandidate First, ConsoleSplitInfoCandidate Second,
            int Count)>();
        foreach (var candidate in candidates)
        {
            if (!byFormId.TryGetValue(candidate.FormId, out var seen))
            {
                byFormId[candidate.FormId] = (candidate, default(ConsoleSplitInfoCandidate), 1);
            }
            else if (seen.Count == 1)
            {
                byFormId[candidate.FormId] = (seen.First, candidate, 2);
            }
            else
            {
                byFormId[candidate.FormId] = (seen.First, seen.Second, seen.Count + 1);
            }
        }

        var pairs = new List<ConsoleSplitInfoPair>();
        foreach (var (first, second, count) in byFormId.Values)
        {
            if (count != 2)
            {
                continue;
            }

            var lower = first.Offset <= second.Offset ? first : second;
            var higher = first.Offset <= second.Offset ? second : first;
            if (lower.Half == ConsoleSplitInfoHalf.Base && higher.Half == ConsoleSplitInfoHalf.Response &&
                lower.Offset < higher.Offset)
            {
                pairs.Add(new ConsoleSplitInfoPair(lower, higher));
            }
        }

        pairs.Sort((a, b) => a.Base.Offset.CompareTo(b.Base.Offset));
        return pairs;
    }

    /// <summary>
    ///     The typed INFO of a pair: the base half's, with the response half's lines and the two halves' result script
    ///     read as one (<see cref="MergeResultScripts" />). The extractors read nothing else from a response half
    ///     (Skyrim's SNAM and LNAM and Oblivion's NAM2 are not read into the typed INFO), and a base half holds no
    ///     TRDT, NAM1 or compiled script, so this is what the extractor reads from <see cref="Splice" />'s list
    ///     (ConsoleSplitInfoTests pins it, the result script included).
    /// </summary>
    internal static DialogueRecord Merge(DialogueRecord baseHalf, DialogueRecord responseHalf)
    {
        ArgumentNullException.ThrowIfNull(baseHalf);
        ArgumentNullException.ThrowIfNull(responseHalf);
        return baseHalf with
        {
            Responses = responseHalf.Responses,
            ResultScripts = MergeResultScripts(baseHalf.ResultScripts, responseHalf.ResultScripts),
            HasResultScript = baseHalf.HasResultScript || responseHalf.HasResultScript
        };
    }

    /// <summary>
    ///     A pair's result scripts read as one. Oblivion's script block is split between the halves: the response half
    ///     holds its compiled part (SCHR, SCDA, SCRO and SCRV) and the base half its source (SCTX, beside an SCHD the
    ///     extractor does not read), so the extractor builds a compiled script from one half and a source-only script
    ///     from the other, where <see cref="Splice" />'s list (SCHR, SCDA, SCHD, SCTX, SCRO, SCRV) gives ONE script:
    ///     the response half's compiled part, its reference table in the stored order the bytecode addresses by slot,
    ///     with the base half's source. So a half without a script gives the other half's; a source-only base script
    ///     (no bytecode, no references, no locals, not incomplete) beside one response script without a source gives
    ///     that response script with the base script's source. Measured on the Xbox 360 master
    ///     (TestOutput/matrix-plan-20261116/OB-INFO-SCRIPTS/measure/x360-script-shapes.txt): of 14,397 pairs, 3,545
    ///     hold both parts, 135 the source alone and 44 an SCHD alone (no script), every one in that shape; no base
    ///     half holds an empty SCTX. Any other shape keeps both halves' scripts, the response half's first (no measured
    ///     pair has one). A Skyrim half holds no script the extractor reads.
    /// </summary>
    private static List<DialogueResultScript> MergeResultScripts(
        List<DialogueResultScript> baseScripts, List<DialogueResultScript> responseScripts)
    {
        if (baseScripts.Count == 0)
        {
            return responseScripts;
        }

        if (responseScripts.Count == 0)
        {
            return baseScripts;
        }

        if (baseScripts is [{ } source] && responseScripts is [{ } compiled] && IsSourceOnly(source) &&
            compiled.SourceText is null && compiled.WithheldSourceReason is null)
        {
            return
            [
                compiled with
                {
                    SourceText = source.SourceText,
                    SourceTextOrigin = source.SourceTextOrigin
                }
            ];
        }

        return [.. responseScripts, .. baseScripts];
    }

    // A script holding its source and nothing the bytecode needs: no compiled bytes, references or locals, and not
    // marked incomplete (an ambiguous or malformed part).
    private static bool IsSourceOnly(DialogueResultScript script)
    {
        return !string.IsNullOrEmpty(script.SourceText) && script.CompiledData is not { Length: > 0 } &&
               script.ReferencedObjects.Count == 0 && script.Variables.Count == 0 &&
               !script.IsIncompleteExecutableBundle && script.WithheldSourceReason is null;
    }

    /// <summary>
    ///     A pair's stored subrecords in the PC record's order. Skyrim: the base half up to its first CTDA, CIS1, CIS2,
    ///     RNAM, ANAM, TWAT or ONAM, then the response half, then the rest of the base half. Oblivion: the base half up
    ///     to its first CTDA, CTDT, TCLT, TCLF or script subrecord, then the response half's TRDT, NAM1 and NAM2, then
    ///     the base half's other subrecords outside the script, then the script as SCHR and SCDA (response half), SCHD
    ///     and SCTX (base half), SCRO and SCRV (response half). Measured to give the PC master's order on 28,042 of
    ///     28,042 Skyrim pairs (less the NAM2 and NAM3 the console does not store) and on 14,387 of the 14,387 Oblivion
    ///     pairs whose content matches the PC record; plain concatenation gives it on 6,102 and 215. Throws for a game
    ///     without a response group (<see cref="ResponseSignatures" />), which never pairs.
    /// </summary>
    internal static List<RawSubrecord> Splice(BethesdaGame game, IReadOnlyList<RawSubrecord> baseHalf,
        IReadOnlyList<RawSubrecord> responseHalf)
    {
        ArgumentNullException.ThrowIfNull(baseHalf);
        ArgumentNullException.ThrowIfNull(responseHalf);
        return game switch
        {
            BethesdaGame.Skyrim => SpliceSkyrim(baseHalf, responseHalf),
            BethesdaGame.Oblivion => SpliceOblivion(baseHalf, responseHalf),
            _ => throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only the Skyrim and Oblivion Xbox 360 masters store split INFO records the schema path pairs.")
        };
    }

    /// <summary>
    ///     The file offsets of the stored INFO records a parse read into another INFO record, which the load-order
    ///     selection view leaves out of its index (LoadOrderSelectionView.FromParsedSources): on the schema path the
    ///     <see cref="GenericEsmRecord.SplitResponseDescriptor" /> of each generic record that has one (the response
    ///     halves on the Skyrim and Oblivion Xbox 360 masters), on the typed path the
    ///     <see cref="DialogueRecord.MergedRecordOffsets" /> of each typed INFO (on the Fallout 3 and New Vegas Xbox
    ///     360 and PS3 masters every record of an INFO but the one at its Offset: the record without the lines on
    ///     every INFO that has one). Read from one plugin's own parse; empty for every load without a console split
    ///     INFO.
    /// </summary>
    internal static HashSet<long> MergedRecordOffsets(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var offsets = new HashSet<long>();
        foreach (var record in records.GenericRecords)
        {
            if (record.SplitResponseDescriptor is { } responseHalf)
            {
                offsets.Add(responseHalf.Offset);
            }
        }

        foreach (var info in records.Dialogues)
        {
            offsets.UnionWith(info.MergedRecordOffsets);
        }

        return offsets;
    }

    private static List<RawSubrecord> SpliceSkyrim(IReadOnlyList<RawSubrecord> baseHalf,
        IReadOnlyList<RawSubrecord> responseHalf)
    {
        var at = FirstIndexOf(baseHalf, SkyrimAfterResponses);
        var spliced = new List<RawSubrecord>(baseHalf.Count + responseHalf.Count);
        for (var i = 0; i < at; i++)
        {
            spliced.Add(baseHalf[i]);
        }

        spliced.AddRange(responseHalf);
        for (var i = at; i < baseHalf.Count; i++)
        {
            spliced.Add(baseHalf[i]);
        }

        return spliced;
    }

    private static List<RawSubrecord> SpliceOblivion(IReadOnlyList<RawSubrecord> baseHalf,
        IReadOnlyList<RawSubrecord> responseHalf)
    {
        var at = FirstIndexOf(baseHalf, OblivionAfterResponses);
        var spliced = new List<RawSubrecord>(baseHalf.Count + responseHalf.Count);
        for (var i = 0; i < at; i++)
        {
            spliced.Add(baseHalf[i]);
        }

        AddWhere(spliced, responseHalf, signature => !OblivionScript.Contains(signature));
        for (var i = at; i < baseHalf.Count; i++)
        {
            if (!OblivionScript.Contains(baseHalf[i].Signature))
            {
                spliced.Add(baseHalf[i]);
            }
        }

        AddWhere(spliced, responseHalf, signature => signature is "SCHR" or "SCDA");
        AddWhere(spliced, baseHalf, signature => signature is "SCHD" or "SCTX");
        AddWhere(spliced, responseHalf, signature => signature is "SCRO" or "SCRV");
        return spliced;
    }

    private static void AddWhere(List<RawSubrecord> target, IReadOnlyList<RawSubrecord> source,
        Func<string, bool> take)
    {
        foreach (var subrecord in source)
        {
            if (take(subrecord.Signature))
            {
                target.Add(subrecord);
            }
        }
    }

    private static int FirstIndexOf(IReadOnlyList<RawSubrecord> subrecords, FrozenSet<string> signatures)
    {
        for (var i = 0; i < subrecords.Count; i++)
        {
            if (signatures.Contains(subrecords[i].Signature))
            {
                return i;
            }
        }

        return subrecords.Count;
    }
}
