namespace BethesdaMultitool.Core.Repack;

/// <summary>
///     Information about source folder contents.
/// </summary>
public sealed record SourceInfo
{
    public int VideoFiles { get; init; }
    public int MusicFiles { get; init; }
    public int BsaFiles { get; init; }
    public int EsmFiles { get; init; }
    public int EspFiles { get; init; }

    /// <summary>
    ///     1 when <c>Data\final_master_xml.dat</c> exists, else 0: the one container the menus phase
    ///     unpacks (it writes one loose document per entry, a count known only after the run).
    /// </summary>
    public int MenuFiles { get; init; }

    public int TotalFiles => VideoFiles + MusicFiles + BsaFiles + MenuFiles + EsmFiles + EspFiles;
}
