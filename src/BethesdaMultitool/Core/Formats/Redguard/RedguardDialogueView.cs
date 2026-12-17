using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>Projects each map actor's script menus and their answer blocks onto the Dialogue tab.</summary>
internal sealed class RedguardDialogueView : IClassicDialogueView
{
    private readonly ClassicDialogueIds _ids = new();
    private readonly List<TopicDialogueNode> _answers = [];
    private readonly Dictionary<uint, string> _speakerMaps = [];
    private readonly Dictionary<string, uint> _speakerIds = new(StringComparer.OrdinalIgnoreCase);

    public DialogueTreeResult Tree { get; } = new();
    public FormIdResolver Names { get; } = new([], []);
    public string EmptyStatusKey { get; private set; } = "Dialogue_Redguard_NoMenus";
    public string? SpeakerDetail(uint speakerFormId) => _speakerMaps.GetValueOrDefault(speakerFormId);

    public void AddTo(Dictionary<uint, TopicDialogueNode> index)
    {
        ArgumentNullException.ThrowIfNull(index);
        foreach (var answer in _answers)
        {
            index.TryAdd(answer.TopicFormId, answer);
            foreach (var row in answer.InfoChain)
            {
                index.TryAdd(row.Info.FormId, answer);
            }
        }
    }

    internal static RedguardDialogueView Read(string path, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(strings);
        cancellationToken.ThrowIfCancellationRequested();
        var menus = RedguardConversationReader.Read(path, out var emptyStatusKey, cancellationToken);
        var view = Build(menus, strings, cancellationToken);
        view.EmptyStatusKey = emptyStatusKey;
        return view;
    }

    internal static RedguardDialogueView Build(IReadOnlyList<RedguardTalkMenu> menus, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(menus);
        ArgumentNullException.ThrowIfNull(strings);
        cancellationToken.ThrowIfCancellationRequested();
        var view = new RedguardDialogueView();
        var player = view._ids.Next();
        view.Names.EditorIds[player] = "Cyrus";
        view.Names.DisplayNames[player] = strings.GetString("Dialogue_Redguard_Cyrus");
        foreach (var map in menus.GroupBy(menu => menu.Map, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var actor in map.GroupBy(menu => menu.Actor, StringComparer.OrdinalIgnoreCase)
                         .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                view.AddActor(map.Key, actor.Key, actor.OrderBy(menu => menu.Offset), player, strings,
                    cancellationToken);
            }
        }
        return view;
    }

    private void AddActor(string map, string actor, IEnumerable<RedguardTalkMenu> menus, uint player,
        IStringCatalog strings, CancellationToken token)
    {
        var groupId = _ids.Next();
        var actorId = SpeakerId(map, actor);
        var groupName = strings.Format("Dialogue_Redguard_ActorMap", actor, map);
        Names.EditorIds[groupId] = map + "/" + actor;
        Names.DisplayNames[groupId] = groupName;
        var group = new QuestDialogueNode { QuestFormId = groupId, QuestName = groupName };
        Tree.QuestTrees.Add(groupId, group);

        var offersByOffset = new Dictionary<int, InfoDialogueNode?>();
        var answers = new List<(TopicDialogueNode Answer, RedguardDialogueTopic Detail)>();
        foreach (var menu in menus)
        {
            token.ThrowIfCancellationRequested();
            var ordinal = group.Topics.Count + 1;
            var title = strings.Format("Dialogue_Redguard_Menu", ordinal.ToString(strings.Culture));
            var menuDetail = new RedguardDialogueTopic
            {
                Menu = menu,
                Strings = strings,
                Order = ordinal
            };
            var listed = Topic(groupId, title, menuDetail);
            group.Topics.Add(listed);
            var offers = Row(listed, new RedguardDialogueLine { Topic = menuDetail, Ordinal = 1 }, actorId);
            if (!offersByOffset.TryAdd(menu.Offset, offers))
            {
                // Two contexts claim the same destination. Neither is an unambiguous return.
                offersByOffset[menu.Offset] = null;
            }

            foreach (var choice in menu.Choices)
            {
                token.ThrowIfCancellationRequested();
                var detail = new RedguardDialogueTopic
                {
                    Menu = menu,
                    Choice = choice,
                    Strings = strings,
                    EmptyStepKey = choice is { ReplyComplete: true, Ends: [{ MenuOffset: null }] }
                        ? "Dialogue_Redguard_EndsWithoutLine" : "Dialogue_Redguard_NoConfirmedLine"
                };
                var answer = Topic(groupId, choice.Text, detail);
                offers.ChoiceTopics.Add(answer);
                answers.Add((answer, detail));
                _answers.Add(answer);
            }
        }

        foreach (var (answer, detail) in answers)
        {
            token.ThrowIfCancellationRequested();
            AddReply(answer, detail, actorId, player, offersByOffset);
        }
    }

