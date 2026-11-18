using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The game whose words a loaded collection's records take in the record panel (the kind line, RecordKindNames).
///     A TES3 load (<see cref="RecordCollection.IsTes3" /> set) answers Morrowind here; every other collection answers
///     its own Game. A Morrowind plugin loads with its game Morrowind since MW-GAME-IDENTITY (the file analyzer asks
///     GameDetector for a TES3 file; before, it read the game from a TES4 header only and Tes3RecordParser copied
///     Unknown into the collection), so on every loader route both branches give Morrowind; the IsTes3 branch serves a
///     collection built with TES3 framing and no game.
/// </summary>
internal static class RecordNamesGame
{
    /// <summary>The game whose names <paramref name="records" /> take; Unknown without a collection.</summary>
    /// <param name="records">The loaded collection (the session's effective records), or null.</param>
    /// <returns>Morrowind for a TES3 load, else the collection's game.</returns>
    internal static BethesdaGame Of(RecordCollection? records)
    {
        if (records is null)
        {
            return BethesdaGame.Unknown;
        }

        return records.IsTes3 ? BethesdaGame.Morrowind : records.Game;
    }

    /// <summary>
    ///     The kind of a record of <paramref name="signature" /> in <paramref name="records" />, in a modder's words
    ///     (RecordKindNames.For with <see cref="Of" />); null without a signature.
    /// </summary>
    /// <param name="signature">The record's four-character signature, or null.</param>
    /// <param name="records">The loaded collection, or null.</param>
    /// <returns>The kind, or null.</returns>
    internal static string? KindOf(string? signature, RecordCollection? records)
    {
        return signature is null ? null : RecordKindNames.For(signature, Of(records));
    }
}
