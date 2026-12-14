using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>The source reading a menu record's Records fields were made from, and the script's path.</summary>
internal sealed record ShadowkeyMenuSource(ShadowkeyMenuScript Menu, string Path);

/// <summary>
///     Keeps each menu record's source reading beside the record, not in a record subtype: the record model is a closed
///     union, which refuses a derived record and would hand it the model's trimming marker. The table is weak, so a
///     reading lives exactly as long as its record.
/// </summary>
internal static class ShadowkeyMenuSources
{
    private static readonly ConditionalWeakTable<GenericEsmRecord, ShadowkeyMenuSource> Sources = new();

    internal static void Attach(GenericEsmRecord record, ShadowkeyMenuScript menu, string path)
    {
        Sources.AddOrUpdate(record, new ShadowkeyMenuSource(menu, path));
    }

    internal static bool TryGet(GenericEsmRecord record, [NotNullWhen(true)] out ShadowkeyMenuSource? source)
    {
        return Sources.TryGetValue(record, out source);
    }
}

/// <summary>Browses the menu statements and the callbacks that resolve to a kept script member.</summary>
internal sealed class ShadowkeyDialogueView(IStringCatalog strings) : IClassicDialogueView
{
    private readonly ClassicDialogueIds _ids = new();
    private readonly List<TopicDialogueNode> _replies = [];

    public DialogueTreeResult Tree { get; } = new();
    public FormIdResolver Names { get; } = new([], []);
    public string? SpeakerDetail(uint speakerFormId) => null;

    public void AddTo(Dictionary<uint, TopicDialogueNode> index)
    {
        foreach (var reply in _replies)
        {
            index.TryAdd(reply.TopicFormId, reply);
            foreach (var row in reply.InfoChain)
            {
                index.TryAdd(row.Info.FormId, reply);
            }
        }
    }

    internal static ShadowkeyDialogueView Build(IEnumerable<GenericEsmRecord> records, IStringCatalog strings,
        CancellationToken token)
    {
        var view = new ShadowkeyDialogueView(strings);
        foreach (var record in records)
        {
            token.ThrowIfCancellationRequested();
            if (ShadowkeyMenuSources.TryGet(record, out var source))
            {
                view.AddMenu(record, source, token);
            }
        }

        return view;
    }

    private void AddMenu(GenericEsmRecord record, ShadowkeyMenuSource source, CancellationToken token)
    {
        var menu = source.Menu;
        if (!menu.Members.Any(static member => member.Variants.Count > 0))
        {
            return;
        }

        var id = _ids.Next();
        var group = new QuestDialogueNode { QuestFormId = id, QuestName = source.Path };
        Tree.QuestTrees.Add(id, group);
        Names.EditorIds[id] = record.EditorId ?? menu.Key;
        Names.DisplayNames[id] = source.Path;

        var members = new Dictionary<(string Name, int Line), ShadowkeyMenuMember>();
        var pages = new Dictionary<(string Name, int Line), TopicDialogueNode[]>();
        foreach (var member in menu.Members)
        {
            token.ThrowIfCancellationRequested();
            var memberKey = (member.Name, member.Line);
            if (!members.TryAdd(memberKey, member))
            {
                continue;
            }
            var topics = new TopicDialogueNode[member.Variants.Count];
            for (var index = 0; index < topics.Length; index++)
            {
                var variant = member.Variants[index];
                var title = topics.Length == 1 ? member.Name :
                    strings.Format("Dialogue_Shadowkey_Page", member.Name, variant.Line.ToString(strings.Culture));
                topics[index] = CreateTopic(id, title, member.Name,
                    new ShadowkeyDialogueTopic
                    {
                        Strings = strings,
                        Path = source.Path,
                        Member = member,
                        Page = variant,
                        Order = group.Topics.Count + 1
                    });
                group.Topics.Add(topics[index]);
            }

            pages.Add(memberKey, topics);
        }

        var copied = new List<(TopicDialogueNode Reply, TopicDialogueNode Page)>();
        foreach (var topic in group.Topics)
        {
            token.ThrowIfCancellationRequested();
            var detail = (ShadowkeyDialogueTopic)topic.Topic!.Classic!;
            InfoDialogueNode? offer = null;
            foreach (var entry in detail.Page!.Entries)
            {
                if (entry is { Kind: ShadowkeyMenuEntryKind.Choice, BlockingReturnLine: null })
                {
                    offer ??= AddRow(topic, noteKey: "Dialogue_Shadowkey_Choices");
                    var target = entry.Target;
                    var key = (target?.MemberName ?? string.Empty, target?.MemberLine ?? 0);
                    var destination = target?.Kind == ShadowkeyMenuTargetKind.Member
                        ? members.GetValueOrDefault(key) : null;
                    var reply = CreateTopic(id, ItemText(entry), target?.Written,
                        new ShadowkeyDialogueTopic
                        {
                            Strings = strings,
                            Path = source.Path,
                            Member = destination,
                            Choice = entry,
                            EmptyStepKey = EndKey(target, destination)
                        });
                    _replies.Add(reply);
                    offer.ChoiceTopics.Add(reply);
                    if (destination is null)
                    {
                        continue;
                    }

                    switch (pages[key])
                    {
                        case [var page]:
                            copied.Add((reply, page));
                            break;
                        case { Length: > 1 } variants:
                            AddRow(reply, noteKey: "Dialogue_Shadowkey_Variants").ChoiceTopics.AddRange(variants);
                            break;
                        default:
                            foreach (var action in destination.Outside)
                            {
                                AddRow(reply, action);
                            }

                            break;
                    }

                    continue;
                }

                offer = null;
                AddRow(topic, entry);
            }
        }

        // Finish the page links before copying their rows, including callbacks that return to their own page.
        foreach (var (reply, page) in copied)
        {
            foreach (var row in page.InfoChain)
            {
                reply.InfoChain.Add(row with
                {
                    Info = row.Info with { FormId = _ids.Next(), TopicFormId = reply.TopicFormId }
                });
            }
        }
    }

