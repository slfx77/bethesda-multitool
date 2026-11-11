using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Localization;

/// <summary>
///     Which string table a localized string field of a record reads, by the engine's loader class rather than
///     by the subrecord signature (docs/formats/localized-strings-record-views-20261029.md).
///     <para>
///         Read in the 2019 Fallout4.exe 1.10.155 with its PDB and verified independently (claims R1, R2, R8 of
///         the NG-LSTRINGS verdict): the PDB types 38 members as localized strings, 35 BGSLocalizedString
///         (.STRINGS), 2 BGSLocalizedStringDL (.DLSTRINGS: TESDescription::DescriptionText and
///         TESQuestStageItem::LogEntry) and 1 BGSLocalizedStringIL (.ILSTRINGS: TESResponse::ResponseText). So INFO
///         NAM1 reads .ILSTRINGS; DESC reads .DLSTRINGS in every record whose Load calls
///         TESDescription::LoadDescriptionData, and so do BOOK CNAM (a second TESDescription) and QUST CNAM (a stage
///         log entry); every other localized string reads .STRINGS. TESLoadScreen::LoadingText (LSCR DESC) and both
///         TESObjectDOOR texts (DOOR CNAM, ONAM) are BGSLocalizedString. The rule transfers to the Steam exe by
///         vtable slot and identical instruction runs (MESG DESC, BOOK DESC and CNAM, QUST CNAM, INFO NAM1, LSCR DESC,
///         DOOR CNAM).
///     </para>
///     <para>
///         Near miss: the kind by signature (DESC and CNAM from .DLSTRINGS, NAM1 from .ILSTRINGS): it moves
///         359 Fallout 4 values (LSCR DESC 358, DOOR CNAM 1) and 593 Fallout 76 values (LSCR DESC 439, QUST NAM1 122,
///         DOOR CNAM 32), Measured over the retail plugins.
///     </para>
///     <para>
///         Stated approximations: TERM DESC as .STRINGS is Inferred from one investigator tag at BGSTerminal::Load
///         (0x140307c22, a .STRINGS LoadChunk call) and no generated schema gives TERM a DESC field, so no retail
///         value tests it. The Fallout 76 kinds (its executable is encrypted) and the Skyrim kinds (TESV.exe's load
///         paths were not read) follow Fallout 4's classes: Inferred, and Measured to agree on every id a table
///         holds. Starfield and every older game return null (no rule), so their lstrings keep the placeholder.
///     </para>
/// </summary>
public static class LStringFieldKinds
{
    /// <summary>The engine's text for an id the table does not hold (ErrorStringC, built from this literal).</summary>
    public const string NotFoundText = "LOOKUP FAILED!";

    /// <summary>
    ///     The table a localized string field reads, or null when the game has no read rule (every game but Skyrim,
    ///     Fallout 4 and Fallout 76).
    /// </summary>
    public static LStringKind? For(BethesdaGame game, string recordSignature, string subrecordSignature)
    {
        ArgumentNullException.ThrowIfNull(recordSignature);
        ArgumentNullException.ThrowIfNull(subrecordSignature);
        if (game is not (BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76))
        {
            return null;
        }

        // TESResponse::ResponseText, the one BGSLocalizedStringIL member.
        if (string.Equals(recordSignature, "INFO", StringComparison.Ordinal) &&
            string.Equals(subrecordSignature, "NAM1", StringComparison.Ordinal))
        {
            return LStringKind.IlStrings;
        }

        // TESDescription::DescriptionText, except TESLoadScreen::LoadingText and the terminal's text, which are
        // BGSLocalizedString.
        if (string.Equals(subrecordSignature, "DESC", StringComparison.Ordinal))
        {
            return string.Equals(recordSignature, "LSCR", StringComparison.Ordinal) ||
                   string.Equals(recordSignature, "TERM", StringComparison.Ordinal)
                ? LStringKind.Strings
                : LStringKind.DlStrings;
        }

        // TESObjectBOOK's second TESDescription and TESQuestStageItem::LogEntry.
        if (string.Equals(subrecordSignature, "CNAM", StringComparison.Ordinal) &&
            (string.Equals(recordSignature, "BOOK", StringComparison.Ordinal) ||
             string.Equals(recordSignature, "QUST", StringComparison.Ordinal)))
        {
            return LStringKind.DlStrings;
        }

        return LStringKind.Strings;
    }

    /// <summary>The table's file extension, as the engine appends it.</summary>
    public static string TableExtension(LStringKind kind)
    {
        return kind switch
        {
            LStringKind.DlStrings => ".DLSTRINGS",
            LStringKind.IlStrings => ".ILSTRINGS",
            _ => ".STRINGS"
        };
    }

    /// <summary>
    ///     What a record view shows for an id its table does not hold: the engine's literal, followed by BMT's
    ///     annotation of the table and the id (owner call 7.1 at the design's recommendation).
    /// </summary>
    public static string NotFoundDisplay(uint stringId, LStringKind kind)
    {
        return $"{NotFoundText} ({TableExtension(kind)} 0x{stringId:X8})";
    }
}
