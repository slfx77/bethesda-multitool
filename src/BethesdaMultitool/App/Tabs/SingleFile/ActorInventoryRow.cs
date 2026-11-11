namespace BethesdaMultitool;

/// <summary>A localized inventory row retaining its navigable record reference.</summary>
internal sealed record ActorInventoryRow(uint FormId, string Title, string Count, string Plugin);
