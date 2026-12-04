using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>What a Fallout Tactics install's Dialogue view holds.</summary>
/// <param name="Missions">Quest nodes: the missions with speech.</param>
/// <param name="Topics">Listed topics: briefings, nodes, world text and debrief lists.</param>
/// <param name="Rows">Rows of every topic.</param>
/// <param name="Speakers">Speaker ids.</param>
internal sealed record TacticsDialogueCounts(int Missions, int Topics, int Rows, int Speakers);

/// <summary>
///     The mission speech of a Fallout Tactics install as the Dialogue tab shows it (TAC-SPEECH): a projection of <see
///     cref="TacticsSpeechInstall" />, which reads it as BOS.exe plays it, onto the tab's own tree, with no parallel UI
///     and no record made. Each mission with speech is a quest node named by its file stem (its editor id the mounted
///     path). Its listed topics, in order: the briefing (when it has one), each speech node in stored order (titled by
///     its first readable line, with its source name and mode in the picker; its rows every slot with a key, the
///     editor's None no file defines left out, each the line it shows or a note that the game never chooses it), then
///     the mission's world texts and its debrief texts. A node's speaker is the units the mission names that play it, joined (a Random
///     Speech names a unit for a Floating node only, as only those are barked), else the node's own name; one speaker
///     id per distinct name over the install. The game offers no choice, so no topic is a reply and no row offers one:
///     the random pick is the count line, the event a row posts its end line, how a node is reached its Details. Every
///     id is a view id (<see cref="ClassicDialogueIds" />); every row and topic answers the panes through the classic
///     seam (<see cref="TacticsLineDetail" />, <see cref="TacticsTopicDetail" />). Built on the Dialogue tab's first
///     open.
/// </summary>
internal sealed class TacticsDialogueView : IClassicDialogueView
{
    private readonly Dictionary<uint, string> _speakerDetails;

    private TacticsDialogueView(DialogueTreeResult tree, FormIdResolver names, Dictionary<uint, string> speakerDetails,
        List<TacticsDialogueMission> missions, TacticsSpeechInstall install, TacticsDialogueCounts counts)
    {
        Tree = tree;
        Names = names;
        _speakerDetails = speakerDetails;
        Missions = missions;
        Install = install;
        Counts = counts;
    }

    /// <summary>The tree the tab reads: one quest node per mission with speech.</summary>
    public DialogueTreeResult Tree { get; }

    /// <summary>The names of the view ids: missions (editor id: the mounted path) and speakers.</summary>
    public FormIdResolver Names { get; }

    /// <summary>The missions, in mounted path order.</summary>
    public IReadOnlyList<TacticsDialogueMission> Missions { get; }

    /// <summary>The install's speech the view projects.</summary>
    public TacticsSpeechInstall Install { get; }

    /// <summary>What the view holds.</summary>
    public TacticsDialogueCounts Counts { get; }

    /// <summary>
    ///     A speaker's second text in the picker: its mission, or how many missions it speaks in; for a node's own name
    ///     (the mission names no unit that plays it) that no such unit is named.
    /// </summary>
    /// <param name="speakerFormId">A speaker's view id.</param>
    /// <returns>The text, or null.</returns>
    public string? SpeakerDetail(uint speakerFormId)
    {
        return _speakerDetails.GetValueOrDefault(speakerFormId);
    }

    /// <summary>Nothing to add: every Tactics topic is listed under its mission.</summary>
    /// <param name="index">The index of topic and row ids to their topics.</param>
    public void AddTo(Dictionary<uint, TopicDialogueNode> index)
    {
        ArgumentNullException.ThrowIfNull(index);
    }

    /// <summary>
    ///     Reads the view of the install <paramref name="path" /> belongs to (its root, its <c>core</c> folder or a
    ///     file inside it; <see cref="TacticsSpeechInstall.InstallRootOf" />). The Dialogue tab calls it off the UI
    ///     thread on its first populate.
    /// </summary>
    /// <param name="path">The install, a folder or a file inside it.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The view.</returns>
    public static TacticsDialogueView Read(string path, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(strings);
        return Build(TacticsSpeechInstall.Read(path, cancellationToken), strings, cancellationToken);
    }