    /// <summary>
    ///     An answer's lines, then where it ends. An answer with one end whose last line is always spoken says it on
    ///     that line; another one gets a row for each of its ends, under the end's own conditions.
    /// </summary>
    private void AddReply(TopicDialogueNode answer, RedguardDialogueTopic detail, uint actorId, uint player,
        Dictionary<int, InfoDialogueNode?> offersByOffset)
    {
        var choice = detail.Choice!;
        var lines = choice.Lines;
        var ends = choice.ReplyComplete ? choice.Ends : [];
        var onLastLine = ends.Count == 1 && lines is [.., { Conditions.Count: 0 }];
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var says = i == lines.Count - 1 && (onLastLine || ends.Count == 0);
            var end = says && onLastLine ? ends[0] : null;
            var destination = Destination(end);
            var row = Row(answer, new RedguardDialogueLine
            {
                Topic = detail,
                Line = line,
                Ordinal = i + 1,
                EndKey = says && destination is null ? EndWords(end) : null
            }, line.Player ? player : SpeakerOf(detail, line, actorId));
            Offer(row, destination);
        }

        if (onLastLine || (ends is [var only] && lines.Count == 0 && Destination(only) is null))
        {
            return; // The last line says it, or the answer has no row and its own sentence (EmptyStepKey).
        }

        foreach (var end in ends)
        {
            var row = Row(answer, new RedguardDialogueLine
            {
                Topic = detail,
                End = end,
                Ordinal = answer.InfoChain.Count + 1
            }, actorId);
            Offer(row, Destination(end));
        }

        InfoDialogueNode? Destination(RedguardTalkEnd? end) =>
            end?.MenuOffset is { } offset ? offersByOffset.GetValueOrDefault(offset) : null;
    }

    private static string EndWords(RedguardTalkEnd? end)
    {
        return end is { MenuOffset: null } ? "Dialogue_Redguard_Ended" : "Dialogue_Redguard_Unresolved";
    }

    // The game opens this menu without the player having to pick a separate "Continue" option.
    private static void Offer(InfoDialogueNode row, InfoDialogueNode? destination)
    {
        if (destination is not null)
        {
            row.ChoiceTopics.AddRange(destination.ChoiceTopics);
        }
    }

    // The other object that speaks a line, else the menu's own.
    private uint SpeakerOf(RedguardDialogueTopic detail, RedguardTalkLine line, uint actorId)
    {
        return line.Speaker is { } other ? SpeakerId(detail.Menu.Map, other) : actorId;
    }

    private uint SpeakerId(string map, string actor)
    {
        var key = map + "/" + actor;
        if (!_speakerIds.TryGetValue(key, out var id))
        {
            id = _ids.Next();
            _speakerIds.Add(key, id);
            Names.EditorIds[id] = actor;
            Names.DisplayNames[id] = actor;
            _speakerMaps[id] = map;
        }

        return id;
    }

    private TopicDialogueNode Topic(uint groupId, string title, RedguardDialogueTopic detail)
    {
        var id = _ids.Next();
        return new TopicDialogueNode
        {
            TopicFormId = id,
            TopicName = title,
            Topic = new DialogTopicRecord
            {
                FormId = id,
                QuestFormId = groupId,
                FullName = title,
                EditorId = detail.Choice?.Tag,
                Classic = detail
            }
        };
    }

    private InfoDialogueNode Row(TopicDialogueNode topic, RedguardDialogueLine detail, uint speaker)
    {
        var row = new InfoDialogueNode
        {
            Info = new DialogueRecord
            {
                FormId = _ids.Next(),
                QuestFormId = topic.Topic!.QuestFormId,
                TopicFormId = topic.TopicFormId,
                SpeakerFormId = speaker,
                EditorId = detail.Line?.Tag,
                Responses = detail.Line is { } line
                    ? [new DialogueResponse { Text = line.Text, ResponseNumber = 1 }]
                    : [],
                Classic = detail
            }
        };
        topic.InfoChain.Add(row);
        return row;
    }
}
