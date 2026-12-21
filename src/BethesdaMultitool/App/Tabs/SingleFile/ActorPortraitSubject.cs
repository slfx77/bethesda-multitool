using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

namespace BethesdaMultitool;

/// <summary>The same immutable row and preview identity for Shared's loader and the native capture worker.</summary>
internal sealed record ActorPortraitSubject(NpcListItem Actor, ActorPortraitPreview? Preview);