    /// <summary>The view of an install's speech.</summary>
    /// <param name="install">The install's speech.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <param name="cancellationToken">Cancels the building.</param>
    /// <returns>The view.</returns>
    public static TacticsDialogueView Build(TacticsSpeechInstall install, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(strings);
        var builder = new Builder(install, strings);
        foreach (var mission in install.Missions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            builder.Add(mission);
        }

        return builder.View();
    }

    /// <summary>Projects the missions one by one, taking their ids in order.</summary>
    private sealed class Builder(TacticsSpeechInstall install, IStringCatalog strings)
    {
        private readonly ClassicDialogueIds _ids = new();
        private readonly Dictionary<uint, QuestDialogueNode> _quests = [];
        private readonly List<TacticsDialogueMission> _missions = [];
        private readonly Dictionary<uint, string> _editorIds = [];
        private readonly Dictionary<uint, string> _displayNames = [];
        private readonly Dictionary<(bool Unit, string Name), (uint Id, List<string> Missions)> _speakers = [];
        private int _topics;
        private int _rows;

        public void Add(TacticsMissionSpeech speech)
        {
            var questFormId = _ids.Next();
            _editorIds[questFormId] = speech.Path;
            _displayNames[questFormId] = speech.Name;
            var mission = new TacticsDialogueMission
            {
                Speech = speech,
                Install = install,
                QuestFormId = questFormId,
                Strings = strings
            };
            _missions.Add(mission);

            var listed = new List<TopicDialogueNode>();
            if (speech.Briefing is { } briefing)
            {
                listed.Add(Fixed(mission, TacticsTopicKind.Briefing, [briefing], listed.Count + 1));
            }

            foreach (var play in speech.Nodes)
            {
                listed.Add(Node(mission, play, listed.Count + 1));
            }

            if (speech.WorldTexts.Count > 0)
            {
                listed.Add(Fixed(mission, TacticsTopicKind.WorldTexts, speech.WorldTexts, listed.Count + 1));
            }

            if (speech.Debriefs.Count > 0)
            {
                listed.Add(Fixed(mission, TacticsTopicKind.Debrief, speech.Debriefs, listed.Count + 1));
            }

            _topics += listed.Count;
            _quests[questFormId] = new QuestDialogueNode
            {
                QuestFormId = questFormId,
                QuestName = speech.Name,
                Topics = listed
            };
        }

        public TacticsDialogueView View()
        {
            var details = new Dictionary<uint, string>();
            foreach (var ((unit, _), (id, missions)) in _speakers)
            {
                var place = missions.Count == 1
                    ? missions[0]
                    : strings.Format("Dialogue_Tactics_Speaker_Missions", missions.Count.ToString(strings.Culture));
                details[id] = unit ? place : strings.Format("Dialogue_Tactics_Speaker_NoUnit", place);
            }

            var tree = new DialogueTreeResult
            {
                QuestTrees = _quests,
                OrphanTopics = []
            };
            var counts = new TacticsDialogueCounts(_missions.Count, _topics, _rows, _speakers.Count);
            return new TacticsDialogueView(tree, new FormIdResolver(_editorIds, _displayNames), details, _missions,
                install, counts);
        }

        /// <summary>A node's topic: one row per shown row, or one row saying the game plays nothing.</summary>
        private TopicDialogueNode Node(TacticsDialogueMission mission, TacticsSpeechPlay play, int order)
        {
            var topicFormId = _ids.Next();
            var speaker = Speaker(mission, play);
            var chain = new List<InfoDialogueNode>(Math.Max(1, play.Lines.Count));
            if (play.Lines.Count == 0)
            {
                chain.Add(Row(topicFormId, mission, speaker, null, new TacticsLineDetail
                {
                    Kind = TacticsLineKind.Empty,
                    Mission = mission,
                    Play = play
                }));
            }

            foreach (var line in play.Lines)
            {
                chain.Add(Row(topicFormId, mission, speaker, line.IsChosen ? line.Text : null, new TacticsLineDetail
                {
                    Kind = TacticsLineKind.Row,
                    Mission = mission,
                    Play = play,
                    Row = line
                }));
            }

            var opening = play.Lines.FirstOrDefault(static line =>
                line.IsChosen && !string.IsNullOrWhiteSpace(line.Text));
            var title = opening?.Text is { } words ? ClassicRecordNaming.Summarize(words) : play.Node.Name;
            return new TopicDialogueNode
            {
                Topic = new DialogTopicRecord
                {
                    FormId = topicFormId,
                    EditorId = play.Node.Name,
                    FullName = title,
                    QuestFormId = mission.QuestFormId,
                    Classic = new TacticsTopicDetail
                    {
                        Kind = TacticsTopicKind.Node,
                        Order = order,
                        Mission = mission,
                        Play = play
                    }
                },
                TopicFormId = topicFormId,
                TopicName = title,
                InfoChain = chain
            };
        }