    private TopicDialogueNode CreateTopic(uint menu, string title, string? editorId, ShadowkeyDialogueTopic detail)
    {
        var id = _ids.Next();
        return new TopicDialogueNode
        {
            TopicFormId = id,
            TopicName = title,
            Topic = new DialogTopicRecord
            {
                FormId = id, QuestFormId = menu, FullName = title, EditorId = editorId, Classic = detail
            }
        };
    }

    private InfoDialogueNode AddRow(TopicDialogueNode topic, ShadowkeyMenuEntry? entry = null, string? noteKey = null)
    {
        var text = entry is { Kind: ShadowkeyMenuEntryKind.StaticItem, BlockingReturnLine: null } ? ItemText(entry) : null;
        var row = new InfoDialogueNode
        {
            Info = new DialogueRecord
            {
                FormId = _ids.Next(), QuestFormId = topic.Topic!.QuestFormId, TopicFormId = topic.TopicFormId,
                Responses = text is null ? [] : [new DialogueResponse { Text = text, ResponseNumber = 1 }],
                Classic = new ShadowkeyDialogueLine((ShadowkeyDialogueTopic)topic.Topic.Classic!, entry, noteKey)
            }
        };
        topic.InfoChain.Add(row);
        return row;
    }

    private string ItemText(ShadowkeyMenuEntry entry) => entry.Text?.Value is { Length: > 0 } text ? text :
        strings.Format("Dialogue_Shadowkey_TextExpression", entry.Text?.Source ?? entry.Source);

    private static string EndKey(ShadowkeyMenuTarget? target, ShadowkeyMenuMember? member) => target switch
    {
        { Kind: ShadowkeyMenuTargetKind.NativeMenuMethod, Native.Name: "Quit",
            Receiver: not ShadowkeyMenuReceiver.RegisteredScreen } => "Dialogue_Shadowkey_Close",
        { Kind: ShadowkeyMenuTargetKind.NativeMenuMethod } => "Dialogue_Shadowkey_Native",
        { Kind: ShadowkeyMenuTargetKind.RegisteredScreenMethod } => "Dialogue_Shadowkey_Registered",
        _ when member is not null => "Dialogue_Shadowkey_NoPage",
        _ => "Dialogue_Shadowkey_Unresolved"
    };
}
