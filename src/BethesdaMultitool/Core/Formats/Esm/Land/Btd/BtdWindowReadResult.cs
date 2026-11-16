namespace BethesdaMultitool.Core.Formats.Esm.Land.Btd;

/// <summary>
///     What one <see cref="BtdFile.ReadLevelWindow" /> call read. The call never throws for a block that fails to
///     decode: it leaves that block's samples 0 and counts it here, and the caller chooses what a failure means (a
///     viewer draws and logs once; the command line exits 1), as <c>BtdHeightSource</c>'s tolerant and strict reads do.
/// </summary>
/// <param name="BlocksRead">
///     The stored blocks of levels 3 down to the window's level that the window touches inside the file and that
///     decoded, each counted once (0 for a level-4 window, which reads the base arrays only).
/// </param>
/// <param name="FailedBlockCount">The touched blocks that failed to decode; their samples read 0.</param>
/// <param name="FirstFailureMessage">
///     The first failed block's level, block position and exception message ("level 1 block (1, 1): ..."), or null
///     when no block failed.
/// </param>
internal sealed record BtdWindowReadResult(int BlocksRead, int FailedBlockCount, string? FirstFailureMessage);
