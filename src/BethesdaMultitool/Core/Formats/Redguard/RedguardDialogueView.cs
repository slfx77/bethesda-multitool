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
        var actorId = _ids.Next();
        var groupName = strings.Format("Dialogue_Redguard_ActorMap", actor, map);
        Names.EditorIds[groupId] = map + "/" + actor;
        Names.DisplayNames[groupId] = groupName;
        Names.EditorIds[actorId] = actor;
        Names.DisplayNames[actorId] = actor;
        _speakerMaps[actorId] = map;
        var group = new QuestDialogueNode { QuestFormId = groupId, QuestName = groupName };
        Tree.QuestTrees.Add(groupId, group);

        var offersByOffset = new Dictionary<int, InfoDialogueNode?>();
        var returns = new List<(TopicDialogueNode Answer, RedguardDialogueTopic Detail, int Offset)>();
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
            var offers = Row(listed, menuDetail, actorId, null);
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
                    EmptyStepKey = choice.ReplyComplete && choice.NextMenuOffset is null
                        ? "Dialogue_Redguard_EndsWithoutLine" : "Dialogue_Redguard_NoConfirmedLine"
                };
                var answer = Topic(groupId, choice.Text, detail);
                offers.ChoiceTopics.Add(answer);
                _answers.Add(answer);
                foreach (var line in choice.Lines)
                {
                    token.ThrowIfCancellationRequested();
                    Row(answer, detail, line.Player ? player : actorId, line);
                }
                if (choice.ReplyComplete && choice.NextMenuOffset is { } next)
                {
                    returns.Add((answer, detail, next));
                }
            }
        }

        foreach (var (answer, detail, offset) in returns)
        {
            token.ThrowIfCancellationRequested();
            if (offersByOffset.GetValueOrDefault(offset) is not { } destination)
            {
                continue;
            }
            // The game returns to this menu without the player having to pick a separate "Continue" option.
            var last = answer.InfoChain.Count > 0 ? answer.InfoChain[^1]
                : Row(answer, detail, actorId, null);
            last.ChoiceTopics.AddRange(destination.ChoiceTopics);
            detail.ReturnsToMenu = true;
        }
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

    private InfoDialogueNode Row(TopicDialogueNode topic, RedguardDialogueTopic detail, uint speaker,
        RedguardTalkLine? line)
    {
        var row = new InfoDialogueNode
        {
            Info = new DialogueRecord
            {
                FormId = _ids.Next(),
                QuestFormId = topic.Topic!.QuestFormId,
                TopicFormId = topic.TopicFormId,
                SpeakerFormId = speaker,
                EditorId = line?.Tag,
                Responses = line is null ? [] : [new DialogueResponse { Text = line.Text, ResponseNumber = 1 }],
                Classic = new RedguardDialogueLine
                {
                    Topic = detail,
                    Line = line,
                    Ordinal = topic.InfoChain.Count + 1
                }
            }
        };
        topic.InfoChain.Add(row);
        return row;
    }
}
