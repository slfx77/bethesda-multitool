namespace BethesdaMultitool.Core.Semantic;

/// <summary>
///     Maps file-local FormIDs through an ESM file's master list.
/// </summary>
internal sealed class EsmFormIdLoadOrderMapper
{
    private readonly EsmLoadOrderFile _file;
    private readonly bool _flattenToBase;
    private readonly IReadOnlyDictionary<string, int> _loadIndexByFileName;

    public EsmFormIdLoadOrderMapper(
        EsmLoadOrderFile file,
        IReadOnlyDictionary<string, int> loadIndexByFileName,
        bool flattenToBase)
    {
        _file = file;
        _loadIndexByFileName = loadIndexByFileName;
        _flattenToBase = flattenToBase;
    }

    internal uint? MapScriptReference(uint formId)
    {
        var local = (byte)(formId >> 24);
        var masters = _file.Header.Masters;
        return local == masters.Count || (local < masters.Count && _loadIndexByFileName.ContainsKey(masters[local]))
            ? Map(formId) : null;
    }

    /// <summary>Rewrites a file-local FormID's load-order byte to the merged load order (or flattens it to the base index).</summary>
    public uint Map(uint formId)
    {
        if (formId == 0)
        {
            return 0;
        }

        var localId = formId & 0x00FFFFFFu;
        if (_flattenToBase)
        {
            return localId;
        }

        var fileIndex = (byte)(formId >> 24);
        if (fileIndex < _file.Header.Masters.Count)
        {
            var masterName = _file.Header.Masters[fileIndex];
            return _loadIndexByFileName.TryGetValue(masterName, out var masterLoadIndex)
                ? ((uint)masterLoadIndex << 24) | localId
                : formId;
        }

        if (fileIndex == _file.Header.Masters.Count)
        {
            return ((uint)_file.LoadIndex << 24) | localId;
        }

        return formId;
    }
}
