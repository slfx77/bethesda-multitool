namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>
///     The stable identities of the Fallout Tactics world catalog, each derived from a mission's path in the install's
///     mount, never from enumeration order: <c>tactics/mission/campaigns/missions/core/mission01.mis</c> is the copy the
///     game loads for that path, its entry, its document and its frame.
/// </summary>
/// <remarks>
///     <para>
///         The path is the virtual path the mount spells (relative to <c>core</c>), lower-cased, with forward slashes: the
///         mount resolves paths without regard to case, so one key names one mission however a layer spells it (retail spells
///         the special encounters both <c>MissionZ01.mis</c> and <c>missionZ12.mis</c>). That is also the path Explore's
///         Assets tree shows, so a browsed mission maps to its entry without reading anything.
///     </para>
///     <para>
///         A copy the mount shadows (the archived copy of a mission the 1.27 patch overrides with a loose file; 12 on retail)
///         keeps the winning copy's identity plus <c>@</c> and the name of the layer holding it, for example
///         <c>tactics/mission/campaigns/missions/core/mission01.mis@mis-core_a.bos</c>.
///     </para>
/// </remarks>
internal static class TacticsWorldIds
{
    /// <summary>The prefix of mission entries, documents and frames.</summary>
    public const string MissionPrefix = "tactics/mission/";

    /// <summary>The prefix of the entries that list an archive the mount cannot open.</summary>
    public const string ArchivePrefix = "tactics/archive/";

    /// <summary>The campaign missions (<c>campaigns/missions/core</c>).</summary>
    public const string CampaignGroup = "tactics.campaign";

    /// <summary>The special encounters (<c>campaigns/missions/special</c>).</summary>
    public const string SpecialGroup = "tactics.special";

    /// <summary>The random missions (<c>campaigns/missions/random</c>).</summary>
    public const string RandomGroup = "tactics.random";

    /// <summary>The tutorials (<c>campaigns/missions/tutorials</c>).</summary>
    public const string TutorialsGroup = "tactics.tutorials";

    /// <summary>The multiplayer maps (<c>missions</c>), with one subgroup per mode directory.</summary>
    public const string MultiplayerGroup = "tactics.multiplayer";

    /// <summary>The editor's example (<c>editor</c>).</summary>
    public const string EditorGroup = "tactics.editor";

    /// <summary>Any mission elsewhere in the mount.</summary>
    public const string OtherGroup = "tactics.other";

    /// <summary>The archives the mount cannot open.</summary>
    public const string UnreadableGroup = "tactics.unreadable";

    /// <summary>The lower-case, forward-slash key of a virtual path, the part of a mission identity after the prefix.</summary>
    /// <param name="path">The virtual path, with either separator, in any case.</param>
    /// <returns>The key.</returns>
    public static string Key(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return path.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
    }

    /// <summary>The identity of the copy of a mission the game loads.</summary>
    /// <param name="path">The mission's virtual path.</param>
    /// <returns>The identity.</returns>
    public static string Mission(string path)
    {
        return MissionPrefix + Key(path);
    }

    /// <summary>The identity of a copy the mount shadows.</summary>
    /// <param name="path">The mission's virtual path.</param>
    /// <param name="layerKey">The name of the layer holding the copy (an archive file name, or <c>loose</c>).</param>
    /// <returns>The identity.</returns>
    public static string ShadowedCopy(string path, string layerKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(layerKey);
        return Mission(path) + "@" + layerKey.ToLowerInvariant();
    }

    /// <summary>The identity of an archive the mount cannot open.</summary>
    /// <param name="archiveName">The archive's file name.</param>
    /// <returns>The identity.</returns>
    public static string Archive(string archiveName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archiveName);
        return ArchivePrefix + archiveName.ToLowerInvariant();
    }

    /// <summary>The subgroup of one multiplayer mode directory.</summary>
    /// <param name="mode">The directory name under <c>missions</c>, such as <c>CTF</c>.</param>
    /// <returns>The group identity.</returns>
    public static string MultiplayerMode(string mode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mode);
        return MultiplayerGroup + "/" + mode.ToLowerInvariant();
    }
}
