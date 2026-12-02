using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>
///     What an install's mission speech holds (TAC-SPEECH census: the Steam install's figures in brackets).
/// </summary>
/// <param name="MissionsMounted">Missions the mount resolves that parse [116].</param>
/// <param name="Missions">Missions with speech [55].</param>
/// <param name="Nodes">Speech nodes [1,248].</param>
/// <param name="Floating">Floating nodes [941].</param>
/// <param name="Windowed">Windowed nodes [307].</param>
/// <param name="Rows">Rows the view shows: keyed slots but the editor's <c>None</c> no file defines [4,333].</param>
/// <param name="RowsWithLine">Rows the game may choose: a non-empty line [3,959].</param>
/// <param name="RowsWithoutLine">Rows the game never chooses [374].</param>
/// <param name="WindowedRows">Rows of Windowed nodes [408].</param>
/// <param name="WindowedRowsWithVoice">Rows of Windowed nodes whose voice file the mount holds [251].</param>
/// <param name="Briefings">Missions with a briefing key [25].</param>
/// <param name="WorldTexts">Display World Text actions [113 by the read's byte census, not pinned].</param>
/// <param name="Debriefs">Add text to Debrief text list actions [86 by the read's byte census, not pinned].</param>
/// <param name="Unreached">Nodes nothing in their mission names (no unit property, no action).</param>
internal sealed record TacticsSpeechCounts(
    int MissionsMounted,
    int Missions,
    int Nodes,
    int Floating,
    int Windowed,
    int Rows,
    int RowsWithLine,
    int RowsWithoutLine,
    int WindowedRows,
    int WindowedRowsWithVoice,
    int Briefings,
    int WorldTexts,
    int Debriefs,
    int Unreached);

/// <summary>
///     The mission speech of a Fallout Tactics install (TAC-SPEECH): every mission the layered mount resolves (loose
///     <c>core\</c> first, then <c>core\*.bos</c>; 116 paths on Steam), each read once (<see
///     cref="TacticsMissionSpeech" />) and kept when it holds speech (55). The population is TacticsRecordSource's
///     (every distinct mounted <c>.mis</c> path that parses, in ordinal path order ignoring case), so the TMIS and TTRG
///     FormIDs computed here (<see cref="MissionFormId" />, <see cref="TriggerFormId" />) are the Records tab's.
/// </summary>
internal sealed class TacticsSpeechInstall
{
    private readonly TacticsRecordIdAssignment _missionIds;
    private readonly TacticsRecordIdAssignment _triggerIds;

    private TacticsSpeechInstall(List<TacticsMissionSpeech> missions, int mounted,
        TacticsRecordIdAssignment missionIds, TacticsRecordIdAssignment triggerIds)
    {
        Missions = missions;
        _missionIds = missionIds;
        _triggerIds = triggerIds;
        Counts = Count(missions, mounted);
    }

    /// <summary>The missions with speech, in mounted path order.</summary>
    public IReadOnlyList<TacticsMissionSpeech> Missions { get; }

    /// <summary>What the install holds.</summary>
    public TacticsSpeechCounts Counts { get; }

    /// <summary>The TMIS record's FormID of a mission, or 0.</summary>
    /// <param name="mission">The mission.</param>
    /// <returns>The FormID, or 0.</returns>
    public uint MissionFormId(TacticsMissionSpeech mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        return _missionIds.Ids.GetValueOrDefault(mission.Path);
    }

    /// <summary>The TTRG record's FormID of a trigger, or 0.</summary>
    /// <param name="trigger">The trigger.</param>
    /// <returns>The FormID, or 0.</returns>
    public uint TriggerFormId(TacticsSpeechTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        return _triggerIds.Ids.GetValueOrDefault(trigger.Key);
    }

    /// <summary>
    ///     Reads the install <paramref name="path" /> belongs to (its root, its <c>core</c> folder, or a file inside
    ///     it; <see cref="InstallRootOf" />); a path in no Tactics install is mounted as an install root.
    /// </summary>
    /// <param name="path">The install, a folder or a file inside it.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The install's speech.</returns>
    public static TacticsSpeechInstall Read(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var root = InstallRootOf(path) ?? path;
        using var files = GameFileSystem.OpenGameRoot(GameProfiles.For(BethesdaGame.FalloutTactics), root);
        return Read(files, cancellationToken);
    }

