using BethesdaMultitool.Core.EsmView;

namespace BethesdaMultitool.Core.Ui;

/// <summary>The folds in one visit to a Tactics mission. Trigger names can repeat within a mission.</summary>
internal sealed class TriggerListExpansion
{
    internal const uint ListKey = 0;
    private readonly Dictionary<uint, bool> _folds;

    internal TriggerListExpansion() : this([])
    {
    }

    private TriggerListExpansion(Dictionary<uint, bool> folds) => _folds = folds;

    internal TriggerListExpansion Copy() => new(new Dictionary<uint, bool>(_folds));

    internal bool IsOpen(uint key, bool initial) => _folds.GetValueOrDefault(key, initial);

    internal void SetOpen(uint key, bool open) => _folds[key] = open;

    internal static uint? Key(EsmPropertyEntry row)
    {
        if (IsTrigger(row))
        {
            return row.LinkedFormId;
        }

        return row.SubItems is [var first, ..] && IsTrigger(first) ? ListKey : null;
    }

    private static bool IsTrigger(EsmPropertyEntry row) =>
        row.LinkedFormId is > 0 && row.SubItems is [{ HeadingCount: not null }, ..];
}
