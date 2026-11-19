namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// Sorts original draw indices by their depth keys, retaining registration order for ties.
/// A selected prefix may be sparse; both keys and tie identities remain source-list indices.
/// </summary>
internal sealed class BlendedOrderComparer : IComparer<int>
{
    internal float[] Keys = [];

    public int Compare(int left, int right)
    {
        var byKey = Keys[left].CompareTo(Keys[right]);
        return byKey != 0 ? byKey : left.CompareTo(right);
    }
}
