using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The name of a Fallout 4 cell's precombined mesh (FO4-PRECOMBINE rule R7; N1, X3, Measured in D14 and D26): the
///     game builds <c>PreCombined\%08X_%08X_OC.NIF</c> from the cell and the mesh key, and a cell a DLC plugin defines
///     names its plugin's folder.
/// </summary>
/// <remarks>
///     The defining plugin is the plugin the CELL FormID's file index names in the file that holds the parsed record,
///     captured at parse (<see cref="DefiningPlugin" />), so a rebased or merged cell keeps it. An ESL cell is Open.
/// </remarks>
internal static class PrecombinedMeshPath
{
    /// <summary>The base master, whose cells name the root folder.</summary>
    internal const string BaseMaster = "Fallout4.esm";

    /// <summary>
    ///     The mesh path, relative to <c>meshes\</c>: <c>PreCombined\{id:X8}_{key:X8}_OC.NIF</c> when the defining plugin
    ///     is Fallout4.esm or unknown, else <c>PreCombined\{plugin}\{id:X8}_{key:X8}_OC.NIF</c>, with
    ///     <c>id = cellFormId &amp; 0x00FFFFFF</c> and the key with its flag bits.
    /// </summary>
    /// <param name="cellFormId">The CELL FormID, file-local or rebased: only its low 24 bits are used.</param>
    /// <param name="key">The mesh key as stored, flag bits 31 and 30 included.</param>
    /// <param name="definingPlugin">The plugin file name that defines the cell, or null when unknown.</param>
    /// <returns>The model path, as a record's MODL would name it.</returns>
    internal static string For(uint cellFormId, uint key, string? definingPlugin)
    {
        var id = cellFormId & 0x00FFFFFF;
        return string.IsNullOrEmpty(definingPlugin) ||
               string.Equals(definingPlugin, BaseMaster, StringComparison.OrdinalIgnoreCase)
            ? string.Create(CultureInfo.InvariantCulture, $"PreCombined\\{id:X8}_{key:X8}_OC.NIF")
            : string.Create(CultureInfo.InvariantCulture, $"PreCombined\\{definingPlugin}\\{id:X8}_{key:X8}_OC.NIF");
    }

    /// <summary>
    ///     The plugin a file-local FormID's top byte names: <c>masters[h]</c> when <c>h = id &gt;&gt; 24</c> is below the
    ///     master count, else the file itself.
    /// </summary>
    /// <param name="fileLocalFormId">The FormID as the file stores it.</param>
    /// <param name="masters">The file's masters in TES4 order, or null when unknown.</param>
    /// <param name="pluginFileName">The file's own name, or null when unknown (a memory dump).</param>
    /// <returns>The defining plugin's file name, or null when unknown.</returns>
    internal static string? DefiningPlugin(uint fileLocalFormId, IReadOnlyList<string>? masters, string? pluginFileName)
    {
        var fileIndex = (int)(fileLocalFormId >> 24);
        return masters is not null && fileIndex < masters.Count ? masters[fileIndex] : pluginFileName;
    }
}
