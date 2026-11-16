namespace BethesdaMultitool.Core.Semantic;

/// <summary>One file of a Morrowind (TES3) folder as the load-order rule sees it.</summary>
internal readonly record struct Tes3LoadOrderCandidate(
    string FileName,
    bool IsMaster,
    IReadOnlyList<string> Masters,
    DateTime ModifiedUtc);

/// <summary>The key that decided the order of two adjacent files.</summary>
internal enum Tes3LoadOrderKey
{
    Dependency,
    MasterBeforePlugin,
    ModificationTime,
    ReleaseOrder,
    Name
}

/// <summary>
///     A folder's order, the key that decided each adjacent pair, and the named masters the folder lacks.
/// </summary>
internal sealed record Tes3LoadOrderResult(
    IReadOnlyList<Tes3LoadOrderCandidate> Order,
    IReadOnlyList<Tes3LoadOrderKey> DecidingKeys,
    IReadOnlyList<string> MissingMasters);

/// <summary>
///     The order of a Morrowind (TES3) folder, our rule (what Morrowind's own loader does is unread, R5). The keys, in
///     this order: (1) dependency: a file loads after every file its header names as a master, and among files with
///     no dependency between them masters (.esm) come before plugins (.esp); (2) modification time, ascending, in
///     WHOLE SECONDS (files written in the same second are equal: an install extracted in one go carries no order);
///     (3) Bethesda's own masters in release order, Morrowind.esm, Tribunal.esm, Bloodmoon.esm (names compared
///     ordinally, ignoring case; the order whose merge the Game of the Year Xbox master matches); (4) ordinal file
///     name. A master named but absent from the folder is ignored for the order and reported.
/// </summary>
internal static class Tes3LoadOrderRule
{
    private static readonly string[] ReleaseOrder = ["Morrowind.esm", "Tribunal.esm", "Bloodmoon.esm"];

    internal static Tes3LoadOrderResult Resolve(List<Tes3LoadOrderCandidate> files)
    {
        var present = files.Select(file => file.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = files
            .SelectMany(file => file.Masters)
            .Where(master => !present.Contains(master))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();

        var remaining = new List<Tes3LoadOrderCandidate>(files);
        var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var order = new List<Tes3LoadOrderCandidate>(files.Count);
        var readyAtPick = new List<HashSet<string>>(files.Count);
        while (remaining.Count > 0)
        {
            var ready = remaining
                .Where(file => file.Masters.All(master => !present.Contains(master) || placed.Contains(master)))
                .ToList();
            if (ready.Count == 0)
            {
                // A dependency cycle: the keys after dependency decide.
                ready = remaining;
            }

            var next = ready[0];
            foreach (var candidate in ready)
            {
                if (Compare(candidate, next) < 0)
                {
                    next = candidate;
                }
            }

            readyAtPick.Add(ready.Select(file => file.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase));
            order.Add(next);
            placed.Add(next.FileName);
            remaining.Remove(next);
        }

        var keys = new List<Tes3LoadOrderKey>(Math.Max(0, order.Count - 1));
        for (var i = 0; i + 1 < order.Count; i++)
        {
            keys.Add(readyAtPick[i].Contains(order[i + 1].FileName)
                ? KeyBetween(order[i], order[i + 1])
                : Tes3LoadOrderKey.Dependency);
        }

        return new Tes3LoadOrderResult(order, keys, missing);
    }

    /// <summary>The keys after dependency: master before plugin, whole seconds, release order, ordinal name.</summary>
    private static int Compare(Tes3LoadOrderCandidate a, Tes3LoadOrderCandidate b)
    {
        var master = b.IsMaster.CompareTo(a.IsMaster);
        if (master != 0)
        {
            return master;
        }

        var seconds = Seconds(a).CompareTo(Seconds(b));
        if (seconds != 0)
        {
            return seconds;
        }

        var release = ReleaseRank(a.FileName).CompareTo(ReleaseRank(b.FileName));
        return release != 0 ? release : string.CompareOrdinal(a.FileName, b.FileName);
    }

    private static Tes3LoadOrderKey KeyBetween(Tes3LoadOrderCandidate a, Tes3LoadOrderCandidate b)
    {
        if (a.IsMaster != b.IsMaster)
        {
            return Tes3LoadOrderKey.MasterBeforePlugin;
        }

        if (Seconds(a) != Seconds(b))
        {
            return Tes3LoadOrderKey.ModificationTime;
        }

        return ReleaseRank(a.FileName) != ReleaseRank(b.FileName)
            ? Tes3LoadOrderKey.ReleaseOrder
            : Tes3LoadOrderKey.Name;
    }

    private static long Seconds(Tes3LoadOrderCandidate file)
    {
        return file.ModifiedUtc.ToUniversalTime().Ticks / TimeSpan.TicksPerSecond;
    }

    private static int ReleaseRank(string fileName)
    {
        var index = Array.FindIndex(ReleaseOrder,
            name => string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? int.MaxValue : index;
    }
}
