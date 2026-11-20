namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     A procedure name a script stores BY NAME into a script variable (store_global with a string value:
///     NCJIMMYJ.Node007 stores "Node007" into variable 34), the candidates of a call chosen at run time that looks that
///     variable up (lookup_string_proc).
/// </summary>
/// <param name="Offset">The store_global's offset.</param>
/// <param name="Caller">The index of the procedure whose body holds it; null in the init code.</param>
/// <param name="Variable">The script variable's number.</param>
/// <param name="Name">The stored text.</param>
/// <param name="Procedure">
///     The index of the procedure with that name (compared ignoring case), or null when none has it.
/// </param>
internal sealed record FalloutScriptStoredName(int Offset, int? Caller, int Variable, string Name, int? Procedure);
