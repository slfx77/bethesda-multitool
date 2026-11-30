using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The records of a Fallout (1997) or Fallout 2 (1998) install, as <see cref="ClassicGameAnalyzer" /> loads them:
///     the prototypes (<see cref="FalloutRecordSource" />, through its own mount, unchanged), then, through ONE
///     <see cref="FalloutScriptInstall" /> opened here and disposed before the load returns, the scripts
///     (<see cref="FalloutScriptRecordSource" />) and the message files (<see cref="FalloutMessageRecordSource" />).
///     COST: every script and message file is READ at every open (inflated from its DAT: 3.5 and 15.5 MB of scripts,
///     2.0 and 4.2 MB of message files on the Fallout and Fallout 2 CDs), and the script bytes and message entries stay
///     with the records; nothing is DECODED and no map is read: a script's view decodes its bytes when it is shown, and
///     the Dialogue tab reads the conversations and the maps on its own first open. The opt-in benchmark
///     FalloutInstallRecordsRetailTests.TheLoadCostOfTheScriptAndMessageRecords prints the load's time (not run yet).
/// </summary>
internal static class FalloutInstallRecords
{
    /// <summary>Appends every record of an install.</summary>
    /// <param name="installRoot">The install root (the folder holding the DATs).</param>
    /// <param name="game">Fallout1 or Fallout2.</param>
    /// <param name="records">The collection the records are appended to.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static void Populate(
        string installRoot, BethesdaGame game, RecordCollection records, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentNullException.ThrowIfNull(records);
        FalloutRecordSource.Populate(installRoot, records, game, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        using var install = FalloutScriptInstall.Open(game, installRoot);
        Populate(install, records, cancellationToken);
    }

    /// <summary>Appends the script and message-file records of an open install.</summary>
    /// <param name="install">The install.</param>
    /// <param name="records">The collection the records are appended to.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal static void Populate(
        FalloutScriptInstall install, RecordCollection records, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(records);
        FalloutScriptRecordSource.Populate(install, records, cancellationToken);
        FalloutMessageRecordSource.Populate(install, records, cancellationToken);
    }
}
