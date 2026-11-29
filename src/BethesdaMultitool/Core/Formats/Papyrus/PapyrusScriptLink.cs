namespace BethesdaMultitool.Core.Formats.Papyrus;

/// <summary>
///     A Papyrus script a record names, and the function of it a fragment runs (null: the whole script). Carried by a
///     script or fragment row of the records view; VMAD-DECODE sets it, and the row's link opens it in the Papyrus view
///     (<see cref="PapyrusScriptViewer" />, VMAD-PAPYRUS-LINK). Public because the public <c>EsmPropertyEntry</c>
///     carries it.
/// </summary>
public sealed record PapyrusScriptLink(string ScriptName, string? FunctionName);