    /// <summary>Reads every mission a mounted install exposes.</summary>
    /// <param name="files">The mount.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The install's speech.</returns>
    public static TacticsSpeechInstall Read(IGameFileSystem files, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        var generic = new TacticsSpeechDictionary();
        var genericBytes = files.TryReadAllBytes(TacticsSpeechDictionary.GenericFile);
        if (genericBytes is not null)
        {
            generic.Load(genericBytes, TacticsSpeechDictionary.GenericFile);
        }

        var seen = new HashSet<string>(VfsPath.Comparer);
        var paths = new List<string>();
        var triggerKeys = new List<string>();
        var missions = new List<TacticsMissionSpeech>();
        foreach (var entry in files.EnumerateFiles().OrderBy(static e => e.Path, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = VfsPath.Normalize(entry.Path);
            if (!path.EndsWith(".mis", StringComparison.OrdinalIgnoreCase) || !seen.Add(path))
            {
                continue;
            }

            if (files.TryReadAllBytes(entry.Path) is not { } bytes
                || !TacticsMissionFile.TryParse(bytes, Path.GetFileName(path), out var file, out _)
                || !TacticsMissionWorld.TryParse(file, out var world, out _))
            {
                continue;
            }

            paths.Add(path);
            triggerKeys.AddRange(TacticsTriggerRecords.KeysOf(path, world.Triggers).Select(static key => key.Key));
            var mission = TacticsMissionSpeech.Read(path, world, files, generic);
            if (mission.HasSpeech)
            {
                missions.Add(mission);
            }
        }

        return new TacticsSpeechInstall(missions, paths.Count,
            TacticsRecordIds.Assign(TacticsRecordIds.MissionDomain, paths),
            TacticsRecordIds.Assign(TacticsRecordIds.TriggerDomain, triggerKeys));
    }

    /// <summary>
    ///     The root of the Fallout Tactics install <paramref name="path" /> belongs to: the folder itself when its
    ///     markers match, else the install the classic locator finds walking up from the path (so <c>core</c> and a
    ///     file inside it resolve too); null when the path is in no Tactics install.
    /// </summary>
    /// <param name="path">A directory or a file.</param>
    /// <returns>The install root, or null.</returns>
    public static string? InstallRootOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return null;
        }

        (GameProfile Profile, string Root)? located;
        if (Directory.Exists(full) && ClassicGameLocator.DetectFromDirectory(full) is { } profile)
        {
            located = (profile, full);
        }
        else
        {
            located = ClassicGameLocator.DetectRootForFile(full);
        }

        return located is { } hit && hit.Profile.Game == BethesdaGame.FalloutTactics ? hit.Root : null;
    }

    private static TacticsSpeechCounts Count(List<TacticsMissionSpeech> missions, int mounted)
    {
        var nodes = missions.SelectMany(static mission => mission.Nodes).ToList();
        var lines = nodes.SelectMany(static play => play.Lines).ToList();
        var windowed = nodes.Where(static play => play.Node.Mode == TacticsSpeechMode.Windowed)
            .SelectMany(static play => play.Lines).ToList();
        return new TacticsSpeechCounts(
            mounted,
            missions.Count,
            nodes.Count,
            nodes.Count(static play => play.Node.Mode == TacticsSpeechMode.Floating),
            nodes.Count(static play => play.Node.Mode == TacticsSpeechMode.Windowed),
            lines.Count,
            lines.Count(static line => line.IsChosen),
            lines.Count(static line => !line.IsChosen),
            windowed.Count,
            windowed.Count(static line => line.Voice is not null),
            missions.Count(static mission => mission.Briefing is not null),
            missions.Sum(static mission => mission.WorldTexts.Count),
            missions.Sum(static mission => mission.Debriefs.Count),
            nodes.Count(static play => play.Reaches.Count == 0));
    }
}
