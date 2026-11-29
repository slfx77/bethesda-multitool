using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Papyrus;

/// <summary>
///     The Papyrus view's content for a script a record names (VMAD-PAPYRUS-LINK; design D10, D11): the script is
///     read through the plugin's own Data folder mount (<see cref="GameFileSystem.OpenDataFolder" />: loose files
///     first, then the archives in file name order, BSAs before BA2s) at
///     <see cref="PapyrusScriptLocator.CandidatePath" />, parsed, decompiled and listed; for a fragment, its function
///     is also decompiled alone. Every way a request can end is a <see cref="PapyrusScriptOutcome" /> with a message
///     from the catalog (PapyrusView_* resources): a missing, unreadable or refused script never throws. The records
///     panel's script and fragment links and <c>papyrus script</c> read <see cref="OpenForPlugin" />; the Archive
///     Browser's View Papyrus reads <see cref="FromBytes" /> on the entry it extracted.
///     <para>
///         The mount's order is the existing rule, not the engine's: Skyrim's Update.bsa sorts after
///         Skyrim - Misc.bsa and would lose to it (design D11). Measured on the installs (design D11): every one of
///         Skyrim's 9,357 VMAD script names resolves, 5,046 of Fallout 4's 5,068, 5,650 of Fallout 76's 5,720 (under
///         Scripts\Client\) and 3,253 of Starfield's 3,278; Starfield's PEX (game 4, version 3.12) is refused by
///         <see cref="PexParser" />, and Fallout 76's client copies hold none of 61 sampled fragment functions.
///     </para>
/// </summary>
internal static class PapyrusScriptViewer
{
    /// <summary>
    ///     Opens <paramref name="link" /> through the Data folder of <paramref name="pluginPath" /> (the folder that
    ///     holds the plugin) for <paramref name="game" />. No plugin file (a memory dump, a save, a path that is
    ///     gone) gives <see cref="PapyrusScriptOutcome.NoDataFolder" />; a game without Papyrus gives
    ///     <see cref="PapyrusScriptOutcome.NoLocation" /> without mounting anything. The mount shares archive handles
    ///     through <see cref="ArchiveHandleRegistry.Shared" /> and is disposed before this returns. Runs off the UI
    ///     thread: the first lookup of a folder parses the archive tables it passes.
    /// </summary>
    internal static PapyrusScriptView OpenForPlugin(string? pluginPath, BethesdaGame game, PapyrusScriptLink link,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(strings);
        if (string.IsNullOrEmpty(pluginPath) || !File.Exists(pluginPath)
            || Path.GetDirectoryName(Path.GetFullPath(pluginPath)) is not { Length: > 0 } folder)
        {
            return NoDataFolder(link, strings);
        }

        if (PapyrusScriptLocator.CandidatePath(game, link.ScriptName) is not { } path)
        {
            return NoLocation(link, strings);
        }

        try
        {
            using var data = GameFileSystem.OpenDataFolder(folder, registry: ArchiveHandleRegistry.Shared);
            return Open(data, folder, game, link, strings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A folder that fails to list or a mount that fails to release: stated, never a crash of the caller.
            return Unreadable(path, ex.Message, link.FunctionName, strings);
        }
    }

    /// <summary>
    ///     Opens <paramref name="link" /> in <paramref name="data" />, a mounted Data folder named
    ///     <paramref name="dataFolder" /> in the not-found message. Fallout 76's missing function adds that its install
    ///     holds client copies of its scripts.
    /// </summary>
    internal static PapyrusScriptView Open(IGameFileSystem data, string dataFolder, BethesdaGame game,
        PapyrusScriptLink link, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(dataFolder);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(strings);
        if (PapyrusScriptLocator.CandidatePath(game, link.ScriptName) is not { } path)
        {
            return NoLocation(link, strings);
        }

        if (data.TryReadAllBytesBounded(path, PexParser.MaximumFileSize) is not { } read)
        {
            return Stated(PapyrusScriptOutcome.NotFound, strings.Format(Keys.NotFound, path, dataFolder), path,
                link.FunctionName);
        }

        var view = FromBytes(read.Data, path, SourceName(read.Entry.Source), link.FunctionName, strings);
        return view.Outcome == PapyrusScriptOutcome.FunctionMissing && game == BethesdaGame.Fallout76
            ? view with { Message = strings.Format(Keys.FunctionMissingClient, path, link.FunctionName) }
            : view;
    }

    /// <summary>
    ///     Parses, decompiles and lists <paramref name="bytes" />, the script at <paramref name="virtualPath" /> read
    ///     from <paramref name="source" /> (an archive's or a folder's name), and decompiles
    ///     <paramref name="functionName" /> alone when one is given (<see cref="PexDecompiler.DecompileFunction" />).
    ///     The parser's and the decompiler's refusals (the exceptions <c>papyrus decompile</c> reports) give
    ///     <see cref="PapyrusScriptOutcome.Refused" /> with their message; a function the script lacks gives
    ///     <see cref="PapyrusScriptOutcome.FunctionMissing" /> with the whole source still shown.
    /// </summary>
    internal static PapyrusScriptView FromBytes(byte[] bytes, string virtualPath, string source,
        string? functionName, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(virtualPath);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(strings);
        string fullSource;
        string listing;
        string? function;
        try
        {
            var file = PexParser.Parse(bytes);
            fullSource = PexDecompiler.Decompile(file);
            listing = PexDisassembler.Disassemble(file);
            function = string.IsNullOrEmpty(functionName) ? null : PexDecompiler.DecompileFunction(file, functionName);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            return Refused(virtualPath, ex.Message, functionName, strings);
        }

        if (!string.IsNullOrEmpty(functionName) && function is null)
        {
            return new PapyrusScriptView(PapyrusScriptOutcome.FunctionMissing,
                strings.Format(Keys.FunctionMissing, virtualPath, functionName), virtualPath, functionName, null,
                fullSource, listing);
        }

        return new PapyrusScriptView(PapyrusScriptOutcome.Opened, strings.Format(Keys.Opened, virtualPath, source),
            virtualPath, functionName, function, fullSource, listing);
    }

    /// <summary>
    ///     The script at <paramref name="virtualPath" /> was read, but the parser or the decompiler refused it.
    /// </summary>
    private static PapyrusScriptView Refused(string virtualPath, string reason, string? functionName,
        IStringCatalog strings)
    {
        return Stated(PapyrusScriptOutcome.Refused, strings.Format(Keys.Refused, virtualPath, reason), virtualPath,
            functionName);
    }

    /// <summary>
    ///     The bytes of <paramref name="virtualPath" /> could not be read (an archive entry that fails to extract).
    /// </summary>
    internal static PapyrusScriptView Unreadable(string virtualPath, string reason, string? functionName,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return Stated(PapyrusScriptOutcome.Unreadable, strings.Format(Keys.Unreadable, virtualPath, reason),
            virtualPath, functionName);
    }

    /// <summary>The view for a session with no folder to read from (a record from a memory dump).</summary>
    internal static PapyrusScriptView NoDataFolder(PapyrusScriptLink link, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(strings);
        return Stated(PapyrusScriptOutcome.NoDataFolder, strings.Format(Keys.NoDataFolder, link.ScriptName), null,
            link.FunctionName);
    }

    private static PapyrusScriptView NoLocation(PapyrusScriptLink link, IStringCatalog strings)
    {
        return Stated(PapyrusScriptOutcome.NoLocation, strings.Format(Keys.NoLocation, link.ScriptName), null,
            link.FunctionName);
    }

    private static PapyrusScriptView Stated(PapyrusScriptOutcome outcome, string message, string? virtualPath,
        string? functionName)
    {
        return new PapyrusScriptView(outcome, message, virtualPath, functionName, null, null, null);
    }

    /// <summary>
    ///     A read's layer by name: the archive's file name ("Skyrim - Misc.bsa") or the loose root's folder name
    ///     (GameFileEntry.Source is the layer's label: the archive path or the loose root).
    /// </summary>
    private static string SourceName(string source)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));
        return name.Length > 0 ? name : source;
    }

    private static class Keys
    {
        internal const string Opened = "PapyrusView_Opened";
        internal const string NotFound = "PapyrusView_NotFound";
        internal const string Unreadable = "PapyrusView_Unreadable";
        internal const string Refused = "PapyrusView_Refused";
        internal const string FunctionMissing = "PapyrusView_FunctionMissing";
        internal const string FunctionMissingClient = "PapyrusView_FunctionMissingClient";
        internal const string NoLocation = "PapyrusView_NoLocation";
        internal const string NoDataFolder = "PapyrusView_NoDataFolder";
    }
}