        /// <summary>
        ///     A fixed list's topic: the briefing, the world texts or the debrief texts, one row per text.
        /// </summary>
        private TopicDialogueNode Fixed(TacticsDialogueMission mission, TacticsTopicKind kind,
            IReadOnlyList<TacticsSpeechText> texts, int order)
        {
            var topicFormId = _ids.Next();
            var (titleKey, lineKind) = kind switch
            {
                TacticsTopicKind.Briefing => ("Dialogue_Tactics_Topic_Briefing", TacticsLineKind.Briefing),
                TacticsTopicKind.WorldTexts => ("Dialogue_Tactics_Topic_WorldTexts", TacticsLineKind.WorldText),
                _ => ("Dialogue_Tactics_Topic_Debrief", TacticsLineKind.Debrief)
            };
            var title = strings.GetString(titleKey);
            var chain = new List<InfoDialogueNode>(texts.Count);
            for (var i = 0; i < texts.Count; i++)
            {
                chain.Add(Row(topicFormId, mission, null, texts[i].Text, new TacticsLineDetail
                {
                    Kind = lineKind,
                    Mission = mission,
                    Text = texts[i],
                    Place = i + 1
                }));
            }

            return new TopicDialogueNode
            {
                Topic = new DialogTopicRecord
                {
                    FormId = topicFormId,
                    EditorId = kind == TacticsTopicKind.Briefing ? texts[0].Key : title,
                    FullName = title,
                    QuestFormId = mission.QuestFormId,
                    Classic = new TacticsTopicDetail
                    {
                        Kind = kind,
                        Order = order,
                        Mission = mission
                    }
                },
                TopicFormId = topicFormId,
                TopicName = title,
                InfoChain = chain
            };
        }

        /// <summary>
        ///     A node's speaker: the names of the units that play it joined (TacticsSpeechPlay.Speakers; one id per
        ///     distinct joined name over the install), else the node's own name (one id per name, said to name no unit
        ///     that plays it).
        /// </summary>
        private uint Speaker(TacticsDialogueMission mission, TacticsSpeechPlay play)
        {
            var unit = play.Speakers.Count > 0;
            var name = unit ? string.Join(", ", play.Speakers) : play.Node.Name;
            if (!_speakers.TryGetValue((unit, name), out var speaker))
            {
                speaker = (_ids.Next(), new List<string>());
                _speakers[(unit, name)] = speaker;
                _editorIds[speaker.Id] = name;
                _displayNames[speaker.Id] = name;
            }

            var missionName = mission.Speech.Name;
            if (!speaker.Missions.Contains(missionName, StringComparer.Ordinal))
            {
                speaker.Missions.Add(missionName);
            }

            return speaker.Id;
        }

        private InfoDialogueNode Row(uint topicFormId, TacticsDialogueMission mission, uint? speaker, string? text,
            TacticsLineDetail line)
        {
            _rows++;
            List<DialogueResponse> responses = [];
            if (text is { Length: > 0 })
            {
                responses.Add(new DialogueResponse
                {
                    Text = text,
                    ResponseNumber = 1
                });
            }

            return new InfoDialogueNode
            {
                Info = new DialogueRecord
                {
                    FormId = _ids.Next(),
                    TopicFormId = topicFormId,
                    QuestFormId = mission.QuestFormId,
                    SpeakerFormId = speaker,
                    Responses = responses,
                    Classic = line
                }
            };
        }
    }
}
