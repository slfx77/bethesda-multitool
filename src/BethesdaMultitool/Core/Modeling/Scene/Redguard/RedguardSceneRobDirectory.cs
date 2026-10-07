namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>A validated ROB directory (<see cref="RedguardSceneRob.ReadDirectory" />): its size, first entry and selected segments.</summary>
/// <param name="EntryCount">The number of segments the directory declares (every one validated).</param>
/// <param name="First">The first entry's header, payload unread.</param>
/// <param name="Selected">The selected segments by name (case-insensitive); an absent request has no entry.</param>
internal sealed record RedguardSceneRobDirectory(int EntryCount, RedguardSceneRobHeader First,
    IReadOnlyDictionary<string, RedguardSceneMeshBytes> Selected);
